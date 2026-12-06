using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;
using PersonalPlanner.Web.ViewModels;

namespace PersonalPlanner.Web.Controllers;

[Authorize, AutoValidateAntiforgeryToken, Route("calendar")]
public sealed class CalendarController(CurrentUser me, PlannerSchedules schedules) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(DateOnly? date, string? mode)
    {
        var zone = await me.ZoneAsync();
        return View(new CalendarPage(date ?? PlannerTime.Today(zone), zone,
            mode is "timeGridDay" or "timeGridWeek" or "listWeek" ? mode : "dayGridMonth"));
    }

    [HttpGet("events")]
    public async Task<IActionResult> Events(DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
    {
        if (end <= start || (end - start).TotalDays > 62) return BadRequest();
        var items = await schedules.RangeAsync(me.Id, start.UtcDateTime, end.UtcDateTime, ct);
        return Ok(items.Select(x => new { x.Id, x.Title, Start = PlannerTime.IsoUtc(x.StartsAt), End = PlannerTime.IsoUtc(x.EndsAt),
            Color = x.DisplayColor, TextColor = "#13243b", Url = Url.Action("Details", "Schedule", new { x.Id }),
            ExtendedProps = new { x.PlannedMinutes, Study = x.Category.Kind == PersonalPlanner.Domain.Entities.CategoryKind.Study,
                Done = x.State == PersonalPlanner.Domain.Entities.TaskState.Completed } }));
    }

    [HttpPost("move")]
    public async Task<IActionResult> Move(int id, DateTimeOffset start, DateTimeOffset end, bool accept, CancellationToken ct)
    {
        await schedules.MoveAsync(me.Id, id, start.UtcDateTime, end.UtcDateTime, accept, ct);
        return NoContent();
    }
}
