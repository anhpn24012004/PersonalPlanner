using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.Controllers;

[Authorize, AutoValidateAntiforgeryToken, Route("goals")]
public sealed class GoalController(CurrentUser me, Productivity productivity, PlannerSchedules planner) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) =>
        View(await productivity.Goals(me.Id).AsNoTracking().OrderBy(x => x.DueOn).ToListAsync(ct));

    [HttpGet("edit/{id:int?}")]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var day = PlannerTime.Today(await me.ZoneAsync());
        var model = new GoalInput { Start = day, Due = day.AddDays(6) };
        if (id > 0)
        {
            var row = await productivity.Goals(me.Id).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            if (row is null) return NotFound();
            model = new GoalInput { Title = row.Title, Description = row.Description, CategoryId = row.CategoryId, Metric = row.Metric,
                Target = row.Target, Period = row.Period, Start = DateOnly.FromDateTime(row.StartsOn), Due = DateOnly.FromDateTime(row.DueOn),
                LinkedItems = row.Links.Select(x => x.ScheduleItemId).ToList(), Milestones = string.Join("\n", row.Milestones.Select(x => x.Title)) };
        }
        return await Editor(id, model, ct);
    }

    [HttpPost("edit/{id:int?}")]
    public async Task<IActionResult> Edit(int id, GoalInput input, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try { await productivity.SaveGoalAsync(me.Id, id, input, ct); TempData["Notice"] = "Đã lưu mục tiêu."; return RedirectToAction(nameof(Index)); }
            catch (PlannerException e) when (e.Status != 404) { ModelState.AddModelError("", e.Message); }
        }
        return await Editor(id, input, ct);
    }

    [HttpPost("milestone/{id:int}")]
    public async Task<IActionResult> Milestone(int id, CancellationToken ct)
    {
        await productivity.ToggleMilestoneAsync(me.Id, id, ct);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("delete/{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await productivity.DeleteGoalAsync(me.Id, id, ct);
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> Editor(int id, GoalInput input, CancellationToken ct)
    {
        ViewBag.Id = id;
        ViewBag.Categories = await planner.CategoriesAsync(me.Id, ct);
        var zone = await me.ZoneAsync();
        var day = PlannerTime.Today(zone);
        var from = PlannerTime.Day((input.Start ?? day).AddDays(-7), zone).Start;
        var to = PlannerTime.Day((input.Due ?? day).AddDays(7), zone).End;
        ViewBag.Schedule = await planner.Query(me.Id).AsNoTracking().Where(x => x.StartsAt >= from && x.StartsAt < to
            || input.LinkedItems.Contains(x.Id)).OrderByDescending(x => x.StartsAt).Take(150).ToListAsync(ct);
        ViewBag.Zone = zone;
        return View("Edit", input);
    }
}
