using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.Controllers;

[Authorize, AutoValidateAntiforgeryToken, Route("projects")]
public sealed class ProjectsController(CurrentUser me, Projects projects, PlannerSchedules schedules, Productivity productivity,
    TimeBudgets budgets, ProjectRoadmaps roadmaps, ProjectDailyTasks dailyTasks, ProgressTracking tracking, AiSchedules ai) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) => View(await projects.ListAsync(me.Id, ct));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, int? task, DateOnly? day, bool allDays, int? expandedTask, CancellationToken ct)
    {
        var row = await projects.ReadAsync(me.Id, id, ct);
        var selectedTask = row.Tasks.SingleOrDefault(x => x.Id == task);
        ViewBag.Task = selectedTask;
        ViewBag.ExpandedTask = expandedTask;
        var zone = await me.ZoneAsync();
        var today = PlannerTime.Today(zone);
        ViewBag.Zone = zone;
        ViewBag.Today = today;
        var taskDay = day ?? selectedTask?.Due ?? (today < row.Start ? row.Start : today > row.Due ? row.Due : today);
        ViewBag.Progress = await tracking.ProjectAsync(me.Id, id, ct, allDays ? null : taskDay);
        ViewBag.TaskDay = taskDay;
        ViewBag.FilterTaskDay = allDays ? (DateOnly?)null : taskDay;
        return View(row);
    }

    [HttpGet("edit/{id:int?}")]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var today = PlannerTime.Today(await me.ZoneAsync());
        var row = id == 0 ? null : await projects.ReadAsync(me.Id, id, ct);
        return await EditPage(id, row is null ? new ProjectInput { Start = today, Due = today.AddMonths(1) } :
            new ProjectInput { Name = row.Name, CategoryId = row.CategoryId, Description = row.Description,
                Level = row.Level, Outcome = row.Outcome, Start = row.Start, Due = row.Due, Priority = row.Priority,
                Status = row.Status, GoalIds = row.Goals.Select(x => x.GoalId).ToArray() }, ct);
    }

    [HttpPost("edit/{id:int?}")]
    public async Task<IActionResult> Edit(int id, ProjectInput input, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try { return RedirectToAction(nameof(Details), new { id = await projects.SaveAsync(me.Id, id, input, ct) }); }
            catch (PlannerException ex) when (ex.Status != 404) { ModelState.AddError(ex); }
        }
        return await EditPage(id, input, ct);
    }

    [HttpPost("{id:int}/task")]
    public Task<IActionResult> TaskSave(int id, int taskId, ProjectTaskInput input, CancellationToken ct) =>
        Run(id, () => projects.SaveTaskAsync(me.Id, id, taskId, input, ct), input.Due, "project-task", taskId);

    [HttpPost("{id:int}/milestone")]
    public Task<IActionResult> Milestone(int id, int milestoneId, string title, DateOnly due, CancellationToken ct) =>
        Run(id, () => projects.SaveMilestoneAsync(me.Id, id, milestoneId, title, due, ct), scope: $"milestone-{milestoneId}");

    [HttpPost("{id:int}/complete")]
    public Task<IActionResult> Complete(int id, string item, int itemId, bool done, DateOnly? day, bool allDays,
        int? selectedTask, CancellationToken ct) =>
        Run(id, () => projects.SetCompletionAsync(me.Id, id, item, itemId, done, ct), day, allDays: allDays, selectedTask: selectedTask);

    [HttpPost("{id:int}/task-day")]
    public IActionResult ViewTaskDay(int id, DateOnly? day)
    {
        if (day == null && ModelState.IsValid) ModelState.AddModelError("day", "Chọn ngày cần xem.");
        return ReturnToTaskDay(id, day);
    }

    [HttpGet("budgets")]
    public async Task<IActionResult> Budget(DateOnly? date, CancellationToken ct)
    {
        var zone = await me.ZoneAsync();
        var day = date ?? PlannerTime.Today(zone);
        var week = PlanningWeek.Monday(day);
        ViewBag.Week = week;
        ViewBag.Today = day;
        return View(await budgets.WeekAsync(me.Id, day, zone, ct));
    }

    [HttpPost("{id:int}/budget")]
    public Task<IActionResult> BudgetSave(int id, BudgetInput input, CancellationToken ct) =>
        Run(id, () => budgets.SaveAsync(me.Id, id, input, ct), scope: "project-budget");

    [HttpPost("{id:int}/budget/override")]
    public Task<IActionResult> Override(int id, DateOnly? date, int? weekday, int minimum, int desired, int maximum, bool remove, CancellationToken ct) =>
        Run(id, () => budgets.OverrideAsync(me.Id, id, date, weekday, minimum, desired, maximum, remove, ct),
            scope: remove ? null : "budget-override");

    [HttpPost("{id:int}/roadmap"), Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("ai")]
    public async Task<IActionResult> Roadmap(int id, CancellationToken ct)
    {
        try { return View(await roadmaps.ProposeAsync(me.Id, id, await me.ZoneAsync(), ct)); }
        catch (PlannerException ex) when (ex.Status != 404) { TempData["Error"] = ex.Message; return RedirectToAction(nameof(Details), new { id }); }
    }

    [HttpPost("{id:int}/roadmap/confirm")]
    public async Task<IActionResult> ConfirmRoadmap(int id, Guid draft, CancellationToken ct)
    {
        if (!ModelState.IsValid || draft == Guid.Empty) TempData["Error"] = "Chọn một bản nháp lộ trình hợp lệ.";
        else
        {
            try
            {
                var result = await roadmaps.ConfirmAsync(me.Id, id, draft, ct);
                TempData["Notice"] = result.AlreadyConfirmed ? "Lộ trình này đã được thêm vào dự án."
                    : result.Milestones == 0 ? "Các cột mốc trong bản nháp đã có trong dự án."
                    : $"Đã thêm {result.Milestones} cột mốc vào lộ trình.";
            }
            catch (PlannerException ex) when (ex.Status != 404) { TempData["Error"] = ex.Message; }
        }
        return RedirectToAction(nameof(Details), null, new { id }, "project-roadmap");
    }

    [HttpPost("{id:int}/daily-tasks"), Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("ai")]
    public async Task<IActionResult> DailyTasks(int id, DateOnly? day, int? minutes, CancellationToken ct)
    {
        if (!day.HasValue && ModelState.IsValid) ModelState.AddModelError("day", "Chọn ngày thực hiện.");
        if (ModelState.IsValid && day.HasValue)
        {
            try { return View("DailyTasks", await dailyTasks.ProposeAsync(me.Id, id, await me.ZoneAsync(), day.Value, minutes, ct)); }
            catch (PlannerException ex) when (ex.Status != 404) { ModelState.AddError(ex); }
        }
        return ReturnToTaskDay(id, day);
    }

    [HttpPost("{id:int}/daily-tasks/confirm")]
    public async Task<IActionResult> ConfirmDailyTasks(int id, Guid draft, DateOnly? day, CancellationToken ct)
    {
        if (!ModelState.IsValid || draft == Guid.Empty) TempData["Error"] = "Chọn một bản nháp nhiệm vụ hợp lệ.";
        else
        {
            try
            {
                var result = await dailyTasks.ConfirmAsync(me.Id, id, await me.ZoneAsync(), draft, ct);
                day = result.Day;
                TempData["Notice"] = result.AlreadyConfirmed ? "Đề xuất này đã được lưu."
                    : $"Đã thêm {result.Count} nhiệm vụ cho ngày {result.Day:dd/MM/yyyy}. Chọn Xếp lịch để phân giờ.";
            }
            catch (PlannerException ex) when (ex.Status != 404) { TempData["Error"] = ex.Message; }
        }
        return RedirectToAction(nameof(Details), null, new { id, day = day?.ToString("yyyy-MM-dd") }, "project-tasks");
    }

    [HttpPost("{id:int}/schedule-day")]
    public async Task<IActionResult> ScheduleDay(int id, DateOnly? day, CancellationToken ct)
    {
        if (ModelState.IsValid && day is DateOnly selected)
        {
            try
            {
                var draft = await ai.PlanProjectsAsync(me.Id, await me.ZoneAsync(), selected, ct, projectForDay: id);
                return RedirectToAction("Draft", "AiSchedule", new { id = draft.Id });
            }
            catch (PlannerException ex) { ModelState.AddModelError("day", ex.Message); }
        }
        else if (ModelState.IsValid) ModelState.AddModelError("day", "Chọn ngày cần xếp lịch.");
        return ReturnToTaskDay(id, day);
    }

    private RedirectToActionResult ReturnToTaskDay(int id, DateOnly? day)
    {
        if (!ModelState.IsValid) this.KeepFormErrors("project-day");
        return RedirectToAction(nameof(Details), null, new { id, day = day?.ToString("yyyy-MM-dd") }, "project-tasks");
    }

    private async Task<IActionResult> Run(int id, Func<Task> action, DateOnly? taskDay = null, string? scope = null, int taskId = 0,
        bool allDays = false, int? selectedTask = null)
    {
        if (ModelState.IsValid)
        {
            try { await action(); TempData["Notice"] = "Đã lưu."; }
            catch (PlannerException ex) when (ex.Status != 404) { ModelState.AddError(ex); }
        }
        if (!ModelState.IsValid)
        {
            if (scope != null) this.KeepFormErrors(scope);
            else TempData["Error"] = ModelState.Values.SelectMany(x => x.Errors).Select(InlineValidation.Message).FirstOrDefault();
        }
        var editingTask = !ModelState.IsValid && taskId > 0 ? taskId : (int?)null;
        var section = selectedTask is > 0 ? $"project-task-{selectedTask}" : editingTask.HasValue ? "task-editor" : "project-tasks";
        return taskDay is DateOnly day && PlanningWeek.ValidDate(day)
            ? RedirectToAction(nameof(Details), null, new { id, task = editingTask, day = day.ToString("yyyy-MM-dd"), allDays, expandedTask = selectedTask }, section)
            : RedirectToAction(nameof(Details), new { id, task = editingTask, allDays });
    }

    private async Task<IActionResult> EditPage(int id, ProjectInput input, CancellationToken ct)
    {
        ViewBag.Id = id;
        ViewBag.Categories = await schedules.CategoriesAsync(me.Id, ct);
        ViewBag.Goals = await productivity.Goals(me.Id).AsNoTracking().OrderBy(x => x.DueOn).ToListAsync(ct);
        return View("Edit", input);
    }
}
