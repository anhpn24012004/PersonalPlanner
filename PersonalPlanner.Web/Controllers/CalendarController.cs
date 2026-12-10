using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;
using PersonalPlanner.Web.ViewModels;

namespace PersonalPlanner.Web.Controllers;

[Authorize, AutoValidateAntiforgeryToken, Route("calendar")]
public sealed class CalendarController(CurrentUser me, PlannerSchedules schedules, WeeklyRoutines routines) : Controller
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
        var slots = await routines.RangeAsync(me.Id, await me.ZoneAsync(), start.UtcDateTime, end.UtcDateTime, ct);
        var calendar = items.Select(x => new { Id = x.Id.ToString(), x.Title, Start = PlannerTime.IsoUtc(x.StartsAt), End = PlannerTime.IsoUtc(x.EndsAt),
            Color = x.DisplayColor, TextColor = "#13243b", Url = Url.Action("Details", "Schedule", new { x.Id }),
            ExtendedProps = new { x.PlannedMinutes, Study = x.Category.Kind == PersonalPlanner.Domain.Entities.CategoryKind.Study,
                Done = x.State == PersonalPlanner.Domain.Entities.TaskState.Completed, Routine = (int?)null, OriginalDay = (string?)null } });
        return Ok(calendar.Concat(slots.Select(x => new { Id = $"routine-{x.Id}-{x.Day:yyyy-MM-dd}", x.Title,
            Start = PlannerTime.IsoUtc(x.Start), End = PlannerTime.IsoUtc(x.End), x.Color, TextColor = "#13243b",
            Url = Url.Action("Index", "Routines", new { id = x.Id, date = x.Day.ToString("yyyy-MM-dd") }),
            ExtendedProps = new { PlannedMinutes = (int)(x.End - x.Start).TotalMinutes, Study = false,
                Done = false, Routine = (int?)x.Id, OriginalDay = (string?)x.Day.ToString("yyyy-MM-dd") } })));
    }

    [HttpPost("routine-move")]
    public async Task<IActionResult> MoveRoutine(int id, DateOnly date, DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
    {
        var zone = await me.ZoneAsync();
        await routines.ChangeOccurrenceAsync(me.Id, zone, id, date, PlannerTime.Local(start.UtcDateTime, zone),
            PlannerTime.Local(end.UtcDateTime, zone), false, ct);
        return NoContent();
    }

    [HttpPost("move")]
    public async Task<IActionResult> Move(int id, DateTimeOffset start, DateTimeOffset end, bool accept, CancellationToken ct)
    {
        await schedules.MoveAsync(me.Id, await me.ZoneAsync(), id, start.UtcDateTime, end.UtcDateTime, accept, ct);
        return NoContent();
    }
}
