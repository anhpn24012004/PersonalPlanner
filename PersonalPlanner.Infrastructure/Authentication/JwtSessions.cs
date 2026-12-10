using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;
using PersonalPlanner.Infrastructure.Identity;

namespace PersonalPlanner.Infrastructure.Authentication;

public sealed class JwtOptions
{
    public string Issuer { get; set; } = "PersonalPlanner";
    public string Audience { get; set; } = "PersonalPlannerApi";
    public string SigningKey { get; set; } = "";
    public int AccessTokenExpirationMinutes { get; set; } = 15;
    public int RefreshTokenExpirationDays { get; set; } = 7;
    public int RememberExpirationDays { get; set; } = 30;
    public SymmetricSecurityKey Key => new(Convert.FromBase64String(SigningKey));
}
public sealed record TokenPair(string AccessToken, string RefreshToken, DateTime AccessExpiresAt, DateTime RefreshExpiresAt);
public sealed record AuthenticatedSession(PlannerUser User, TokenPair Tokens);
public sealed record LoginMetadata(string Device, string? Location);

public sealed class JwtSessions(PlannerDb db, UserManager<PlannerUser> users, IOptions<JwtOptions> options, TimeProvider clock)
{
    public async Task<TokenPair> IssueAsync(PlannerUser user, bool remember, LoginMetadata client, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync($"auth:{user.Id}", ct);
        await db.Entry(user).ReloadAsync(ct);
        if (user.Disabled || await users.IsLockedOutAsync(user)) throw Denied();
        var (pair, record) = await BuildAsync(user, Guid.NewGuid(), remember);
        user.LastLoginAt = Now;
        db.RefreshTokens.Add(record);
        db.AuditEvents.Add(new AuditEvent
        {
            UserId = user.Id, EventType = "Login", CreatedAt = Now, LoginDevice = client.Device, LoginLocation = client.Location
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return pair;
    }

    public async Task<TokenPair> RotateAsync(string token, CancellationToken ct)
    {
        var hash = Hash(token);
        var owner = await db.RefreshTokens.AsNoTracking().Where(x => x.TokenHash == hash)
            .Select(x => x.UserId).SingleOrDefaultAsync(ct) ?? throw Denied();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync($"auth:{owner}", ct);
        var old = await db.RefreshTokens.SingleOrDefaultAsync(x => x.TokenHash == hash, ct) ?? throw Denied();
        var now = Now;
        if (old.RevokedAt.HasValue)
        {
            if (old.ReplacedByTokenId.HasValue)
            {
                await db.RefreshTokens.Where(x => x.UserId == owner && x.TokenFamilyId == old.TokenFamilyId && x.RevokedAt == null)
                    .ExecuteUpdateAsync(x => x.SetProperty(y => y.RevokedAt, now), ct);
                db.AuditEvents.Add(new AuditEvent { UserId = owner, EventType = "RefreshReuse", CreatedAt = now });
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            throw Denied();
        }
        var user = await users.FindByIdAsync(owner);
        if (old.ExpiresAt <= now || user is null || user.Disabled || await users.IsLockedOutAsync(user))
            throw Denied();
        var (pair, next) = await BuildAsync(user, old.TokenFamilyId, old.Persistent);
        old.RevokedAt = now;
        old.ReplacedByTokenId = next.Id;
        db.RefreshTokens.Add(next);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return pair;
    }

    public async Task RevokeFamilyAsync(string userId, Guid family, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync($"auth:{userId}", ct);
        var now = Now;
        await db.RefreshTokens.Where(x => x.UserId == userId && x.TokenFamilyId == family && x.RevokedAt == null)
            .ExecuteUpdateAsync(x => x.SetProperty(y => y.RevokedAt, now), ct);
        await tx.CommitAsync(ct);
    }

    public async Task RevokeAllAsync(PlannerUser user, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync($"auth:{user.Id}", ct);
        await RevokeAllInTransactionAsync(user.Id, ct);
        var updated = await users.UpdateSecurityStampAsync(user);
        if (!updated.Succeeded) throw new PlannerException("Không thể cập nhật phiên.", 409);
        await tx.CommitAsync(ct);
    }

    public Task RevokeAllInTransactionAsync(string userId, CancellationToken ct)
    {
        var now = Now;
        return db.RefreshTokens.Where(x => x.UserId == userId && x.RevokedAt == null)
            .ExecuteUpdateAsync(x => x.SetProperty(y => y.RevokedAt, now), ct);
    }

    public static Guid? Family(ClaimsPrincipal user) => Guid.TryParse(user.FindFirstValue("sid"), out var id) ? id : null;
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private async Task<(TokenPair, RefreshToken)> BuildAsync(PlannerUser user, Guid family, bool remember)
    {
        var now = Now;
        var config = options.Value;
        var accessEnd = now.AddMinutes(config.AccessTokenExpirationMinutes);
        var refreshEnd = now.AddDays(remember ? config.RememberExpirationDays : config.RefreshTokenExpirationDays);
        var jti = Guid.NewGuid().ToString("N");
        var refresh = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(48));
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id), new(JwtRegisteredClaimNames.Jti, jti),
            new(JwtRegisteredClaimNames.Iat, new DateTimeOffset(now).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture), ClaimValueTypes.Integer64),
            new("sid", family.ToString("D")), new("sst", user.SecurityStamp ?? "")
        };
        claims.AddRange((await users.GetRolesAsync(user)).Select(role => new Claim("role", role)));
        var jwt = new JwtSecurityToken(config.Issuer, config.Audience, claims, now, accessEnd,
            new SigningCredentials(config.Key, SecurityAlgorithms.HmacSha256));
        return (new(new JwtSecurityTokenHandler().WriteToken(jwt), refresh, accessEnd, refreshEnd),
            new RefreshToken { Id = Guid.NewGuid(), UserId = user.Id, TokenHash = Hash(refresh), JwtId = jti,
                TokenFamilyId = family, CreatedAt = now, ExpiresAt = refreshEnd, Persistent = remember });
    }

    public static PlannerException Denied() => new("Thông tin đăng nhập hoặc phiên không hợp lệ.", 401);
    private static string Hash(string token)
    {
        if (token.Length != 64) throw Denied();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
