using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;
using PersonalPlanner.Web.Notifications;

namespace PersonalPlanner.Web.Controllers;

public sealed record NotificationPage(IReadOnlyList<PlannerNotification> Rows, int Unread, string? Kind,
    NotificationPreference Preferences, string? PushKey, bool Enabled, string Zone, int Page, bool HasMore);
public sealed record PushDeviceInput(string? Endpoint, string? PublicKey, string? AuthSecret);

[Authorize, AutoValidateAntiforgeryToken, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None), Route("notifications")]
public sealed class NotificationController(CurrentUser me, PlannerDb db, PlannerNotices notices, BrowserPush push,
    IHubContext<NotificationsHub> hub) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var enabled = await Collect(ct);
        var unread = notices.Feed(me.Id).AsNoTracking().Where(x => x.ReadAt == null);
        var count = enabled ? await unread.CountAsync(ct) : 0;
        var rows = enabled ? await unread.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(10)
            .Select(x => new { x.Id, x.Title, x.Link, x.Kind }).ToListAsync(ct) : [];
        return Ok(new { count, rows });
    }

    [HttpGet("/api/notifications"), Authorize(Policy = "Api")]
    public async Task<IActionResult> Api(CancellationToken ct)
    {
        if (!(await me.GetAsync()).NotificationsEnabled) return Ok(Array.Empty<object>());
        var now = DateTime.UtcNow;
        var rows = await db.ScheduleItems.AsNoTracking().Where(x => x.UserId == me.Id && !x.IsDeleted && x.ReminderAt <= now
            && x.ReminderShownAt == null && x.EndsAt > now && x.State != TaskState.Completed && x.State != TaskState.Skipped)
            .OrderBy(x => x.StartsAt).Take(20).Select(x => new { x.Id, x.Title, x.StartsAt }).ToListAsync(ct);
        return Ok(rows.Select(x => new { x.Id, x.Title, Start = PlannerTime.IsoUtc(x.StartsAt) }));
    }

    [HttpGet("center")]
    public async Task<IActionResult> Center(string? kind, int page, CancellationToken ct)
    {
        var user = await me.GetAsync();
        var feed = notices.Feed(me.Id).AsNoTracking();
        if (kind is not ("Schedule" or "Routine" or "Progress" or "Deadline" or "Budget" or "Digest")) kind = null;
        page = Math.Clamp(page, 1, 1000);
        var rows = await feed.Where(x => kind == null || x.Kind == kind).OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((page - 1) * 30).Take(31).ToListAsync(ct);
        var pref = await db.NotificationPreferences.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == me.Id, ct) ?? new();
        return View(new NotificationPage(rows.Take(30).ToArray(), await feed.CountAsync(x => x.ReadAt == null, ct),
            kind, pref, push.PublicKey, user.NotificationsEnabled, user.TimeZone, page, rows.Count > 30));
    }

    [HttpPost("dismiss/{id:long}")]
    [HttpPost("read/{id:long}")]
    public async Task<IActionResult> Read(long id, bool center, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var row = notices.Feed(me.Id).Where(x => x.Id == id);
        if (!await row.AnyAsync(ct)) return NotFound();
        await row.Where(x => x.ReadAt == null).ExecuteUpdateAsync(x => x.SetProperty(y => y.ReadAt, now), ct);
        await Changed(ct);
        return center ? RedirectToAction(nameof(Center)) : NoContent();
    }

    [HttpPost("open/{id:long}")]
    public async Task<IActionResult> Open(long id, CancellationToken ct)
    {
        var rows = notices.Feed(me.Id).Where(x => x.Id == id);
        var link = await rows.Select(x => x.Link).SingleOrDefaultAsync(ct);
        if (link is null) return NotFound();
        await rows.Where(x => x.ReadAt == null).ExecuteUpdateAsync(x => x.SetProperty(y => y.ReadAt, DateTime.UtcNow), ct);
        await Changed(ct);
        return Url.IsLocalUrl(link) ? LocalRedirect(link) : RedirectToAction(nameof(Center));
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> ReadAll(CancellationToken ct)
    {
        await notices.Feed(me.Id).Where(x => x.ReadAt == null)
            .ExecuteUpdateAsync(x => x.SetProperty(y => y.ReadAt, DateTime.UtcNow), ct);
        await Changed(ct);
        return RedirectToAction(nameof(Center));
    }

    [HttpPost("delete/{id:long}")]
    public async Task<IActionResult> Delete(long id, CancellationToken ct)
    {
        await notices.Feed(me.Id).Where(x => x.Id == id).ExecuteUpdateAsync(x => x.SetProperty(y => y.DeletedAt, DateTime.UtcNow), ct);
        await Changed(ct);
        return RedirectToAction(nameof(Center));
    }

    [HttpPost("preferences")]
    public async Task<IActionResult> Preferences(int lead, TimeOnly? from, TimeOnly? until, TimeOnly? morning, TimeOnly? evening,
        bool digest, CancellationToken ct)
    {
        if (lead is < 0 or > 1440) ModelState.AddModelError("lead", "Nhập thời lượng từ 0 đến 1.440 phút.");
        if (from.HasValue != until.HasValue)
            ModelState.AddModelError(from.HasValue ? "until" : "from", "Nhập đủ hai mốc giờ yên lặng.");
        else if (from.HasValue && from == until)
            ModelState.AddModelError("until", "Giờ kết thúc phải khác giờ bắt đầu.");
        if (!ModelState.IsValid)
        {
            this.KeepFormErrors("notification-preferences");
            return RedirectToAction(nameof(Center));
        }
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("notify:" + me.Id, ct);
        var prefs = await db.NotificationPreferences.SingleOrDefaultAsync(x => x.UserId == me.Id, ct);
        if (prefs is null) db.NotificationPreferences.Add(prefs = new() { UserId = me.Id });
        prefs.LeadMinutes = lead;
        prefs.QuietFrom = from;
        prefs.QuietUntil = until;
        prefs.Morning = morning ?? prefs.Morning;
        prefs.Evening = evening ?? prefs.Evening;
        prefs.Digest = digest;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return RedirectToAction(nameof(Center));
    }

    [HttpPost("push/subscribe")]
    public async Task<IActionResult> Subscribe(PushDeviceInput input, CancellationToken ct)
    {
        if (push.PublicKey is null || !(await me.GetAsync()).NotificationsEnabled)
            return Problem("Thông báo trình duyệt chưa được bật.", statusCode: 409);
        if (!BrowserPush.ValidEndpoint(input.Endpoint) || !ValidKey(input.PublicKey, 65) || !ValidKey(input.AuthSecret, 16))
            return Problem("Thiết bị gửi đăng ký không hợp lệ.", statusCode: 400);
        var hash = Hash(input.Endpoint!);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("push-device:" + hash, ct);
        var device = await db.PushSubscriptions.SingleOrDefaultAsync(x => x.EndpointHash == hash, ct);
        if (device is null)
        {
            if (await db.PushSubscriptions.CountAsync(x => x.UserId == me.Id, ct) >= 12)
                return Problem("Tài khoản đã đăng ký 12 thiết bị.", statusCode: 409);
            db.PushSubscriptions.Add(device = new() { EndpointHash = hash, Endpoint = input.Endpoint!, CreatedAt = DateTime.UtcNow });
        }
        else if (device.UserId != me.Id)
        {
            if (device.AuthSecret != input.AuthSecret || device.PublicKey != input.PublicKey)
                return Problem("Thiết bị đang dùng đăng ký khác.", statusCode: 409);
            device.CreatedAt = DateTime.UtcNow;
        }
        device.UserId = me.Id;
        device.PublicKey = input.PublicKey!;
        device.AuthSecret = input.AuthSecret!;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    [HttpPost("push/unsubscribe")]
    public async Task<IActionResult> Unsubscribe(string? endpoint, CancellationToken ct)
    {
        if (!BrowserPush.ValidEndpoint(endpoint)) return BadRequest();
        var hash = Hash(endpoint!);
        await db.PushSubscriptions.Where(x => x.UserId == me.Id && x.EndpointHash == hash).ExecuteDeleteAsync(ct);
        return NoContent();
    }

    [HttpPost("push/test"), EnableRateLimiting("push-test")]
    public async Task<IActionResult> Test(string? endpoint, CancellationToken ct)
    {
        if (!BrowserPush.ValidEndpoint(endpoint)) return BadRequest();
        if (!(await me.GetAsync()).NotificationsEnabled) return Problem("Thông báo đang tắt trong hồ sơ.", statusCode: 409);
        var hash = Hash(endpoint!);
        var device = await db.PushSubscriptions.SingleOrDefaultAsync(x => x.UserId == me.Id && x.EndpointHash == hash, ct);
        if (device is null) return Problem("Hãy đăng ký thiết bị này trước.", statusCode: 404);
        var result = await push.SendAsync(device, "planner-test", true, ct);
        if (result == PushResult.Delivered) return Ok(new { message = "Dịch vụ Push đã nhận yêu cầu. Kiểm tra thông báo trên thiết bị." });
        if (result == PushResult.Expired)
        {
            db.PushSubscriptions.Remove(device);
            await db.SaveChangesAsync(ct);
            return Problem("Đăng ký thiết bị đã hết hạn. Hãy tắt và bật lại.", statusCode: 410);
        }
        return Problem("Dịch vụ Push chưa nhận được thông báo thử.", statusCode: 502);
    }

    private async Task<bool> Collect(CancellationToken ct)
    {
        var user = await me.GetAsync();
        if (!user.NotificationsEnabled) return false;
        if (await notices.CollectAsync(me.Id, user.TimeZone, DateTime.UtcNow, ct)) await Changed(ct);
        return true;
    }

    private Task Changed(CancellationToken ct) => hub.Clients.User(me.Id).SendAsync("Notification", ct);

    private static bool ValidKey(string? value, int length)
    {
        if (value is null || value.Length > 100 || !value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) return false;
        try { return WebEncoders.Base64UrlDecode(value).Length == length; }
        catch (FormatException) { return false; }
    }

    private static string Hash(string endpoint) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(endpoint)));
}
