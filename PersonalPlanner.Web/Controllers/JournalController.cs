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
public sealed class JournalController(CurrentUser me, Productivity productivity, PlannerSchedules planner, PlannerDb db) : Controller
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
        return await Page(input, q, ct);
    }

    [HttpPost("")]
    public async Task<IActionResult> Save(ReviewInput input, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try { await productivity.SaveReviewAsync(me.Id, input, ct); TempData["Notice"] = "Đã lưu nhật ký."; return RedirectToAction(nameof(Index), new { date = input.Day }); }
            catch (PlannerException ex) { ModelState.AddModelError("", ex.Message); }
        }
        return await Page(input, null, ct);
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export(DateOnly date, string? format, CancellationToken ct)
    {
        var row = await productivity.ReviewAsync(me.Id, date, ct);
        if (row is null) return NotFound();
        var md = format == "md";
        var title = md ? "## " : "";
        var sections = new (string Name, string Text)[] { ("Đã học", row.Learned), ("Chưa hiểu", row.Unclear),
            ("Lỗi viết code", row.Mistakes), ("Từ vựng", row.Vocabulary), ("Mất tập trung", row.Distractions),
            ("Cải thiện", row.Improvements), ("Cần ôn", row.ToReview) };
        var export = (md ? "# " : "") + $"Nhật ký {date:dd/MM/yyyy}\n\n"
            + string.Join("\n", row.Scores.Select(x => $"{x.Category.Name}: {x.Score}/10"))
            + $"\nTrung bình: {row.Average:0.0}/10; Tập trung: {row.Focus}; Năng lượng: {row.Energy}; Hiểu bài: {row.Understanding}; Hài lòng: {row.Satisfaction}\n\n"
            + string.Join("\n\n", sections.Select(x => title + x.Name + "\n" + x.Text));
        return File(Encoding.UTF8.GetBytes(export), "text/plain; charset=utf-8", $"nhat-ky-{date:yyyyMMdd}.{(md ? "md" : "txt")}");
    }

    private async Task<IActionResult> Page(ReviewInput input, string? q, CancellationToken ct)
    {
        ViewBag.Subjects = (await planner.CategoriesAsync(me.Id, ct)).Where(x => x.Kind == CategoryKind.Study).ToList();
        var reviews = db.DailyReviews.AsNoTracking().Where(x => x.UserId == me.Id);
        if (!string.IsNullOrWhiteSpace(q) && q.Length <= 200)
            reviews = reviews.Where(x => x.Learned.Contains(q) || x.Unclear.Contains(q) || x.Mistakes.Contains(q)
                || x.Improvements.Contains(q) || x.Distractions.Contains(q) || x.Vocabulary.Contains(q) || x.ToReview.Contains(q));
        ViewBag.History = await reviews.OrderByDescending(x => x.Day).Take(50).ToListAsync(ct);
        ViewBag.Query = q;
        return View("Index", input);
    }
}
