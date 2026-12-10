using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.Controllers;

[Authorize, AutoValidateAntiforgeryToken, Route("backlog")]
public sealed class BacklogController(CurrentUser me, Backlog backlog, PlannerDb db, TimeBudgets budgets, Productivity productivity) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(int? id, string? mode, DateOnly? date, CancellationToken ct)
    {
        var zone = await me.ZoneAsync();
        var today = PlannerTime.Today(zone);
        ViewBag.Today = today;
        ViewBag.Zone = zone;
        if (id.HasValue && mode is not null)
        {
            try { ViewBag.Plan = await backlog.PreviewAsync(me.Id, zone, id.Value, date ?? today, mode, ct); }
            catch (PlannerException ex) when (ex.Status != 404) { ViewBag.Error = ex.Message; }
        }
        var tasks = await db.Projects.AsNoTracking().Where(x => x.UserId == me.Id && x.Status == ProjectStatus.Active)
            .SelectMany(x => x.Tasks.Where(t => !t.Completed).Select(t => new { ProjectId = x.Id, TaskId = t.Id, x.Name, t.Title, t.Due }))
            .OrderBy(x => x.Due).Take(20).ToListAsync(ct);
        ViewBag.OpenTasks = tasks.Select(x => new BacklogTask(x.ProjectId, x.TaskId, x.Name, x.Title, x.Due)).ToArray();
        ViewBag.Review = await db.DailyReviews.AsNoTracking().Where(x => x.UserId == me.Id && x.Unclear != "")
            .OrderByDescending(x => x.Day).Select(x => x.Unclear).FirstOrDefaultAsync(ct);
        ViewBag.Shortfalls = (await budgets.WeekAsync(me.Id, today, zone, ct)).Where(x => x.Remaining > 0).ToArray();
        var cutoff = today.AddDays(7).ToDateTime(TimeOnly.MinValue);
        ViewBag.GoalsAtRisk = (await productivity.Goals(me.Id).AsNoTracking()
            .Where(x => x.DueOn <= cutoff).OrderBy(x => x.DueOn).Take(20).ToListAsync(ct))
            .Where(x => x.Progress < 100).Take(5).ToArray();
        return View(await backlog.ListAsync(me.Id, DateTime.UtcNow, ct));
    }

    [HttpPost("apply")]
    public Task<IActionResult> Apply(int id, DateOnly date, string mode, string? expected, CancellationToken ct) =>
        Run(async () => await backlog.ApplyAsync(me.Id, await me.ZoneAsync(), id, date, mode, ct, expected ?? ""));

    [HttpPost("update")]
    public Task<IActionResult> Update(int id, Priority priority, bool skip, CancellationToken ct) =>
        Run(() => backlog.UpdateAsync(me.Id, id, priority, skip, ct));

    private async Task<IActionResult> Run(Func<Task> apply)
    {
        try { await apply(); TempData["Notice"] = "Đã cập nhật công việc tồn đọng."; }
        catch (PlannerException ex) when (ex.Status != 404) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Index));
    }
}

public sealed record BacklogTask(int ProjectId, int TaskId, string Project, string Title, DateOnly Due);
