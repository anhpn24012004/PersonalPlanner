using System.Net;
using System.Net.Mail;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.AIProviders;
using PersonalPlanner.Infrastructure.Data;
using PersonalPlanner.Infrastructure.Identity;

namespace PersonalPlanner.Web.Extensions;

public sealed class CurrentUser(IHttpContextAccessor context, UserManager<PlannerUser> users)
{
    private PlannerUser? _user;
    public string Id => context.HttpContext?.User.FindFirstValue("sub")
        ?? context.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new PlannerException("Bạn cần đăng nhập.", 401);
    public async Task<PlannerUser> GetAsync() => _user ??= await users.FindByIdAsync(Id)
        ?? throw new PlannerException("Bạn cần đăng nhập.", 401);
    public async Task<string> ZoneAsync() => (await GetAsync()).TimeZone;
}

public sealed class PlannerErrors : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        var (status, message) = context.Exception switch
        {
            PlannerException exception => (exception.Status, exception.Message),
            ArgumentException exception => (400, exception.Message),
            DbUpdateConcurrencyException => (409, "Dữ liệu vừa được cập nhật. Hãy tải lại."),
            _ => (0, "")
        };
        if (status == 0) return;
        var problem = context.Exception is PlannerException { Field: { Length: > 0 } field }
            ? new ValidationProblemDetails(new Dictionary<string, string[]> { [field] = [message] })
            : new ProblemDetails();
        problem.Status = status;
        problem.Detail = message;
        problem.Title = "Không thể hoàn tất thao tác.";
        context.Result = new ObjectResult(problem) { StatusCode = status };
        context.ExceptionHandled = true;
    }
}

public static class SecurityConfig
{
    public static bool ValidKey(string value)
    {
        try { return Convert.FromBase64String(value).Length >= 32; }
        catch (FormatException) { return false; }
    }
}

public sealed class MailOptions
{
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? From { get; set; }
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? PublicOrigin { get; set; }
}

public sealed class AccountMail(IOptions<MailOptions> settings, ILogger<AccountMail> log)
{
    public bool Available => !string.IsNullOrWhiteSpace(settings.Value.Host) && !string.IsNullOrWhiteSpace(settings.Value.From)
        && Uri.TryCreate(settings.Value.PublicOrigin, UriKind.Absolute, out var origin) && origin.Scheme == "https";

    public async Task<bool> SendAsync(string recipient, string subject, string relative, CancellationToken ct)
    {
        if (!Available) return false;
        var options = settings.Value;
        using var client = new SmtpClient(options.Host!, options.Port) { EnableSsl = true };
        if (!string.IsNullOrWhiteSpace(options.Username))
            client.Credentials = new NetworkCredential(options.Username, options.Password);
        var url = new Uri(new Uri(options.PublicOrigin!), relative);
        using var message = new MailMessage(options.From!, recipient, subject, "Mở liên kết sau để tiếp tục:\n\n" + url);
        try { await client.SendMailAsync(message, ct); return true; }
        catch (SmtpException) { log.LogWarning("Account email delivery failed."); return false; }
    }
}

public static class BootstrapRoles
{
    public static async Task RunAsync(IServiceProvider services, IConfiguration configuration)
    {
        var db = services.GetRequiredService<PlannerDb>();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.LockAsync("bootstrap");
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { "User", "Admin" })
            if (!await roles.RoleExistsAsync(role)) Check(await roles.CreateAsync(new IdentityRole(role)));

        var name = configuration["BootstrapAdmin:Username"];
        var pwd = configuration["BootstrapAdmin:Password"];
        var email = configuration["BootstrapAdmin:Email"];
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(pwd) || string.IsNullOrWhiteSpace(email))
        { await tx.CommitAsync(); return; }
        var users = services.GetRequiredService<UserManager<PlannerUser>>();
        var existing = await users.FindByNameAsync(name);
        if (existing is not null)
        {
            if (!await users.IsInRoleAsync(existing, "Admin"))
                throw new InvalidOperationException("BootstrapAdmin username is already used.");
            await tx.CommitAsync();
            return;
        }
        var admin = new PlannerUser { UserName = name, Email = email, FullName = "Quản trị viên", EmailConfirmed = true };
        Check(await users.CreateAsync(admin, pwd));
        Check(await users.AddToRolesAsync(admin, ["Admin", "User"]));
        db.Categories.AddRange(await DefaultCategories.ForUserAsync(db, admin.Id, CancellationToken.None));
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded) throw new InvalidOperationException(string.Join(", ", result.Errors.Select(x => x.Code)));
    }
}

public sealed class PlannerRetention(IServiceScopeFactory scopes, ILogger<PlannerRetention> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
                var days = scope.ServiceProvider.GetRequiredService<IOptions<AiOptions>>().Value.HistoryRetentionDays;
                var now = DateTime.UtcNow;
                await db.AiHistory.Where(x => x.CreatedAt < now.AddDays(-days)).ExecuteDeleteAsync(stoppingToken);
                await db.RefreshTokens.Where(x => x.ExpiresAt < now.AddDays(-1)).ExecuteDeleteAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            { log.LogWarning("Scheduled retention cleanup failed with {Type}", ex.GetType().Name); }
        }
    }
}
