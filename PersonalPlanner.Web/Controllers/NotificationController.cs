using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.Controllers;

[Authorize, AutoValidateAntiforgeryToken, Route("notifications")]
public sealed class NotificationController(CurrentUser me, PlannerDb db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) => Ok(await List(ct));

    [HttpGet("/api/notifications"), Authorize(Policy = "Api")]
    public async Task<IActionResult> Api(CancellationToken ct) => Ok(await List(ct));

    [HttpPost("dismiss/{id:int}")]
    public async Task<IActionResult> Dismiss(int id, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var updated = await db.ScheduleItems.Where(x => x.UserId == me.Id && x.Id == id && !x.IsDeleted && x.ReminderAt <= now)
            .ExecuteUpdateAsync(x => x.SetProperty(y => y.ReminderShownAt, now), ct);
        return updated == 0 ? NotFound() : NoContent();
    }

    private async Task<object> List(CancellationToken ct)
    {
        if (!(await me.GetAsync()).NotificationsEnabled) return Array.Empty<object>();
        var now = DateTime.UtcNow;
        var rows = await db.ScheduleItems.AsNoTracking().Where(x => x.UserId == me.Id && !x.IsDeleted
            && x.ReminderAt <= now && x.ReminderShownAt == null && x.EndsAt > now
            && x.State != TaskState.Completed && x.State != TaskState.Skipped)
            .OrderBy(x => x.StartsAt).Take(20).Select(x => new { x.Id, x.Title, x.StartsAt }).ToListAsync(ct);
        return rows.Select(x => new { x.Id, x.Title, Start = PlannerTime.IsoUtc(x.StartsAt) }).ToArray();
    }
}
