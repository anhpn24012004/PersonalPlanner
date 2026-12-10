using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Services;

public sealed record BacklogItem(int Id, string Title, int MissingMinutes, int Unchecked, bool CarryOver);
public sealed record CarrySlot(DateTime Start, DateTime End);
public sealed record CarryPlan(int Item, string Title, string Mode, DateOnly Day, IReadOnlyList<CarrySlot> Slots, int MissingMinutes)
{
    public int Planned => Slots.Sum(s => (int)(s.End - s.Start).TotalMinutes);
    public string Signature => string.Join(",", Slots.Select(x => $"{x.Start.Ticks}-{x.End.Ticks}"));
}

public sealed class Backlog(PlannerDb db, PlannerSchedules schedules, WeeklyRoutines routines, TimeBudgets budgets)
{
    public async Task<IReadOnlyList<BacklogItem>> ListAsync(string owner, DateTime now, CancellationToken ct)
    {
        var rows = await schedules.Query(owner).AsNoTracking().Where(x => x.EndsAt <= now &&
            x.State != TaskState.Completed && x.State != TaskState.Skipped && x.State != TaskState.Deferred).Include(x => x.Checklist)
            .Include(x => x.Assignments).ThenInclude(x => x.Task).ThenInclude(x => x.Checklist)
            .OrderByDescending(x => x.Priority).ThenByDescending(x => x.EndsAt).Take(60).AsSplitQuery().ToListAsync(ct);
        var disabled = await db.Projects.AsNoTracking().Where(x => x.UserId == owner && x.Budget != null && !x.Budget.CarryOver)
            .Select(x => x.Id).ToArrayAsync(ct);
        return rows.Select(row => new BacklogItem(row.Id, row.Title, MissingMinutes(row),
            row.Checklist.Count(x => !x.IsDone) + row.Assignments.Sum(x => x.Task.Checklist.Count(c => !c.Done)),
            !row.ProjectId.HasValue || !disabled.Contains(row.ProjectId.Value))).ToArray();
    }

    public Task<CarryPlan> PreviewAsync(string owner, string zone, int item, DateOnly day, string mode, CancellationToken ct) =>
        PlanAsync(owner, zone, item, day, mode, ct);

    public async Task ApplyAsync(string owner, string zone, int item, DateOnly day, string mode, CancellationToken ct,
        string? expected = null)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var plan = await PlanAsync(owner, zone, item, day, mode, ct);
        if (plan.Planned != plan.MissingMinutes || plan.Slots.Count == 0 || (expected != null && plan.Signature != expected))
            throw new PlannerException("Quỹ thời gian đã thay đổi hoặc không đủ. Hãy xem lại kế hoạch.", 409);
        var row = await LoadAsync(owner, item, ct);
        await PlannerNotices.ClearScheduleRemindersAsync(db, owner, row.Id, ct);
        if (row.ActualMinutes == 0 && plan.Slots is [var slot] && plan.Planned == row.PlannedMinutes)
        {
            var lead = row.ReminderAt.HasValue ? row.StartsAt - row.ReminderAt.Value : (TimeSpan?)null;
            row.StartsAt = slot.Start;
            row.EndsAt = slot.End;
            row.ReminderAt = lead.HasValue ? slot.Start - lead.Value : null;
            row.ReminderShownAt = null;
            row.State = TaskState.Pending;
        }
        else
        {
            row.State = TaskState.Deferred;
            var remaining = Pending(row).ToArray();
            foreach (var slotPart in plan.Slots)
            {
                var copy = new ScheduleItem { UserId = owner, CategoryId = row.CategoryId, ProjectId = row.ProjectId,
                    CarryOverFromId = row.CarryOverFromId ?? row.Id, Title = row.Title,
                    Description = row.Description, StartsAt = slotPart.Start, EndsAt = slotPart.End, Priority = row.Priority };
                var capacity = copy.PlannedMinutes;
                for (var index = 0; index < remaining.Length && capacity > 0; index++)
                {
                    var (link, needed) = remaining[index];
                    var minutes = Math.Min(capacity, needed);
                    if (minutes == 0) continue;
                    copy.Allocate(link.ProjectId, link.ProjectTaskId, minutes);
                    capacity -= minutes;
                    remaining[index].Minutes -= minutes;
                }
                db.ScheduleItems.Add(copy);
            }
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task UpdateAsync(string owner, int item, Priority priority, bool skip, CancellationToken ct)
    {
        if (!Enum.IsDefined(priority)) throw new PlannerException("Mức ưu tiên không hợp lệ.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var row = await LoadAsync(owner, item, ct);
        row.Priority = priority;
        if (skip)
        {
            row.State = TaskState.Skipped;
            await PlannerNotices.ClearScheduleRemindersAsync(db, owner, row.Id, ct);
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private async Task<CarryPlan> PlanAsync(string owner, string zone, int item, DateOnly date, string mode, CancellationToken ct)
    {
        var today = PlannerTime.Today(zone);
        if (mode is not ("today" or "split" or "next") || date < today || date > today.AddDays(90))
            throw new PlannerException("Chọn ngày lập lịch từ hôm nay trong vòng 90 ngày.");
        var row = await LoadAsync(owner, item, ct);
        if (row.ProjectId is int projectId && await db.Projects.AnyAsync(x => x.Id == projectId && x.UserId == owner &&
            x.Budget != null && !x.Budget.CarryOver, ct)) throw new PlannerException("Dự án này đang tắt học bù.");
        var first = mode == "next" ? PlanningWeek.Monday(date).AddDays(7) : date;
        var last = mode == "today" ? first : PlanningWeek.Monday(first).AddDays(6);
        var prefs = await db.PersonalPreferences.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == owner, ct);
        var request = MissingMinutes(row);
        var remaining = request;
        var slots = new List<CarrySlot>();
        var range = (PlannerTime.Day(first, zone).Start, PlannerTime.Day(last.AddDays(1), zone).Start);
        var events = await schedules.RangeAsync(owner, range.Item1, range.Item2, ct);
        var fixedTimes = await routines.RangeAsync(owner, zone, range.Item1, range.Item2, ct);
        var occupied = events.Where(x => x.State is not (TaskState.Skipped or TaskState.Deferred)).Select(x => (x.StartsAt, x.EndsAt))
            .Concat(fixedTimes.Select(x => (x.Start, x.End))).OrderBy(x => x.Item1).ToArray();
        var projectBudget = row.ProjectId is int related
            ? (await budgets.WeekAsync(owner, first, zone, ct)).SingleOrDefault(x => x.Project.Id == related)
            : null;
        var todayUtc = DateTime.UtcNow;
        todayUtc = todayUtc.AddTicks(TimeSpan.TicksPerMinute - todayUtc.Ticks % TimeSpan.TicksPerMinute);
        for (var day = first; day <= last && remaining > 0; day = day.AddDays(1))
        {
            var limit = projectBudget?.Days.Single(x => x.Day == day);
            var allowance = limit is null ? remaining : Math.Max(0, limit.Maximum - limit.Planned);
            var cursor = PlannerTime.ToUtc(day.ToDateTime(prefs?.Wake ?? new TimeOnly(8, 0)), zone);
            cursor = cursor < todayUtc ? todayUtc : cursor;
            var stop = PlannerTime.ToUtc(day.ToDateTime(prefs?.Sleep ?? new TimeOnly(22, 0)), zone);
            foreach (var (start, end) in occupied.Append((stop, stop)))
            {
                if (end < cursor || cursor >= stop || remaining == 0 || allowance == 0) continue;
                var available = Math.Min(allowance, (int)((start < stop ? start : stop) - cursor).TotalMinutes);
                if (available >= remaining || mode == "split" && available >= 15)
                {
                    var used = Math.Min(remaining, available);
                    slots.Add(new(cursor, cursor.AddMinutes(used)));
                    remaining -= used;
                    allowance -= used;
                }
                if (end > cursor) cursor = end;
            }
        }
        return new(item, row.Title, mode, date, slots, request);
    }

    private async Task<ScheduleItem> LoadAsync(string owner, int item, CancellationToken ct) =>
        await schedules.Query(owner).Include(x => x.Assignments).ThenInclude(x => x.Task)
            .SingleOrDefaultAsync(x => x.Id == item && x.EndsAt <= DateTime.UtcNow &&
            x.State != TaskState.Completed && x.State != TaskState.Skipped && x.State != TaskState.Deferred, ct)
        ?? throw PlannerSchedules.Missing();

    private static int MissingMinutes(ScheduleItem row) => row.Assignments.Count == 0
        ? Math.Max(0, row.PlannedMinutes - row.ActualMinutes)
        : Pending(row).Sum(x => x.Minutes);

    private static IEnumerable<(ScheduleTask Link, int Minutes)> Pending(ScheduleItem row) =>
        row.Assignments.Where(x => !x.Task.Completed).OrderBy(x => x.SortOrder)
            .Select(x => (x, Math.Max(0, x.PlannedMinutes - ProgressRules.CreditedMinutes(row, x.ProjectTaskId))));
}
