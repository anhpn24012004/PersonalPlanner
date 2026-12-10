using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Services;

public sealed class PlannerNotices(PlannerDb db, WeeklyRoutines routines, TimeBudgets budgets)
{
    public IQueryable<PlannerNotification> Feed(string owner) => db.Notifications.Where(x => x.UserId == owner && x.DeletedAt == null);

    internal static Task<int> ClearScheduleRemindersAsync(PlannerDb db, string owner, int schedule, CancellationToken ct)
    {
        var prefix = $"item:{schedule}:";
        var now = DateTime.UtcNow;
        return db.Notifications.Where(x => x.UserId == owner && x.ReadAt == null && x.DeletedAt == null && x.EventKey.StartsWith(prefix))
            .ExecuteUpdateAsync(x => x.SetProperty(n => n.DeletedAt, now).SetProperty(n => n.NextPushAt, (DateTime?)null), ct);
    }

    public async Task<bool> CollectAsync(string owner, string zone, DateTime now, CancellationToken ct)
    {
        var local = PlannerTime.Local(now, zone);
        var day = DateOnly.FromDateTime(local);
        var recent = now.AddHours(-24);
        var preference = await db.NotificationPreferences.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == owner, ct)
            ?? new NotificationPreference();
        var pending = new List<PlannerNotification>();

        void Add(string key, string kind, string title, string link, DateTime due)
        {
            if (due > now || due < recent) return;
            pending.Add(new() { UserId = owner, EventKey = key, Kind = kind, Title = title, Link = link,
                CreatedAt = due, NextPushAt = now });
        }

        var schedules = await db.ScheduleItems.AsNoTracking().Where(x => x.UserId == owner && !x.IsDeleted
            && x.EndsAt >= recent && x.StartsAt <= now.AddDays(1) && x.State != TaskState.Skipped && x.State != TaskState.Deferred)
            .Select(x => new { x.Id, x.Title, x.State, x.StartsAt, x.EndsAt, x.UpdatedAt, x.ReminderAt, x.ReminderShownAt })
            .ToListAsync(ct);
        foreach (var task in schedules)
        {
            var key = $"item:{task.Id}:{task.StartsAt.Ticks}:{task.EndsAt.Ticks}";
            var link = $"/schedule/details/{task.Id}";
            if (task.State == TaskState.Completed)
            {
                Add($"done:{task.Id}:{task.UpdatedAt.Ticks}", "Progress", $"Đã hoàn thành: {task.Title}", link, task.UpdatedAt);
                continue;
            }
            if (now < task.StartsAt && task.ReminderShownAt == null)
            {
                var reminder = task.ReminderAt ?? task.StartsAt.AddMinutes(-preference.LeadMinutes);
                Add($"{key}:remind:{reminder.Ticks}", "Schedule", $"Sắp bắt đầu: {task.Title}", link, reminder);
            }
            if (now < task.EndsAt)
            {
                Add($"{key}:start", "Schedule", $"Đến giờ bắt đầu: {task.Title}", link, task.StartsAt);
                if (task.State is TaskState.Pending or TaskState.Overdue)
                    Add($"{key}:late", "Schedule", $"Chưa bắt đầu: {task.Title}", link, task.StartsAt.AddMinutes(10));
            }
            Add($"{key}:end", "Schedule", $"Đã đến giờ kết thúc: {task.Title}", link, task.EndsAt);
            Add($"{key}:overdue", "Deadline", $"Công việc quá hạn: {task.Title}", link, task.EndsAt.AddMinutes(10));
        }

        foreach (var routine in await routines.RangeAsync(owner, zone, recent, now.AddDays(1), ct))
        {
            var key = $"routine:{routine.Id}:{routine.Day:yyyyMMdd}:{routine.Start.Ticks}";
            if (now < routine.Start)
            {
                var reminder = routine.Start.AddMinutes(-(routine.ReminderMinutes ?? preference.LeadMinutes));
                Add($"{key}:remind:{reminder.Ticks}", "Routine", $"Sắp đến lịch cố định: {routine.Title}", "/routines", reminder);
            }
            if (now < routine.End) Add($"{key}:start", "Routine", $"Đến giờ: {routine.Title}", "/routines", routine.Start);
        }

        var projects = await db.Projects.AsNoTracking().Where(x => x.UserId == owner && x.Status == ProjectStatus.Active)
            .Select(x => new { x.Id, x.Name, x.Due, Milestones = x.Milestones.Select(m => new { m.Id, m.Title, m.Completed, m.Due }),
                Tasks = x.Tasks.Select(t => new { t.Id, t.Title, t.Completed, t.Due }) }).ToListAsync(ct);
        var morning = ToUtc(day, preference.Morning, zone);
        var evening = ToUtc(day, preference.Evening, zone);
        void Deadline(string key, string title, string link, DateOnly due)
        {
            if (due < day || due > day.AddDays(2)) return;
            Add($"deadline:{key}:{due:yyyyMMdd}", "Deadline", $"Sắp đến hạn {due:dd/MM}: {title}", link, morning);
        }
        foreach (var project in projects)
        {
            var link = $"/projects/{project.Id}";
            Deadline($"project:{project.Id}", project.Name, link, project.Due);
            foreach (var m in project.Milestones)
                if (m.Completed) Add($"milestone:{m.Id}", "Progress", $"Đã hoàn thành cột mốc: {m.Title}", link, now);
                else Deadline($"milestone:{m.Id}", m.Title, link, m.Due);
            foreach (var t in project.Tasks)
                if (t.Completed) Add($"project-task:{t.Id}", "Progress", $"Đã hoàn thành nhiệm vụ: {t.Title}", $"{link}?task={t.Id}#project-tasks", now);
                else Deadline($"project-task:{t.Id}", t.Title, $"{link}?task={t.Id}#project-tasks", t.Due);
        }

        if (now >= evening)
        {
            foreach (var budget in await budgets.WeekAsync(owner, day, zone, ct))
            {
                var today = budget.Days.Single(x => x.Day == day);
                if (today.Actual < today.Minimum)
                    Add($"budget-day:{budget.Project.Id}:{day:yyyyMMdd}", "Budget",
                        $"Còn thiếu {today.Minimum - today.Actual} phút hôm nay: {budget.Project.Name}", "/projects/budgets", evening);
                if (day.DayOfWeek == DayOfWeek.Sunday && budget.Remaining > 0)
                    Add($"budget-week:{budget.Project.Id}:{day:yyyyMMdd}", "Budget",
                        $"Còn thiếu {budget.Remaining} phút tuần này: {budget.Project.Name}", "/projects/budgets", evening);
            }
        }
        if (preference.Digest)
        {
            Add($"morning:{day:yyyyMMdd}", "Digest", "Xem kế hoạch hôm nay", "/dashboard", morning);
            Add($"evening:{day:yyyyMMdd}", "Digest", "Đến giờ đánh giá cuối ngày", "/journal", evening);
            if (day.DayOfWeek == DayOfWeek.Sunday)
                Add($"weekly:{day:yyyyMMdd}", "Digest", "Xem tiến độ tuần này", "/dashboard", evening);
        }
        if (pending.Count == 0) return false;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("notify:" + owner, ct);
        var keys = pending.Select(x => x.EventKey).Distinct().ToArray();
        var existing = (await db.Notifications.Where(x => x.UserId == owner && keys.Contains(x.EventKey))
            .Select(x => x.EventKey).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        var added = false;
        foreach (var notice in pending)
        {
            if (!existing.Add(notice.EventKey)) continue;
            if (notice.Title.Length > 260) notice.Title = notice.Title[..260];
            db.Notifications.Add(notice);
            added = true;
        }
        if (added) await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return added;
    }

    public static DateTime? QuietEnd(DateTime utc, NotificationPreference? preference, string zone)
    {
        if (preference?.QuietFrom is not TimeOnly from || preference.QuietUntil is not TimeOnly until || from == until)
            return null;
        var wall = PlannerTime.Local(utc, zone);
        var time = TimeOnly.FromDateTime(wall);
        var quiet = from < until ? time >= from && time < until : time >= from || time < until;
        if (!quiet) return null;
        var day = DateOnly.FromDateTime(wall);
        return ToUtc(from > until && time >= from ? day.AddDays(1) : day, until, zone);
    }

    private static DateTime ToUtc(DateOnly day, TimeOnly time, string zone)
    {
        var wall = day.ToDateTime(time);
        var tz = PlannerTime.Zone(zone);
        while (tz.IsInvalidTime(wall)) wall = wall.AddMinutes(1);
        return TimeZoneInfo.ConvertTimeToUtc(wall, tz);
    }
}
