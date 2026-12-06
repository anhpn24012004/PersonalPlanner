using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Application.Services;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;
using PersonalPlanner.Web.ViewModels;

namespace PersonalPlanner.Web.Controllers;

public record AnalyticsPage(DateOnly From, DateOnly Through, IReadOnlyList<Metric> Metrics, object Chart, IReadOnlyList<string[]> Rows);

[Authorize, Route("analytics")]
public sealed class AnalyticsController(CurrentUser me, PlannerSchedules schedules, Productivity productivity,
    ReportFiles files, PlannerDb db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(DateOnly? from, DateOnly? through, string? period, CancellationToken ct) =>
        View(await Build(from, through, period, ct));

    [HttpGet("export")]
    public async Task<IActionResult> Export(DateOnly? from, DateOnly? through, string format, CancellationToken ct)
    {
        var result = await Build(from, through, null, ct);
        if (format == "json")
            return File(JsonSerializer.SerializeToUtf8Bytes(result, AiDocuments.Json), "application/json", "bao-cao.json");
        var mime = format switch
        {
            "xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            "csv" => "text/csv; charset=utf-8", "pdf" => "application/pdf", _ => ""
        };
        if (mime == "") return BadRequest();
        var path = Path.Combine(Path.GetTempPath(), $"planner-{Guid.NewGuid():N}.{format}");
        try
        {
            await files.SaveAsync(path, result.Rows);
            return File(await System.IO.File.ReadAllBytesAsync(path, ct), mime, $"bao-cao-{result.From:yyyyMMdd}.{format}");
        }
        finally { if (System.IO.File.Exists(path)) System.IO.File.Delete(path); }
    }

    private async Task<AnalyticsPage> Build(DateOnly? from, DateOnly? through, string? period, CancellationToken ct)
    {
        var zone = await me.ZoneAsync();
        var today = through ?? PlannerTime.Today(zone);
        var first = from ?? today.AddDays(-6);
        if (period is "day" or "week" or "month" or "year")
            first = period switch
            {
                "day" => today, "week" => today.AddDays(-6), "month" => new(today.Year, today.Month, 1), _ => new(today.Year, 1, 1)
            };
        if (today < first || today.DayNumber - first.DayNumber > 365 || first.Year < 2000 || today.Year > 2100)
            throw new PlannerException("Chọn khoảng báo cáo từ 1 đến 366 ngày.");
        var end = PlannerTime.Day(today, zone).End;
        var start = PlannerTime.Day(first, zone).Start;
        var items = await schedules.RangeAsync(me.Id, start, end, ct);
        var summary = Analytics.Summarize(items, start, end, DateTime.UtcNow);
        var sessionSeconds = await db.FocusSessions.Where(x => x.UserId == me.Id && x.EndedAt != null && x.StartedAt >= start && x.StartedAt < end)
            .SumAsync(x => (long)x.ActiveSeconds, ct);
        var goals = await productivity.Goals(me.Id).AsNoTracking().ToListAsync(ct);
        var startDate = first.ToDateTime(TimeOnly.MinValue);
        var endDate = today.ToDateTime(TimeOnly.MinValue);
        var reviews = await db.DailyReviews.Where(x => x.UserId == me.Id && x.Day >= startDate && x.Day <= endDate)
            .Select(x => x.Understanding).ToArrayAsync(ct);
        var study = items.Where(x => x.Category.Kind == CategoryKind.Study && x.StartsAt >= start && x.State != TaskState.Skipped).ToArray();
        var bySubject = study.GroupBy(x => x.Category.Name).Select(g => new { Name = g.Key,
            Color = g.First().Category.Color, Minutes = g.Sum(x => x.ActualMinutes) }).ToArray();
        var dates = study.Where(x => x.ActualMinutes > 0).Select(x => DateOnly.FromDateTime(PlannerTime.Local(x.StartsAt, zone))).ToHashSet();
        var streak = 0;
        var longest = 0;
        var buckets = new List<(string Label, int Planned, int Actual)>();
        var size = today.DayNumber - first.DayNumber < 15 ? 1 : 7;
        for (var day = first; day <= today; day = day.AddDays(1))
        {
            streak = dates.Contains(day) ? streak + 1 : 0;
            longest = Math.Max(streak, longest);
            if ((day.DayNumber - first.DayNumber) % size != 0) continue;
            var bucketEnd = day.AddDays(size - 1) > today ? today : day.AddDays(size - 1);
            var subtotal = Analytics.Summarize(items, PlannerTime.Day(day, zone).Start, PlannerTime.Day(bucketEnd, zone).End, DateTime.UtcNow);
            buckets.Add((day.ToString("dd/MM"), subtotal.Study, subtotal.Actual));
        }
        var complete = goals.Count(x => x.Progress == 100 && x.DueOn.Date >= startDate && x.DueOn.Date <= endDate);
        Metric[] metrics =
        [
            new("Học thực tế", DashboardController.Format(summary.Actual), "book", "violet", $"Dự kiến {DashboardController.Format(summary.Study)}"),
            new("Làm việc", DashboardController.Format(summary.Work), "briefcase", "blue", $"Nghỉ {DashboardController.Format(summary.Rest)}"),
            new("Hoàn thành", $"{summary.Completed}/{summary.Total}", "check2-circle", "green", $"{summary.Completion}% kế hoạch"),
            new("Tập trung", DashboardController.Format((int)(sessionSeconds / 60)), "stopwatch", "orange", $"{longest} ngày học liên tục dài nhất"),
            new("Hiểu bài", reviews.Length == 0 ? "—" : $"{reviews.Average():0.0}/10", "journal-bookmark", "blue", $"{reviews.Length} nhật ký"),
            new("Mục tiêu hoàn thành", $"{complete}", "bullseye", "violet", "Theo hạn trong kỳ")
        ];
        var rows = new List<string[]> { new[] { "Chỉ số", "Giá trị", "Chi tiết" }, new[] { "Khoảng ngày", $"{first:dd/MM/yyyy} – {today:dd/MM/yyyy}" } };
        rows.AddRange(metrics.Select(x => new[] { x.Label, x.Value, x.Note }));
        rows.Add(["Môn học", "Phút học thực tế"]);
        rows.AddRange(bySubject.Select(x => new[] { x.Name, x.Minutes.ToString() }));
        rows.Add(["Ngày bắt đầu kỳ", "Phút dự kiến", "Phút thực tế"]);
        rows.AddRange(buckets.Select(x => new[] { x.Label, x.Planned.ToString(), x.Actual.ToString() }));
        return new(first, today, metrics,
            new { Weekly = buckets.Select(x => new { x.Label, x.Planned, x.Actual }), Distribution = bySubject }, rows);
    }
}
