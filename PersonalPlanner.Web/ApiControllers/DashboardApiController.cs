using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Application.Services;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.ApiControllers;

[ApiController, Authorize(Policy = "Api"), Route("api/dashboard")]
public sealed class DashboardApiController(CurrentUser me, PlannerSchedules schedules) : ControllerBase
{
    [HttpGet("summary")]
    public async Task<DailySummary> Summary(DateOnly? date, CancellationToken ct)
    {
        var zone = await me.ZoneAsync();
        var range = PlannerTime.Day(date ?? PlannerTime.Today(zone), zone);
        return Analytics.Summarize(await schedules.RangeAsync(me.Id, range.Start, range.End, ct),
            range.Start, range.End, DateTime.UtcNow);
    }

    [HttpGet("time-distribution")]
    public async Task<IActionResult> Distribution(DateOnly? date, CancellationToken ct)
    {
        var zone = await me.ZoneAsync();
        var range = PlannerTime.Day(date ?? PlannerTime.Today(zone), zone);
        var rows = await schedules.RangeAsync(me.Id, range.Start, range.End, ct);
        return Ok(rows.GroupBy(x => x.CategoryId).Select(g => new { Category = g.First().Category.Name,
            Minutes = g.Sum(x => x.MinutesWithin(range.Start, range.End)) }));
    }

    [HttpGet("weekly-progress")]
    public async Task<IActionResult> Week(DateOnly? date, CancellationToken ct)
    {
        var zone = await me.ZoneAsync();
        var day = date ?? PlannerTime.Today(zone);
        var rows = await schedules.RangeAsync(me.Id, PlannerTime.Day(day.AddDays(-6), zone).Start,
            PlannerTime.Day(day, zone).End, ct);
        return Ok(Enumerable.Range(-6, 7).Select(i =>
        {
            var date = day.AddDays(i);
            var range = PlannerTime.Day(date, zone);
            return new { Date = date, Summary = Analytics.Summarize(rows, range.Start, range.End, DateTime.UtcNow) };
        }));
    }

    [HttpGet("upcoming-task")]
    public async Task<IActionResult> Upcoming(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var rows = await schedules.RangeAsync(me.Id, now, now.AddDays(7), ct);
        var next = rows.FirstOrDefault(x => x.IsOpen && x.StartsAt > now);
        return next is null ? NoContent() : Ok(new { next.Id, next.Title, Start = PlannerTime.IsoUtc(next.StartsAt) });
    }
}
