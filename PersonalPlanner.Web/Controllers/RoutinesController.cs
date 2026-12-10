using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.Controllers;

[Authorize, AutoValidateAntiforgeryToken, Route("routines")]
public sealed class RoutinesController(CurrentUser me, WeeklyRoutines routines, PlannerSchedules schedules, Projects projects) : Controller
{
    [HttpGet("")]
    public Task<IActionResult> Index(DateOnly? date, int? id, CancellationToken ct) =>
        PageAsync(date, id, null, null, ct);

    private async Task<IActionResult> PageAsync(DateOnly? date, int? id, RoutineInput? input, DateOnly? future, CancellationToken ct)
    {
        var zone = await me.ZoneAsync();
        var day = date ?? PlannerTime.Today(zone);
        var week = PlanningWeek.Monday(day);
        var rows = await routines.ListAsync(me.Id, ct);
        var edit = rows.SingleOrDefault(x => x.Id == id);
        if (id.HasValue && edit is null) return NotFound();
        ViewBag.Week = week;
        ViewBag.Zone = zone;
        ViewBag.Slots = await routines.RangeAsync(me.Id, zone, PlannerTime.Day(week, zone).Start, PlannerTime.Day(week.AddDays(7), zone).Start, ct);
        ViewBag.Categories = await schedules.CategoriesAsync(me.Id, ct);
        ViewBag.Projects = await projects.ListAsync(me.Id, ct);
        ViewBag.Edit = edit;
        ViewBag.Routine = input ?? new RoutineInput
        {
            Title = edit?.Title ?? "",
            CategoryId = edit?.CategoryId ?? 0,
            ProjectId = edit?.ProjectId,
            Days = PlanningWeek.Days.Where(d => edit?.Days.HasFlag(d.Day) == true).Select(d => d.Day).ToArray(),
            Begins = edit?.Begins ?? new TimeOnly(8, 0),
            Ends = edit?.Ends ?? new TimeOnly(9, 0),
            EffectiveFrom = edit?.EffectiveFrom ?? week,
            EffectiveThrough = edit?.EffectiveThrough,
            Locked = edit?.Locked ?? true,
            ReminderMinutes = edit?.ReminderMinutes
        };
        ViewBag.Future = future;
        return View(nameof(Index), rows);
    }

    [HttpPost("save")]
    public async Task<IActionResult> Save(int? id, DateOnly? date, DateOnly? future, RoutineInput input, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await routines.SaveAsync(me.Id, await me.ZoneAsync(), id ?? 0, input, future, ct);
                TempData["Notice"] = "Đã lưu lịch cố định.";
                return RedirectToAction(nameof(Index), new { date = (future ?? input.EffectiveFrom).ToString("yyyy-MM-dd") });
            }
            catch (PlannerException ex) when (ex.Status != 404) { ModelState.AddError(ex); }
        }
        if (ModelState.TryGetValue("id", out var invalidId) && invalidId.Errors.Count > 0)
            ModelState.AddModelError("", "Lịch đang sửa không hợp lệ. Hãy mở lại từ danh sách.");
        return await PageAsync(date, id is > 0 ? id : null, input, future, ct);
    }

    [HttpPost("occurrence")]
    public Task<IActionResult> Occurrence(int id, DateOnly day, DateTime? start, DateTime? end, bool cancel, CancellationToken ct) =>
        Run(zone => routines.ChangeOccurrenceAsync(me.Id, zone, id, day, start, end, cancel, ct), $"routine-{id}-{day:yyyyMMdd}",
            new { date = day.ToString("yyyy-MM-dd") });

    [HttpPost("delete")]
    public Task<IActionResult> Delete(int id, CancellationToken ct) => Run(_ => routines.DeleteAsync(me.Id, id, ct));

    private async Task<IActionResult> Run(Func<string, Task> change, string? scope = null, object? returnValues = null)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await change(await me.ZoneAsync());
                TempData["Notice"] = "Đã cập nhật lịch cố định.";
                return RedirectToAction(nameof(Index));
            }
            catch (PlannerException ex) when (ex.Status != 404) { ModelState.AddError(ex); }
        }
        if (scope != null) this.KeepFormErrors(scope);
        else TempData["Error"] = ModelState.Values.SelectMany(x => x.Errors).Select(InlineValidation.Message).FirstOrDefault();
        return RedirectToAction(nameof(Index), returnValues);
    }
}
