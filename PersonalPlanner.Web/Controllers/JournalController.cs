using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.Controllers;

[Authorize, AutoValidateAntiforgeryToken, Route("journal")]
public sealed class JournalController(CurrentUser me, Productivity productivity, PlannerDb db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(DateOnly? date, string? q, CancellationToken ct)
    {
        var day = date ?? PlannerTime.Today(await me.ZoneAsync());
        var row = await productivity.ReviewAsync(me.Id, day, ct);
        var input = row is null ? new ReviewInput { Day = day } : new ReviewInput
        {
            Day = day, Focus = row.Focus, Energy = row.Energy, Understanding = row.Understanding, Satisfaction = row.Satisfaction,
            Learned = row.Learned, Unclear = row.Unclear, Mistakes = row.Mistakes, Vocabulary = row.Vocabulary,
            Distractions = row.Distractions, Improvements = row.Improvements, ToReview = row.ToReview,
            Scores = row.Scores.ToDictionary(x => x.CategoryId, x => x.Score)
        };
        return await Page(input, q, input.Scores.Keys, ct);
    }

    [HttpPost("")]
    public async Task<IActionResult> Save(ReviewInput input, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try { await productivity.SaveReviewAsync(me.Id, input, ct); TempData["Notice"] = "Đã lưu nhật ký."; return RedirectToAction(nameof(Index), new { date = input.Day?.ToString("yyyy-MM-dd") }); }
            catch (PlannerException ex) { ModelState.AddModelError("", ex.Message); }
        }
        var saved = input.Day.HasValue ? await productivity.ReviewAsync(me.Id, input.Day.Value, ct) : null;
        return await Page(input, null, saved?.Scores.Select(x => x.CategoryId) ?? [], ct);
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export(DateOnly date, string? format, CancellationToken ct)
    {
        var row = await productivity.ReviewAsync(me.Id, date, ct);
        if (row is null) return NotFound();
        var md = format == "md";
        var title = md ? "## " : "";
        var sections = new (string Name, string Text)[] { ("Đã học hoặc hoàn thành", row.Learned), ("Còn vướng", row.Unclear),
            ("Lỗi hoặc bài học", row.Mistakes), ("Thuật ngữ và ghi chú", row.Vocabulary), ("Mất tập trung", row.Distractions),
            ("Cải thiện", row.Improvements), ("Cần xem lại", row.ToReview) };
        var export = (md ? "# " : "") + $"Nhật ký {date:dd/MM/yyyy}\n\n"
            + string.Join("\n", row.Scores.Select(x => $"{x.Category.Name}: {x.Score}/10"))
            + (row.Scores.Count == 0 ? "" : $"\nTrung bình: {row.Average:0.0}/10")
            + $"\nTập trung: {row.Focus}; Năng lượng: {row.Energy}; Mức độ nắm rõ: {row.Understanding}; Hài lòng: {row.Satisfaction}\n\n"
            + string.Join("\n\n", sections.Select(x => title + x.Name + "\n" + x.Text));
        return File(Encoding.UTF8.GetBytes(export), "text/plain; charset=utf-8", $"nhat-ky-{date:yyyyMMdd}.{(md ? "md" : "txt")}");
    }

    private async Task<IActionResult> Page(ReviewInput input, string? q, IEnumerable<int> recordedScores, CancellationToken ct)
    {
        var options = await productivity.JournalCategories(me.Id).AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct);
        var recorded = recordedScores.ToArray();
        var savedOtherCategories = recorded.Except(options.Select(x => x.Id)).ToArray();
        if (savedOtherCategories.Length > 0)
            options.AddRange(await db.Categories.AsNoTracking().Where(x => x.UserId == me.Id && savedOtherCategories.Contains(x.Id)).ToListAsync(ct));
        var activities = new List<JournalActivity>();
        if (input.Day is DateOnly day && PlanningWeek.ValidDate(day))
        {
            var range = PlannerTime.Day(day, await me.ZoneAsync());
            var ids = options.Select(x => x.Id).ToArray();
            activities = await db.ScheduleItems.AsNoTracking().Where(x => x.UserId == me.Id && !x.IsDeleted &&
                    x.State != TaskState.Skipped && x.State != TaskState.Deferred && ids.Contains(x.CategoryId) &&
                    x.StartsAt < range.End && x.EndsAt > range.Start)
                .OrderBy(x => x.StartsAt).Select(x => new JournalActivity(x.CategoryId, x.Title)).ToListAsync(ct);
            var projectTasks = await (from project in db.Projects.AsNoTracking()
                join task in db.ProjectTasks.AsNoTracking() on project.Id equals task.ProjectId
                where project.UserId == me.Id && ids.Contains(project.CategoryId) && task.Due == day
                orderby task.Id
                select new JournalActivity(project.CategoryId, task.Title)).ToListAsync(ct);
            activities.AddRange(projectTasks);
        }
        var listed = activities.Select(x => x.CategoryId).Concat(input.Scores.Keys).Concat(recorded).ToHashSet();
        ViewBag.JournalActivities = activities.ToLookup(x => x.CategoryId, x => x.Title);
        ViewBag.RatingCategories = options.Where(x => listed.Contains(x.Id)).ToArray();
        ViewBag.OtherCategories = options.Where(x => !listed.Contains(x.Id)).ToArray();
        var reviews = db.DailyReviews.AsNoTracking().Where(x => x.UserId == me.Id);
        if (!string.IsNullOrWhiteSpace(q) && q.Length <= 200)
            reviews = reviews.Where(x => x.Learned.Contains(q) || x.Unclear.Contains(q) || x.Mistakes.Contains(q)
                || x.Improvements.Contains(q) || x.Distractions.Contains(q) || x.Vocabulary.Contains(q) || x.ToReview.Contains(q));
        ViewBag.History = await reviews.OrderByDescending(x => x.Day).Take(50).ToListAsync(ct);
        ViewBag.Query = q;
        return View("Index", input);
    }

    private sealed record JournalActivity(int CategoryId, string Title);
}
