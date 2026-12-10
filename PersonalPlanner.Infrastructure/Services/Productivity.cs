using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Services;

public sealed record FocusSnapshot(int Id, string Mode, int? ScheduleItemId, string StartedAt, string? ResumedAt,
    int ActiveSeconds, int TargetSeconds, int BreakSeconds, string? EndedAt, string ServerNow, string? ScheduleEndsAt = null,
    string? ScheduleTitle = null);
public sealed record FocusOption(int Id, string Title, string EndsAt);
public sealed record FocusOptions(string ServerNow, IReadOnlyList<FocusOption> Items);
public sealed record FocusTaskHistory(IReadOnlyList<FocusSnapshot> Sessions, long TotalSeconds);

public sealed class Productivity(PlannerDb db, TimeProvider clock)
{
    public IQueryable<Goal> Goals(string owner) => db.Goals.Where(x => x.UserId == owner)
        .Include(x => x.Milestones).Include(x => x.Category).Include(x => x.Links).ThenInclude(x => x.Item)
        .Include(x => x.ProjectLinks).ThenInclude(x => x.Project).ThenInclude(x => x.Milestones)
        .Include(x => x.ProjectLinks).ThenInclude(x => x.Project).ThenInclude(x => x.Tasks)
        .Include(x => x.ProjectLinks).ThenInclude(x => x.Project).ThenInclude(x => x.ScheduledItems.Where(s => !s.IsDeleted)).ThenInclude(x => x.Assignments)
        .Include(x => x.Links).ThenInclude(x => x.Item).ThenInclude(x => x!.Assignments).ThenInclude(x => x.Task)
        .AsSplitQuery();

    public async Task<int> SaveGoalAsync(string owner, int id, GoalInput input, CancellationToken ct)
    {
        if (input.Start is not DateOnly start || input.Due is not DateOnly due || due < start ||
            due.DayNumber - start.DayNumber > 3660 || input.Title.Trim().Length == 0 || input.LinkedItems.Count > 100)
            throw new PlannerException("Tên, khoảng thời gian hoặc liên kết mục tiêu không hợp lệ.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        if (input.CategoryId.HasValue && !await db.Categories.AnyAsync(x => x.UserId == owner && x.Id == input.CategoryId, ct))
            throw new PlannerException("Danh mục không hợp lệ.", field: "CategoryId");
        var itemIds = input.LinkedItems.Distinct().ToArray();
        if (await db.ScheduleItems.CountAsync(x => x.UserId == owner && !x.IsDeleted && itemIds.Contains(x.Id), ct) != itemIds.Length)
            throw new PlannerException("Công việc liên kết không hợp lệ.", field: "LinkedItems");
        var row = id == 0 ? new Goal { UserId = owner } :
            await Goals(owner).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw PlannerSchedules.Missing();
        row.Title = input.Title.Trim();
        row.Description = input.Description ?? "";
        row.CategoryId = input.CategoryId;
        row.StartsOn = start.ToDateTime(TimeOnly.MinValue);
        row.DueOn = due.ToDateTime(TimeOnly.MinValue);
        row.Target = input.Target;
        row.Metric = input.Metric;
        row.Period = input.Period;
        var milestones = PlannerSchedules.Split(input.Milestones, 200);
        var removed = row.Milestones.Where(x => !milestones.Contains(x.Title)).ToList();
        db.RemoveRange(removed);
        row.Milestones.RemoveAll(removed.Contains);
        row.Milestones.AddRange(milestones.Where(x => row.Milestones.All(m => m.Title != x)).Select(x => new GoalMilestone { Title = x }));
        var deletedLinks = row.Links.Where(x => !itemIds.Contains(x.ScheduleItemId)).ToList();
        db.RemoveRange(deletedLinks);
        row.Links.RemoveAll(deletedLinks.Contains);
        row.Links.AddRange(itemIds.Where(id => row.Links.All(x => x.ScheduleItemId != id)).Select(id => new GoalScheduleItem { ScheduleItemId = id }));
        if (row.Id == 0) db.Goals.Add(row);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return row.Id;
    }

    public async Task ToggleMilestoneAsync(string owner, int id, CancellationToken ct)
    {
        var row = await (from milestone in db.GoalMilestones join goal in db.Goals on milestone.GoalId equals goal.Id
            where goal.UserId == owner && milestone.Id == id select milestone).SingleOrDefaultAsync(ct) ?? throw PlannerSchedules.Missing();
        row.IsDone = !row.IsDone;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteGoalAsync(string owner, int id, CancellationToken ct)
    {
        if (await db.Goals.Where(x => x.UserId == owner && x.Id == id).ExecuteDeleteAsync(ct) == 0)
            throw PlannerSchedules.Missing();
    }

    public Task<DailyReview?> ReviewAsync(string owner, DateOnly date, CancellationToken ct)
    {
        var day = date.ToDateTime(TimeOnly.MinValue);
        return db.DailyReviews.AsNoTracking().Include(x => x.Scores.Where(s => s.Category.UserId == owner)).ThenInclude(x => x.Category)
            .SingleOrDefaultAsync(x => x.UserId == owner && x.Day == day, ct);
    }

    public IQueryable<Category> JournalCategories(string owner) => db.Categories.Where(x => x.UserId == owner &&
        (x.Kind == CategoryKind.Study || x.Kind == CategoryKind.Work || x.Kind == CategoryKind.Personal));

    public async Task SaveReviewAsync(string owner, ReviewInput input, CancellationToken ct)
    {
        if (input.Day is not DateOnly date || date.Year is < 2000 or > 2100)
            throw new PlannerException("Ngày nhật ký không hợp lệ.");
        var day = date.ToDateTime(TimeOnly.MinValue);
        if (input.Scores.Values.Any(x => x is < 0 or > 10)) throw new PlannerException("Điểm cần từ 0 đến 10.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var entry = await db.DailyReviews.Include(x => x.Scores).SingleOrDefaultAsync(x => x.UserId == owner && x.Day == day, ct)
            ?? new DailyReview { UserId = owner, Day = day };
        var saved = entry.Scores.Select(x => x.CategoryId).ToArray();
        var submitted = input.Scores.Keys.ToArray();
        var allowed = await db.Categories.CountAsync(x => x.UserId == owner && submitted.Contains(x.Id) &&
            (x.Kind == CategoryKind.Study || x.Kind == CategoryKind.Work || x.Kind == CategoryKind.Personal || saved.Contains(x.Id)), ct);
        if (allowed != submitted.Length) throw new PlannerException("Mục đánh giá không hợp lệ.");
        entry.Focus = input.Focus;
        entry.Energy = input.Energy;
        entry.Understanding = input.Understanding;
        entry.Satisfaction = input.Satisfaction;
        entry.Learned = input.Learned ?? "";
        entry.Unclear = input.Unclear ?? "";
        entry.Mistakes = input.Mistakes ?? "";
        entry.Vocabulary = input.Vocabulary ?? "";
        entry.Distractions = input.Distractions ?? "";
        entry.Improvements = input.Improvements ?? "";
        entry.ToReview = input.ToReview ?? "";
        foreach (var (category, score) in input.Scores)
        {
            var row = entry.Scores.FirstOrDefault(x => x.CategoryId == category);
            if (row is null) entry.Scores.Add(new SubjectReview { CategoryId = category, Score = score });
            else row.Score = score;
        }
        if (entry.Id == 0) db.Add(entry);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private IQueryable<ScheduleItem> FocusItems(string owner) =>
        db.ScheduleItems.AsNoTracking().Where(x => x.UserId == owner && !x.IsDeleted);

    private IQueryable<ScheduleItem> CurrentFocusItems(string owner, DateTime now) =>
        FocusItems(owner).Where(x => x.StartsAt <= now && x.EndsAt > now &&
            (x.State == TaskState.Pending || x.State == TaskState.Active || x.State == TaskState.Paused));

    private sealed record FocusSchedule(string Title, DateTime StartsAt, DateTime EndsAt, TaskState State);

    private static Task<FocusSchedule?> FindFocusScheduleAsync(IQueryable<ScheduleItem> items, int id, CancellationToken ct) =>
        items.Where(x => x.Id == id).Select(x => new FocusSchedule(x.Title, x.StartsAt, x.EndsAt, x.State)).SingleOrDefaultAsync(ct);

    public async Task<FocusOptions> FocusOptionsAsync(string owner, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var items = await CurrentFocusItems(owner, now).OrderBy(x => x.StartsAt).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.Title, x.EndsAt }).ToListAsync(ct);
        return new(PlannerTime.IsoUtc(now), items.Select(x => new FocusOption(x.Id, x.Title, PlannerTime.IsoUtc(x.EndsAt))).ToArray());
    }

    public async Task<FocusSnapshot> StartAsync(string owner, FocusInput input, CancellationToken ct)
    {
        var durations = input.Mode switch
        {
            "Pomodoro" => (25, 5), "Deep Work" => (50, 10), "Study Session" => (90, 0),
            "Custom" when input.Minutes is >= 1 and <= 720 => (input.Minutes.Value, input.BreakMinutes ?? 0),
            _ => throw new PlannerException("Chế độ đồng hồ không hợp lệ.")
        };
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        if (await db.FocusSessions.AnyAsync(x => x.UserId == owner && x.EndedAt == null, ct))
            throw new PlannerException("Bạn đã có phiên đang chạy hoặc tạm dừng.", 409);
        var now = clock.GetUtcNow().UtcDateTime;
        FocusSchedule? schedule = null;
        if (input.ScheduleItemId is int scheduleId)
        {
            schedule = await FindFocusScheduleAsync(CurrentFocusItems(owner, now), scheduleId, ct);
            if (schedule is null)
                throw new PlannerException("Chọn công việc đang diễn ra hoặc dùng phiên độc lập.", field: "scheduleItemId");
        }
        var session = new FocusSession
        {
            UserId = owner, StartedAt = now, ResumedAt = now, Mode = input.Mode, ScheduleItemId = input.ScheduleItemId,
            TargetSeconds = durations.Item1 * 60, BreakSeconds = durations.Item2 * 60
        };
        db.FocusSessions.Add(session);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Snapshot(session, now, schedule?.EndsAt, schedule?.Title);
    }

    public async Task<FocusSnapshot?> RunningAsync(string owner, CancellationToken ct)
    {
        var row = await db.FocusSessions.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == owner && x.EndedAt == null, ct);
        if (row is null) return null;
        var schedule = row.ScheduleItemId is int scheduleId
            ? await FindFocusScheduleAsync(FocusItems(owner), scheduleId, ct)
            : null;
        return Snapshot(row, clock.GetUtcNow().UtcDateTime, schedule?.EndsAt, schedule?.Title);
    }

    public async Task<FocusSnapshot> FocusActionAsync(string owner, int id, string action, CancellationToken ct)
    {
        if (action is not ("pause" or "resume" or "stop" or "reset")) throw new PlannerException("Thao tác không hợp lệ.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var row = await db.FocusSessions.SingleOrDefaultAsync(x => x.Id == id && x.UserId == owner, ct) ?? throw PlannerSchedules.Missing();
        var now = clock.GetUtcNow().UtcDateTime;
        var schedule = row.ScheduleItemId is int scheduleId
            ? await FindFocusScheduleAsync(FocusItems(owner), scheduleId, ct)
            : null;
        if (row.EndedAt.HasValue) return Snapshot(row, now, schedule?.EndsAt, schedule?.Title);
        if (action == "resume")
        {
            if (row.ScheduleItemId.HasValue && (schedule is null || schedule.StartsAt > now || schedule.EndsAt <= now ||
                schedule.State is not (TaskState.Pending or TaskState.Active or TaskState.Paused)))
                throw new PlannerException("Ca này không còn diễn ra. Chọn Dừng và lưu để ghi nhận thời gian đã tập trung.", 409);
            row.ResumedAt ??= now;
        }
        else
        {
            if (row.ResumedAt is DateTime resumed)
            {
                var from = schedule is not null && schedule.StartsAt > resumed ? schedule.StartsAt : resumed;
                var until = schedule is not null && schedule.EndsAt < now ? schedule.EndsAt : now;
                row.ActiveSeconds = Math.Min(row.TargetSeconds, row.ActiveSeconds + (int)Math.Clamp((until - from).TotalSeconds, 0, row.TargetSeconds));
            }
            row.ResumedAt = null;
            if (action == "reset") db.Remove(row);
            if (action == "stop")
            {
                row.EndedAt = now;
                if (schedule is not null)
                {
                    var seconds = await db.FocusSessions.Where(x => x.UserId == owner && x.ScheduleItemId == row.ScheduleItemId
                        && x.EndedAt != null).SumAsync(x => (long)x.ActiveSeconds, ct);
                    var minutes = (int)((seconds + row.ActiveSeconds) / 60);
                    await db.ScheduleItems.Where(x => x.UserId == owner && x.Id == row.ScheduleItemId && !x.IsDeleted)
                        .ExecuteUpdateAsync(x => x
                            .SetProperty(y => y.ActualMinutes, y => (y.ManualActualMinutes ?? y.ActualMinutes) > minutes
                                ? (y.ManualActualMinutes ?? y.ActualMinutes) : minutes)
                            .SetProperty(y => y.ManualActualMinutes, y => y.ManualActualMinutes ?? y.ActualMinutes)
                            .SetProperty(y => y.FocusMinutes, minutes), ct);
                }
            }
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Snapshot(row, now, schedule?.EndsAt, schedule?.Title);
    }

    private IQueryable<FocusSession> SavedFocus(string owner) =>
        db.FocusSessions.AsNoTracking().Where(x => x.UserId == owner && x.EndedAt != null);

    public Task<IReadOnlyList<FocusSnapshot>> HistoryAsync(string owner, CancellationToken ct) =>
        ReadFocusHistoryAsync(owner, SavedFocus(owner), ct);

    public async Task<FocusTaskHistory> TaskFocusHistoryAsync(string owner, int itemId, CancellationToken ct)
    {
        var saved = SavedFocus(owner).Where(x => x.ScheduleItemId == itemId);
        var total = await saved.SumAsync(x => (long)x.ActiveSeconds, ct);
        return new(await ReadFocusHistoryAsync(owner, saved, ct), total);
    }

    private async Task<IReadOnlyList<FocusSnapshot>> ReadFocusHistoryAsync(string owner, IQueryable<FocusSession> saved, CancellationToken ct)
    {
        var items = FocusItems(owner);
        var rows = await saved.OrderByDescending(x => x.StartedAt).ThenByDescending(x => x.Id).Take(50)
            .Select(x => new { Session = x, Title = items.Where(item => item.Id == x.ScheduleItemId).Select(item => item.Title).FirstOrDefault() })
            .ToListAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        return rows.Select(x => Snapshot(x.Session, now, scheduleTitle: x.Title)).ToList();
    }

    private static FocusSnapshot Snapshot(FocusSession row, DateTime now, DateTime? scheduleEnd = null, string? scheduleTitle = null) =>
        new(row.Id, row.Mode, row.ScheduleItemId,
        PlannerTime.IsoUtc(row.StartedAt), row.ResumedAt.HasValue ? PlannerTime.IsoUtc(row.ResumedAt.Value) : null,
        row.ActiveSeconds, row.TargetSeconds, row.BreakSeconds,
        row.EndedAt.HasValue ? PlannerTime.IsoUtc(row.EndedAt.Value) : null, PlannerTime.IsoUtc(now),
        scheduleEnd.HasValue ? PlannerTime.IsoUtc(scheduleEnd.Value) : null, scheduleTitle);
}
