
using System.Globalization;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;
using PersonalPlanner.Infrastructure.AIProviders;

namespace PersonalPlanner.Infrastructure.Services;

public sealed record ReservedScheduleTime(DateTime Start, DateTime End);
public sealed record LocalScheduleLinks(int[] TaskIds, DateTime Start, DateTime End, ReservedScheduleTime[] Reserved);
public sealed record DailySchedulePlan(AiDocument Document, LocalScheduleLinks Links);

public sealed class DailyScheduling(PlannerDb db, WeeklyRoutines routines, TimeBudgets budgets, TimeProvider clock,
    AiTaskPriorities priorities, ILogger<DailyScheduling> log)
{
    public async Task<DailySchedulePlan> PlanAsync(string owner, string zone, DateOnly day, TimeOnly? wake, TimeOnly? sleep,
        int? breakMinutes, CancellationToken ct, IReadOnlyList<(DateTime Start, DateTime End)>? reserved = null,
        int? task = null, CategoryKind[]? kinds = null, bool rankWithAi = false, int? projectForDay = null)
    {
        var started = Stopwatch.GetTimestamp();
        if (!PlanningWeek.ValidDate(day)) throw new PlannerException("Chọn ngày lập lịch hợp lệ.", field: "date");
        var prefs = await db.PersonalPreferences.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == owner, ct);
        var begin = PlannerTime.ToUtc(day.ToDateTime(wake ?? prefs?.Wake ?? new TimeOnly(8, 0)), zone);
        var stop = PlannerTime.ToUtc(day.ToDateTime(sleep ?? prefs?.Sleep ?? new TimeOnly(22, 0)), zone);
        var now = clock.GetUtcNow().UtcDateTime;
        var roundedNow = now.AddTicks((TimeSpan.TicksPerMinute - now.Ticks % TimeSpan.TicksPerMinute) % TimeSpan.TicksPerMinute);
        var cursor = begin > roundedNow ? begin : roundedNow;
        if (cursor >= stop) throw new PlannerException("Khung thời gian của ngày này đã hết hoặc không hợp lệ.", field: "date");
        var busy = await db.ScheduleItems.AsNoTracking().Where(x => x.UserId == owner && !x.IsDeleted &&
            x.StartsAt < stop && x.EndsAt > cursor && x.State != TaskState.Skipped && x.State != TaskState.Deferred)
            .Select(x => new { x.StartsAt, x.EndsAt }).ToListAsync(ct);
        var fixedTimes = await routines.RangeAsync(owner, zone, cursor, stop, ct);
        var occupied = busy.Select(x => (Start: x.StartsAt, End: x.EndsAt)).Concat(fixedTimes.Select(x => (x.Start, x.End)))
            .Concat(reserved ?? []).OrderBy(x => x.Start).Append((Start: stop, End: stop)).ToArray();

        var candidates = await db.Projects.AsNoTracking().Where(x => x.UserId == owner &&
                x.Status == ProjectStatus.Active && x.Start <= day &&
                (projectForDay == null || x.Id == projectForDay && x.Due >= day))
            .Where(p => kinds == null || kinds.Contains(p.Category.Kind))
            .SelectMany(p => p.Tasks.Where(t => (task == null || t.Id == task) &&
                (projectForDay == null || t.Due == day) && !t.Completed && (t.PrerequisiteId == null ||
                p.Tasks.Any(prerequisite => prerequisite.Id == t.PrerequisiteId && prerequisite.Completed))),
                (p, t) => new { p.Id, p.Due, p.Category.Name, p.Category.Kind, ProjectPriority = p.Priority,
                    Budgeted = p.Budget != null, CarryOver = p.Budget != null && p.Budget.CarryOver,
                    HasGoal = p.Goals.Any(), Task = t })
            .OrderBy(x => x.Task.Due).ThenByDescending(x => x.Task.Priority).ThenBy(x => x.Task.Id).Take(400).ToListAsync(ct);
        if (candidates.Count == 0) throw new PlannerException("Không có nhiệm vụ dự án đủ điều kiện để xếp lịch.", 422);
        var ids = candidates.Select(x => x.Task.Id).ToArray();
        var relevant = await db.ScheduleItems.AsNoTracking().Where(x => x.UserId == owner && !x.IsDeleted &&
                x.Assignments.Any(a => ids.Contains(a.ProjectTaskId)))
            .Include(x => x.Assignments).ToListAsync(ct);
        var history = relevant.SelectMany(x => x.Assignments.Select(a => (Item: x, Link: a))).ToLookup(x => x.Link.ProjectTaskId);
        var allowance = (await budgets.WeekAsync(owner, day, zone, ct)).ToDictionary(x => x.Project.Id);
        var jobs = candidates.Select(x => new Job(x.Id, x.Task, x.Name, x.Kind, x.ProjectPriority, x.HasGoal,
            Math.Max(0, x.Task.Minutes - history[x.Task.Id].Sum(a =>
                Uncovered(a.Item, a.Link.ProjectTaskId, a.Link.PlannedMinutes, now))),
            history[x.Task.Id].Any(a => a.Item.EndsAt <= now && a.Item.State is not (TaskState.Completed or TaskState.Skipped)),
            x.Budgeted, x.CarryOver, x.Due)).Where(x => x.Left > 0).ToArray();
        var allocated = new Dictionary<int, int>();
        var items = new List<(AiItem Item, int TaskId)>();
        var databaseMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        var rankingStarted = Stopwatch.GetTimestamp();
        var order = rankWithAi
            ? await priorities.RankAsync(owner, day, zone, jobs.Take(25).Select(x => new AiPriorityCandidate(
                x.Task.Id, x.Task.Title, x.Task.Due, x.Left, x.HasGoal)).ToArray(), ct)
            : [];
        var rankingMs = Stopwatch.GetElapsedTime(rankingStarted).TotalMilliseconds;
        var ranking = order.Select((id, index) => (id, index)).ToDictionary(x => x.id, x => x.index);
        var scheduling = Stopwatch.GetTimestamp();
        foreach (var slot in occupied)
        {
            while (items.Count < 60 && cursor < stop && cursor < slot.Start)
            {
                var free = (int)((slot.Start < stop ? slot.Start : stop) - cursor).TotalMinutes;
                var job = jobs.Where(x => x.Left > 0 && Capacity(x) > 0)
                    .OrderByDescending(x => Minimum(x)).ThenBy(x => x.Task.Due)
                    .ThenByDescending(x => x.Backlog).ThenByDescending(x => x.Task.Priority)
                    .ThenByDescending(x => x.HasGoal).ThenByDescending(x => x.ProjectPriority)
                    .ThenByDescending(x => Desired(x)).ThenBy(x => ranking.GetValueOrDefault(x.Task.Id, int.MaxValue))
                    .ThenBy(x => x.Task.Id).FirstOrDefault();
                if (free < 5 || job is null) break;
                var minutes = Math.Min(Math.Min(free, Math.Min(60, Capacity(job))), job.Left);
                var end = cursor.AddMinutes(minutes);
                items.Add((new AiItem(job.Task.Title, job.Category, job.Kind.ToString(), Format(cursor), Format(end), minutes,
                    job.Task.Priority switch { Priority.Normal => "Medium", Priority.Critical => "Urgent", _ => job.Task.Priority.ToString() },
                    job.Task.Outcome, [], [], [], [], ""), job.Task.Id));
                job.Left -= minutes;
                allocated[job.Project] = Used(job) + minutes;
                cursor = end.AddMinutes(Math.Clamp(breakMinutes ?? 5, 0, 120));
            }
            if (slot.End > cursor) cursor = slot.End;
        }
        if (items.Count == 0) throw new PlannerException("Không đủ khung trống hoặc quỹ thời gian để xếp nhiệm vụ.", 422);
        var warnings = jobs.Where(x => x.Left > 0).Take(25)
            .Select(x => $"«{x.Task.Title}» còn {x.Left} phút chưa xếp. Có thể chọn thêm ngày hoặc điều chỉnh quỹ thời gian.").ToList();
        if (rankWithAi && order.Length == 0) warnings.Insert(0, "Đã dùng thứ tự ưu tiên của dự án.");
        var timeline = items.Select(x => x.Item).ToArray();
        var doc = new AiDocument("1.0", day, zone, $"Kế hoạch ngày {day:dd/MM/yyyy}",
            $"{timeline.Length} ca dự án · {timeline.Sum(x => x.DurationMinutes)} phút.", warnings.ToArray(), timeline);
        var validation = Stopwatch.GetTimestamp();
        AiDocuments.Validate(doc);
        log.LogInformation("Project scheduling for {Items} slots: queries {QueryMs:F0} ms, ranking {AiMs:F0} ms, scheduling {SchedulingMs:F0} ms, validation {ValidationMs:F0} ms",
            timeline.Length, databaseMs, rankingMs, Stopwatch.GetElapsedTime(scheduling, validation).TotalMilliseconds,
            Stopwatch.GetElapsedTime(validation).TotalMilliseconds);
        return new(doc, new(items.Select(x => x.TaskId).ToArray(), begin, stop,
            (reserved ?? []).Select(x => new ReservedScheduleTime(x.Start, x.End)).ToArray()));

        string Format(DateTime utc) => TimeZoneInfo.ConvertTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)),
            PlannerTime.Zone(zone)).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        int Used(Job job) => allocated.GetValueOrDefault(job.Project);
        BudgetDay? Limits(Job job) => allowance.GetValueOrDefault(job.Project)?.Days.Single(x => x.Day == day);
        int Minimum(Job job)
        {
            var limit = Limits(job);
            return Math.Max(0, (limit?.Minimum ?? 0) - Math.Max(limit?.Planned ?? 0, limit?.Actual ?? 0) - Used(job));
        }
        int Desired(Job job)
        {
            var limit = Limits(job);
            var week = allowance.GetValueOrDefault(job.Project);
            return Math.Max((limit?.Desired ?? 0) - Math.Max(limit?.Planned ?? 0, limit?.Actual ?? 0),
                (week?.WeeklyTarget ?? 0) - Math.Max(week?.Planned ?? 0, week?.Actual ?? 0)) - Used(job);
        }
        int Capacity(Job job)
        {
            var limit = Limits(job);
            if (job.Due < day) return job.Budgeted && !job.CarryOver ? 0 : Math.Max(0, 60 - Used(job));
            if (limit is null) return job.Budgeted ? 0 : Math.Max(0, 120 - Used(job));
            return Math.Max(0, limit.Maximum - Math.Max(limit.Planned, limit.Actual) - Used(job));
        }
    }

    internal static int Uncovered(ScheduleItem row, int taskId, int planned, DateTime now)
    {
        var actual = ProgressRules.CreditedMinutes(row, taskId);
        return row.EndsAt > now && row.State is not (TaskState.Completed or TaskState.Skipped or TaskState.Deferred)
            ? Math.Max(actual, planned)
            : actual;
    }

    private sealed record Job(int Project, ProjectTask Task, string Category, CategoryKind Kind, Priority ProjectPriority,
        bool HasGoal, int Remaining, bool Backlog, bool Budgeted, bool CarryOver, DateOnly Due)
    {
        public int Left { get; set; } = Remaining;
    }
}
