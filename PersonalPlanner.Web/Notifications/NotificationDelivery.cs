using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;
using PersonalPlanner.Infrastructure.Services;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;

namespace PersonalPlanner.Web.Notifications;

[Authorize]
public sealed class NotificationsHub : Hub;

public sealed class BrowserPush(IConfiguration settings, IHttpClientFactory clients, ILogger<BrowserPush> log)
{
    public string? PublicKey => Configured ? settings["Push:PublicKey"] : null;
    private bool Configured => !string.IsNullOrWhiteSpace(settings["Push:PublicKey"])
        && !string.IsNullOrWhiteSpace(settings["Push:PrivateKey"]) && !string.IsNullOrWhiteSpace(settings["Push:Subject"]);

    public static bool ValidEndpoint(string? endpoint)
    {
        if (endpoint is null || endpoint.Length > 2048 || !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.Port != 443 || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0)
            return false;
        var host = uri.IdnHost;
        return host is "fcm.googleapis.com" or "updates.push.services.mozilla.com" or "web.push.apple.com"
            || host.EndsWith(".push.apple.com", StringComparison.Ordinal)
            || host.EndsWith(".notify.windows.com", StringComparison.Ordinal);
    }

    public async Task<PushResult> SendAsync(PlannerPushSubscription device, string tag, bool test, CancellationToken ct)
    {
        if (!Configured || !ValidEndpoint(device.Endpoint)) return PushResult.Unavailable;
        using var client = clients.CreateClient("PlannerWebPush");
        var push = new PushServiceClient(client) { AutoRetryAfter = false };
        var payload = JsonSerializer.Serialize(new
        {
            title = "Personal Planner",
            body = test ? "Thiết bị đã nhận thông báo thử." : "Bạn có thông báo mới.",
            url = "/notifications/center",
            tag
        });
        try
        {
            var subscription = new PushSubscription { Endpoint = device.Endpoint };
            subscription.SetKey(PushEncryptionKeyName.P256DH, device.PublicKey);
            subscription.SetKey(PushEncryptionKeyName.Auth, device.AuthSecret);
            using var credentials = new VapidAuthentication(PublicKey, settings["Push:PrivateKey"]) { Subject = settings["Push:Subject"] };
            await push.RequestPushMessageDeliveryAsync(subscription, new PushMessage(payload)
            {
                Topic = tag,
                TimeToLive = test ? 120 : 900
            }, credentials, ct);
            return PushResult.Delivered;
        }
        catch (PushServiceClientException ex) when (ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
        {
            return PushResult.Expired;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            log.LogWarning("Push delivery failed ({ExceptionType})", ex.GetType().Name);
            return PushResult.Unavailable;
        }
    }
}

public enum PushResult { Delivered, Expired, Unavailable }

public sealed class NotificationDelivery(PlannerDb db, BrowserPush push, WeeklyRoutines routines)
{
    public async Task FlushAsync(CancellationToken ct)
    {
        if (push.PublicKey is null) return;
        var now = DateTime.UtcNow;
        var ids = await db.Notifications.AsNoTracking().Where(x => x.PushCompletedAt == null && x.NextPushAt <= now)
            .OrderBy(x => x.NextPushAt).Select(x => x.Id).Take(35).ToListAsync(ct);
        foreach (var id in ids)
        {
            try { await SendAsync(id, ct); }
            finally { db.ChangeTracker.Clear(); }
        }
    }

    private async Task SendAsync(long id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync($"push:{id}", ct);
        var notice = await db.Notifications.SingleOrDefaultAsync(x => x.Id == id, ct);
        var now = DateTime.UtcNow;
        if (notice is null || notice.PushCompletedAt.HasValue || notice.NextPushAt > now) return;
        var owner = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == notice.UserId, ct);
        var prefs = await db.NotificationPreferences.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == notice.UserId, ct);
        if (owner is null || !owner.NotificationsEnabled || notice.ReadAt != null || notice.DeletedAt != null ||
            notice.CreatedAt < now.AddHours(-12) || !await StillRelevantAsync(notice, owner.TimeZone, prefs?.LeadMinutes ?? 15, now, ct))
        {
            notice.PushCompletedAt = now;
        }
        else
        {
            var quietEnd = PlannerNotices.QuietEnd(now, prefs, owner.TimeZone);
            if (quietEnd.HasValue) notice.NextPushAt = quietEnd;
            else
            {
                var sent = await db.PushDeliveries.Where(x => x.NotificationId == id).Select(x => x.SubscriptionId).ToListAsync(ct);
                var devices = await db.PushSubscriptions.Where(x => x.UserId == notice.UserId && x.CreatedAt <= notice.NextPushAt
                    && !sent.Contains(x.Id)).ToListAsync(ct);
                var retry = false;
                foreach (var device in devices)
                {
                    var result = await push.SendAsync(device, $"planner-{id}", false, ct);
                    if (result == PushResult.Expired) db.PushSubscriptions.Remove(device);
                    else if (result == PushResult.Delivered) db.PushDeliveries.Add(new() { NotificationId = id, SubscriptionId = device.Id });
                    else retry = true;
                }
                notice.PushAttempts++;
                if (!retry || notice.PushAttempts >= 5) notice.PushCompletedAt = now;
                else notice.NextPushAt = now.AddMinutes(Math.Pow(2, notice.PushAttempts));
            }
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private async Task<bool> StillRelevantAsync(PlannerNotification notice, string zone, int lead, DateTime now, CancellationToken ct)
    {
        var parts = notice.EventKey.Split(':');
        if (parts is ["done", var completeId, var completeTicks] && int.TryParse(completeId, out var completedId) &&
            long.TryParse(completeTicks, out var completedAt) && completedAt >= DateTime.MinValue.Ticks && completedAt <= DateTime.MaxValue.Ticks)
            return await db.ScheduleItems.AsNoTracking().AnyAsync(x => x.Id == completedId && x.UserId == notice.UserId &&
                !x.IsDeleted && x.State == TaskState.Completed && x.UpdatedAt == new DateTime(completedAt), ct);
        if (parts is ["routine", var routineId, _, var ticks, var kind, ..] && int.TryParse(routineId, out var idOfRoutine)
            && long.TryParse(ticks, out var startOfRoutine))
        {
            var startUtc = new DateTime(startOfRoutine, DateTimeKind.Utc);
            if (kind == "remind" && now >= startUtc) return false;
            var slots = await routines.RangeAsync(notice.UserId, zone, startUtc, startUtc.AddMinutes(1), ct);
            return slots.Any(x => x.Id == idOfRoutine && x.Start == startUtc && x.End > now &&
                (kind != "remind" || x.Start.AddMinutes(-(x.ReminderMinutes ?? lead)) == notice.CreatedAt));
        }
        if (parts is not ["item", var id, var start, var end, ..] || !int.TryParse(id, out var itemId)
            || !long.TryParse(start, out var startTicks) || !long.TryParse(end, out var endTicks)) return true;
        var task = await db.ScheduleItems.AsNoTracking().SingleOrDefaultAsync(x => x.Id == itemId
            && x.UserId == notice.UserId && !x.IsDeleted, ct);
        if (task is null || task.StartsAt.Ticks != startTicks || task.EndsAt.Ticks != endTicks ||
            task.State is TaskState.Completed or TaskState.Skipped or TaskState.Deferred) return false;
        return parts[4] switch
        {
            "start" or "late" => task.EndsAt > now,
            "remind" => task.StartsAt > now && (task.ReminderAt ?? task.StartsAt.AddMinutes(-lead)) == notice.CreatedAt,
            _ => true
        };
    }
}

public sealed class NotificationScheduler(IServiceScopeFactory scopes, ILogger<NotificationScheduler> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(45));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try { await RunAsync(ct); }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                log.LogWarning("Notification scan failed ({ExceptionType})", ex.GetType().Name);
            }
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
        var now = DateTime.UtcNow;
        var since = now.AddDays(-1);
        var owners = await db.Users.AsNoTracking().Where(user => user.NotificationsEnabled &&
            (db.ScheduleItems.Any(x => x.UserId == user.Id && !x.IsDeleted && x.EndsAt >= since && x.StartsAt <= now.AddDays(1)) ||
             db.WeeklyRoutines.Any(x => x.UserId == user.Id) || db.Projects.Any(x => x.UserId == user.Id && x.Status == ProjectStatus.Active) ||
             db.NotificationPreferences.Any(x => x.UserId == user.Id && x.Digest)))
            .Select(x => new { x.Id, x.TimeZone }).ToListAsync(ct);
        var notices = scope.ServiceProvider.GetRequiredService<PlannerNotices>();
        var hub = scope.ServiceProvider.GetRequiredService<IHubContext<NotificationsHub>>();
        foreach (var owner in owners)
        {
            if (await notices.CollectAsync(owner.Id, owner.TimeZone, now, ct))
                await hub.Clients.User(owner.Id).SendAsync("Notification", ct);
            db.ChangeTracker.Clear();
        }
        await scope.ServiceProvider.GetRequiredService<NotificationDelivery>().FlushAsync(ct);
        await db.Notifications.Where(x => x.CreatedAt < now.AddDays(-90)
            && !x.EventKey.StartsWith("milestone:") && !x.EventKey.StartsWith("project-task:")).ExecuteDeleteAsync(ct);
    }
}
