
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.AIProviders;

public sealed class AiRoutingSettings(PlannerDb db, IOptions<AiOptions> settings, TimeProvider clock)
{
    public async Task<AiRoutePolicy> ReadAsync(CancellationToken ct)
    {
        var saved = await db.SystemOptions.AsNoTracking().Where(x => x.Id == 1).Select(x => x.AiRoutingJson).SingleOrDefaultAsync(ct);
        if (saved is not null) return JsonSerializer.Deserialize<AiRoutePolicy>(saved)!;
        var options = settings.Value;
        var route = options.Provider is "Router" or "Mock" ? options.RouteOrder : [options.Provider];
        return new(route.Where(AiProviderRouter.Known.Contains).Distinct().Select(name =>
        {
            var endpoint = options.Endpoint(name);
            return new AiRouteRule(name, endpoint.Model, endpoint.Enabled);
        }).ToArray(), options.AllowPaid, options.TotalTimeoutSeconds, options.MaxOutputTokens, 0);
    }

    public async Task SaveAsync(AiRoutePolicy policy, CancellationToken ct)
    {
        if (policy.Routes.Length is < 1 or > 4 || policy.Routes.Select(x => x.Provider).Distinct().Count() != policy.Routes.Length ||
            policy.Routes.Any(x => !AiProviderRouter.Known.Contains(x.Provider) || x.Model.Length > 180 ||
                x.Model.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.' or '/' or ':'))))
            throw new PlannerException("Kiểm tra thứ tự nhà cung cấp và mã model.", field: "routing");
        if (policy.TotalSeconds is < 5 or > 90) throw new PlannerException("Nhập thời gian chờ từ 5 đến 90 giây.", field: "totalSeconds");
        if (policy.TokenLimit is < 500 or > 25000) throw new PlannerException("Nhập giới hạn từ 500 đến 25.000 token.", field: "tokenLimit");
        if (policy.PaidAttemptsPerDay is < 0 or > 500) throw new PlannerException("Nhập giới hạn từ 0 đến 500 lượt.", field: "paidAttemptsPerDay");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("admin-options", ct);
        var row = await GetOrCreateAsync(ct);
        row.AiRoutingJson = JsonSerializer.Serialize(policy);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<bool> ReservePaidAsync(int limit, CancellationToken ct)
    {
        if (limit == 0) return false;
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("admin-options", ct);
        var row = await GetOrCreateAsync(ct);
        if (row.PaidAiUsageDay != today)
        {
            row.PaidAiUsageDay = today;
            row.PaidAiAttempts = 0;
        }
        if (row.PaidAiAttempts >= limit) return false;
        row.PaidAiAttempts++;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    private async Task<SystemOptions> GetOrCreateAsync(CancellationToken ct) =>
        await db.SystemOptions.SingleOrDefaultAsync(x => x.Id == 1, ct) ?? db.SystemOptions.Add(new SystemOptions()).Entity;
}
