using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;
using PersonalPlanner.Web.ViewModels;

namespace PersonalPlanner.Web.Controllers;

[Authorize, AutoValidateAntiforgeryToken, Route("schedule")]
public sealed class ScheduleController(CurrentUser me, PlannerSchedules planner, AiSchedules ai, PlannerDb db, StudyContent study, Projects projects,
    ProgressTracking tracking, Productivity productivity) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(DateOnly? date, string? q, int? category, string? status,
        Priority? priority, bool study, bool allDates, int page, CancellationToken ct)
    {
        var zone = await me.ZoneAsync();
        var day = date ?? PlannerTime.Today(zone);
        var (start, end) = PlannerTime.Day(day, zone);
        var now = DateTime.UtcNow;
        var query = planner.Query(me.Id).AsNoTracking();
        if (!allDates) query = query.Where(x => x.StartsAt < end && x.EndsAt > start);
        if (study) query = query.Where(x => x.Category.Kind == CategoryKind.Study);
        if (category is int cat) query = query.Where(x => x.CategoryId == cat);
        if (priority is Priority level) query = query.Where(x => x.Priority == level);
        if (string.Equals(status, "Due", StringComparison.OrdinalIgnoreCase))
        {
            status = "Due";
            query = query.Where(x => x.State == TaskState.Pending && x.StartsAt <= now && x.EndsAt > now);
        }
        else if (Enum.TryParse<TaskState>(status, true, out var state) && Enum.IsDefined(state))
        {
            status = state.ToString();
            query = state switch
            {
                TaskState.Pending => query.Where(x => x.State == TaskState.Pending && x.StartsAt > now),
                TaskState.Overdue => query.Where(x => x.State == TaskState.Overdue || (x.EndsAt <= now && x.State != TaskState.Completed
                    && x.State != TaskState.Skipped && x.State != TaskState.Deferred)),
                TaskState.Active or TaskState.Paused => query.Where(x => x.State == state && x.EndsAt > now),
                _ => query.Where(x => x.State == state)
            };
        }
        else status = null;
        var term = q?.Trim();
        if (!string.IsNullOrWhiteSpace(term) && term.Length <= 200)
            query = query.Where(x => x.Title.Contains(term) || x.Description.Contains(term));
        page = Math.Clamp(page, 1, 1000);
        var items = await query.Include(x => x.Assignments).ThenInclude(x => x.Task)
            .OrderBy(x => x.StartsAt).ThenBy(x => x.Id).Skip((page - 1) * 50).Take(50).ToListAsync(ct);
        return View(new SchedulePage(day, zone, items, await planner.CategoriesAsync(me.Id, ct), q, category, status, priority, study, allDates, page));
    }

    [HttpGet("details/{id:int}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Details(int id, bool panel, CancellationToken ct)
    {
        var item = await planner.FindAsync(me.Id, id, ct);
        if (item is null) return NotFound();
        ViewBag.Attachments = await study.AttachmentsAsync(me.Id, id, ct);
        if (item.Category.Kind == CategoryKind.Study && item.Assignments.Count > 0)
            ViewBag.StudyMaterial = await ai.StudyContentAsync(me.Id, id, ct);
        if (item.ProjectId is int project)
        {
            var source = await db.Projects.AsNoTracking().Where(x => x.Id == project && x.UserId == me.Id)
                .Select(x => new { x.Name, Goals = x.Goals.Select(g => g.Goal.Title).Take(8).ToList() }).SingleOrDefaultAsync(ct);
            ViewBag.ProjectName = source?.Name;
            ViewBag.ProjectGoals = source == null ? "" : string.Join(", ", source.Goals);
        }
        ViewBag.ProjectTasks = await db.Projects.AsNoTracking().Where(p => p.UserId == me.Id && p.Status == ProjectStatus.Active &&
                (item.ProjectId == null || p.Id == item.ProjectId))
            .SelectMany(p => p.Tasks.Where(t => !t.Completed && (t.PrerequisiteId == null ||
                p.Tasks.Any(pre => pre.Id == t.PrerequisiteId && pre.Completed))),
                (p, t) => new { t.Id, Label = p.Name + " · " + t.Title, Match = p.CategoryId == item.CategoryId && t.Title == item.Title })
            .OrderByDescending(x => x.Match).ThenBy(x => x.Label).Take(200)
            .Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(x.Match ? "Gợi ý · " + x.Label : x.Label, x.Id.ToString()))
            .ToListAsync(ct);
        var model = new DetailsPage(item, await me.ZoneAsync())
        {
            FocusHistory = await productivity.TaskFocusHistoryAsync(me.Id, id, ct)
        };
        return panel ? PartialView("Details", model) : View(model);
    }

    [HttpPost("details/{id:int}/project-task")]
    public async Task<IActionResult> Assign(int id, int taskId, int minutes, bool remove, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try { await planner.AssignAsync(me.Id, id, taskId, minutes, remove, ct); }
            catch (PlannerException ex) when (ex.Status != 404) { ModelState.AddError(ex); }
        }
        if (!ModelState.IsValid) this.KeepFormErrors("schedule-assignment");
        return RedirectToAction(nameof(Details), null, new { id }, "project-assignments");
    }

    [HttpPost("details/{id:int}/project-check/{check:int}")]
    public async Task<IActionResult> ProjectCheck(int id, int check, bool done, CancellationToken ct)
    {
        await tracking.SetCheckAsync(me.Id, id, check, done, ct);
        return RedirectToAction(nameof(Details), null, new { id }, "project-assignments");
    }

    [HttpPost("details/{id:int}/prepare-study"), Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("ai")]
    public async Task<IActionResult> PrepareStudy(int id, CancellationToken ct)
    {
        try { await ai.PrepareStudyAsync(me.Id, await me.ZoneAsync(), id, ct); }
        catch (PlannerException ex) when (ex.Status != 404) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Details), null, new { id }, "study-material");
    }

    [HttpGet("edit/{id:int?}")]
    public async Task<IActionResult> Edit(int id, DateTime? start, DateTime? end, int? project, int? task, CancellationToken ct)
    {
        var zone = await me.ZoneAsync();
        var categories = await planner.CategoriesAsync(me.Id, ct);
        if (id == 0)
        {
            var from = start ?? PlannerTime.Today(zone).ToDateTime(new TimeOnly(8, 0));
            var input = new ScheduleInput { Start = from, End = end ?? from.AddHours(1),
                CategoryId = categories.FirstOrDefault()?.Id ?? 0 };
            if (project is int projectId)
            {
                var details = await projects.ReadAsync(me.Id, projectId, ct);
                var selected = details.Tasks.SingleOrDefault(x => x.Id == task);
                if (task.HasValue && selected is null) return NotFound();
                input.ProjectId = projectId;
                input.ProjectTaskId = selected?.Id;
                input.Title = selected?.Title ?? details.Name;
                if (start == null && selected != null)
                    input.Start = from = selected.Due.ToDateTime(new TimeOnly(8, 0));
                input.End = end ?? from.AddMinutes(selected?.Minutes ?? 60);
                input.CategoryId = details.CategoryId;
            }
            return View(new EditPage(0, input, categories));
        }
        var item = await planner.FindAsync(me.Id, id, ct);
        if (item is null) return NotFound();
        return View(new EditPage(id, ToInput(item, zone), categories));
    }

    [HttpPost("edit/{id:int?}")]
    public async Task<IActionResult> Edit(int id, [Bind(Prefix = "Input")] ScheduleInput input, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var item = await planner.SaveAsync(me.Id, await me.ZoneAsync(), id, input, ct);
                TempData["Notice"] = "Đã lưu công việc.";
                return RedirectToAction(nameof(Details), new { id = item });
            }
            catch (PlannerException ex) when (ex.Status != 404) { ModelState.AddError(ex, "Input."); }
            catch (ArgumentException ex) { ModelState.AddModelError("Input.Start", ex.Message); }
        }
        return View(new EditPage(id, input, await planner.CategoriesAsync(me.Id, ct)));
    }

    [HttpPost("delete/{id:int}")]
    public async Task<IActionResult> Delete(int id, DateOnly date, CancellationToken ct)
    {
        await planner.DeleteAsync(me.Id, id, ct);
        TempData["Notice"] = "Đã xóa công việc.";
        return RedirectToAction(nameof(Index), new { date });
    }

    [HttpPost("copy")]
    public async Task<IActionResult> Copy(int? id, DateOnly source, DateOnly target, bool acceptConflict, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            if (id.HasValue) this.KeepFormErrors("copy-task");
            else this.KeepFormErrors("copy-day");
            return id.HasValue ? RedirectToAction(nameof(Details), new { id }) : RedirectToAction(nameof(Index), new { date = source });
        }
        try
        {
            var count = await planner.CopyAsync(me.Id, await me.ZoneAsync(), id, source, target, acceptConflict, ct);
            TempData["Notice"] = $"Đã sao chép {count} công việc.";
            return RedirectToAction(nameof(Index), new { date = target });
        }
        catch (PlannerException e)
        {
            ModelState.AddModelError("target", e.Message);
            if (id.HasValue) this.KeepFormErrors("copy-task");
            else this.KeepFormErrors("copy-day");
            return id.HasValue ? RedirectToAction(nameof(Details), new { id }) : RedirectToAction(nameof(Index), new { date = source });
        }
    }

    [HttpPost("status/{id:int}")]
    public async Task<IActionResult> Status(int id, TaskState state, CancellationToken ct)
    {
        await planner.StatusAsync(me.Id, await me.ZoneAsync(), id, state, ct);
        return Ok(new { id, state });
    }

    [HttpPost("check/{id:int}")]
    public Task<CheckResult> Check(int id, bool done, CancellationToken ct) => planner.CheckAsync(me.Id, id, done, ct);

    [HttpGet("export")]
    public async Task<IActionResult> Export(DateOnly date, CancellationToken ct)
    {
        var doc = await ai.ExportAsync(me.Id, date, await me.ZoneAsync(), ct);
        return File(JsonSerializer.SerializeToUtf8Bytes(doc, AiDocuments.Json), "application/json", $"lich-{date:yyyy-MM-dd}.json");
    }

    [HttpPost("template")]
    public async Task<IActionResult> SaveTemplate(DateOnly date, string name, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100)
        { ModelState.AddModelError("name", "Tên mẫu cần từ 1 đến 100 ký tự."); this.KeepFormErrors("schedule-template"); return RedirectToAction(nameof(Index), new { date }); }
        var doc = await ai.ExportAsync(me.Id, date, await me.ZoneAsync(), ct);
        try { AiDocuments.Validate(doc); }
        catch (PlannerException ex) { TempData["Error"] = ex.Message; return RedirectToAction(nameof(Index), new { date }); }
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + me.Id, ct);
        if (await db.ScheduleTemplates.AnyAsync(x => x.UserId == me.Id && x.Name == name.Trim(), ct))
        { ModelState.AddModelError("name", "Tên mẫu đã được dùng."); this.KeepFormErrors("schedule-template"); return RedirectToAction(nameof(Index), new { date }); }
        db.ScheduleTemplates.Add(new ScheduleTemplate { UserId = me.Id, Name = name.Trim(),
            Items = [new ScheduleTemplateItem { ItemJson = JsonSerializer.Serialize(doc, AiDocuments.Json) }] });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        TempData["Notice"] = "Đã lưu mẫu lịch.";
        return RedirectToAction(nameof(Index), new { date });
    }

    [HttpGet("templates")]
    public async Task<IActionResult> Templates(CancellationToken ct) => View(await db.ScheduleTemplates.AsNoTracking()
        .Where(x => x.UserId == me.Id).OrderBy(x => x.Name).ToListAsync(ct));

    [HttpPost("templates/{id:int}")]
    public async Task<IActionResult> Template(int id, DateOnly date, CancellationToken ct)
    {
        var row = await db.ScheduleTemplates.AsNoTracking().Include(x => x.Items).SingleOrDefaultAsync(x => x.UserId == me.Id && x.Id == id, ct);
        if (row is null) return NotFound();
        var doc = AiDocuments.Parse(row.Items.Single().ItemJson);
        var delta = date.DayNumber - doc.Date.DayNumber;
        var shifted = doc with { Date = date, ScheduleItems = doc.ScheduleItems.Select(item =>
        {
            var oldStart = PlannerTime.Local(AiDocuments.ReadTime(item.StartAt).UtcDateTime, doc.TimeZone);
            var oldEnd = PlannerTime.Local(AiDocuments.ReadTime(item.EndAt).UtcDateTime, doc.TimeZone);
            var zone = PlannerTime.Zone(doc.TimeZone);
            string Format(DateTime time)
            {
                var utc = PlannerTime.ToUtc(time, doc.TimeZone);
                return TimeZoneInfo.ConvertTime(new DateTimeOffset(utc), zone).ToString("yyyy-MM-dd'T'HH:mm:sszzz");
            }
            return item with { StartAt = Format(oldStart.AddDays(delta)), EndAt = Format(oldEnd.AddDays(delta)) };
        }).ToArray() };
        var draft = await ai.ImportAsync(me.Id, JsonSerializer.Serialize(shifted, AiDocuments.Json), ct);
        return RedirectToAction("Draft", "AiSchedule", new { id = draft.Id });
    }

    internal static ScheduleInput ToInput(ScheduleItem x, string zone) => new()
    {
        Title = x.Title, CategoryId = x.CategoryId, Start = PlannerTime.Local(x.StartsAt, zone), End = PlannerTime.Local(x.EndsAt, zone),
        Description = x.Description, Notes = x.Notes, Details = x.Details, Objective = x.Study?.Objective, Color = x.Color,
        Code = x.Study?.SampleCode, Language = x.Study?.CodeLanguage, Understanding = x.Study?.Understanding ?? 0,
        Checklist = string.Join("\n", x.Checklist.Where(c => c.Kind == ChecklistKind.Task && c.ParentId == null).OrderBy(c => c.Position).Select(c => c.Text)),
        Resources = string.Join("\n", x.Resources.Where(r => !r.IsFile).Select(r => r.Location)),
        ProjectId = x.ProjectId, ProjectTaskId = x.ProjectTaskId,
        ActualMinutes = x.ActualMinutes, Priority = x.Priority, State = x.State, Repeat = x.Repeat, RepeatUntil = x.RepeatUntil,
        Reminder = x.ReminderAt is DateTime reminder ? PlannerTime.Local(reminder, zone) : null
    };
}
