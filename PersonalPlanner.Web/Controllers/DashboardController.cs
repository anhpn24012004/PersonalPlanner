using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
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

[Authorize, Route("dashboard")]
public sealed class DashboardController(CurrentUser me, PlannerSchedules schedules, Productivity productivity,
    PlannerDb db, TimeBudgets budgets, Backlog backlog, PlanningContext planning) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(DateOnly? date, CancellationToken ct)
    {
        var zone = await me.ZoneAsync();
        var day = date ?? PlannerTime.Today(zone);
        var from = PlannerTime.Day(day.AddDays(-34), zone).Start;
        var today = PlannerTime.Day(day, zone);
        var all = await schedules.RangeAsync(me.Id, from, today.End, ct);
        var now = DateTime.UtcNow;
        var items = all.Where(x => x.EndsAt > today.Start).ToList();
        var itemIds = items.Select(x => x.Id).ToArray();
        var assignments = await db.ScheduleTasks.AsNoTracking().Where(x => x.UserId == me.Id && itemIds.Contains(x.ScheduleItemId))
            .Include(x => x.Task).ToListAsync(ct);
        var assignedByItem = assignments.ToLookup(x => x.ScheduleItemId);
        foreach (var item in items) item.Assignments = assignedByItem[item.Id].ToList();
        var summary = Analytics.Summarize(items, today.Start, today.End, now);
        var days = Enumerable.Range(-34, 35).Select(i =>
        {
            var d = day.AddDays(i);
            var range = PlannerTime.Day(d, zone);
            return new { Day = d, Summary = Analytics.Summarize(all, range.Start, range.End, now) };
        }).ToArray();
        var last = days[^1].Summary.Actual > 0 ? days.Length - 1 : days.Length - 2;
        var streak = days.Take(last + 1).Reverse().TakeWhile(x => x.Summary.Actual > 0).Count();
        Metric[] metrics =
        [
            new("Học dự kiến", Format(summary.Study), "book", "violet", "Các ca học đã lên lịch"),
            new("Học thực tế", Format(summary.Actual), "stopwatch", "blue", "Thời lượng đã ghi nhận"),
            new("Hoàn thành", $"{summary.Completed}/{summary.Total}", "check2-circle", "green", $"{summary.Completion}% kế hoạch"),
            new("Công việc quá hạn", $"{summary.Overdue}", "hourglass-split", "orange", $"{summary.Incomplete} chưa hoàn thành")
        ];
        var distribution = items.Where(x => x.State != TaskState.Skipped).GroupBy(x => x.CategoryId)
            .Select(g => new { Name = g.First().Category.Name, Color = g.First().Category.Color,
                Minutes = g.Sum(x => x.MinutesWithin(today.Start, today.End)) }).ToArray();
        var goals = await productivity.Goals(me.Id).AsNoTracking().ToListAsync(ct);
        var chart = new { distribution, weekly = days.TakeLast(7).Select(x => new
        {
            Label = x.Day.ToString("dd/MM"), Planned = x.Summary.Study, Actual = x.Summary.Actual
        }), heat = days.Select(x => new { Label = x.Day.ToString("dd/MM"), Minutes = x.Summary.Actual }),
            summary.Work, summary.Rest, summary.Sleep, Streak = streak };
        var current = items.FirstOrDefault(x => x.IsOpen && x.StartsAt <= now && x.EndsAt > now);
        var upcoming = items.FirstOrDefault(x => x.IsOpen && x.StartsAt > now);
        var selected = day.ToDateTime(TimeOnly.MinValue);
        var projectRows = await db.Projects.AsNoTracking().Where(x => x.UserId == me.Id && x.Status == ProjectStatus.Active)
            .OrderBy(x => x.Due).Take(12).Select(x => new DashboardProject(x.Id, x.Name, x.Due,
                x.Tasks.Count(t => t.Completed), x.Tasks.Count, x.Milestones.Count(m => m.Completed), x.Milestones.Count)).ToListAsync(ct);
        var budgetRows = await budgets.WeekAsync(me.Id, day, zone, ct);
        var pending = await backlog.ListAsync(me.Id, now, ct);
        var suggestions = (await planning.SuggestionsAsync(me.Id, day, zone, ct)).Where(x => x.Kind != "energy").Take(4).ToArray();
        var setup = await db.OnboardingStates.AsNoTracking().Where(x => x.UserId == me.Id)
            .Select(x => new { x.CompletedAt, x.Deferred, x.Step }).SingleOrDefaultAsync(ct);
        var overview = new DashboardPlanning(day, projectRows, budgetRows, pending.Take(5).ToArray(),
            suggestions, setup?.CompletedAt == null && setup?.Deferred != true, setup?.Step > 1,
            items.Where(x => x.CarryOverFromId != null && x.State != TaskState.Skipped).Sum(x => x.MinutesWithin(today.Start, today.End)));
        var insight = summary.Total switch
        {
            0 => "Chọn một ca học hoặc công việc cụ thể để bắt đầu lên lịch.",
            _ when summary.Overdue > 0 => $"Có {summary.Overdue} công việc quá hạn. Chọn việc ưu tiên để hoàn thành hoặc dời ngày.",
            _ when summary.Completed == summary.Total => "Bạn đã hoàn thành lịch ngày này. Ghi lại nội dung cần ôn trong nhật ký.",
            _ when summary.Study > summary.Actual => "Dùng Focus Timer hoặc ghi thời lượng thực tế sau mỗi ca học để theo dõi tiến độ.",
            _ => "Cập nhật trạng thái công việc để tổng quan phản ánh tiến độ trong ngày."
        };
        return View(new DashboardPage(day, zone, items, metrics,
            goals.Where(x => x.StartsOn <= selected && x.DueOn >= selected).OrderBy(x => x.DueOn).Take(5).ToArray(), chart, current, upcoming, insight, overview));
    }

    internal static string Format(int minutes) => minutes < 60 ? $"{minutes} phút" : $"{minutes / 60} giờ {minutes % 60:00}";
}

[AllowAnonymous]
public sealed class ErrorsController(ILogger<ErrorsController> log) : Controller
{
    [Route("/error"), IgnoreAntiforgeryToken]
    public IActionResult Error()
    {
        var error = HttpContext.Features.Get<IExceptionHandlerPathFeature>();
        if (error is not null) log.LogError("Unhandled application error {Type} ({Trace})", error.Error.GetType().Name, HttpContext.TraceIdentifier);
        if (error?.Path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) == true)
            return Problem(title: "Không thể hoàn tất thao tác.", statusCode: 500);
        Response.StatusCode = 500;
        return View("~/Views/Shared/Error.cshtml");
    }
}
