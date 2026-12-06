using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Services;

public sealed record FocusSnapshot(int Id, string Mode, int? ScheduleItemId, string StartedAt, string? ResumedAt,
    int ActiveSeconds, int TargetSeconds, int BreakSeconds, string? EndedAt, string ServerNow);

public sealed class Productivity(PlannerDb db, TimeProvider clock)
{
    public IQueryable<Goal> Goals(string owner) => db.Goals.Where(x => x.UserId == owner)
        .Include(x => x.Milestones).Include(x => x.Category).Include(x => x.Links).ThenInclude(x => x.Item).AsSplitQuery();

    public async Task<int> SaveGoalAsync(string owner, int id, GoalInput input, CancellationToken ct)
    {
        if (input.Start is not DateOnly start || input.Due is not DateOnly due || due < start ||
            due.DayNumber - start.DayNumber > 3660 || input.Title.Trim().Length == 0 || input.LinkedItems.Count > 100)
            throw new PlannerException("Tên, khoảng thời gian hoặc liên kết mục tiêu không hợp lệ.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        if (input.CategoryId.HasValue && !await db.Categories.AnyAsync(x => x.UserId == owner && x.Id == input.CategoryId, ct))
            throw new PlannerException("Danh mục không hợp lệ.");
        var itemIds = input.LinkedItems.Distinct().ToArray();
        if (await db.ScheduleItems.CountAsync(x => x.UserId == owner && !x.IsDeleted && itemIds.Contains(x.Id), ct) != itemIds.Length)
            throw new PlannerException("Công việc liên kết không hợp lệ.");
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
        return db.DailyReviews.AsNoTracking().Include(x => x.Scores).ThenInclude(x => x.Category)
            .SingleOrDefaultAsync(x => x.UserId == owner && x.Day == day, ct);
    }

    public async Task SaveReviewAsync(string owner, ReviewInput input, CancellationToken ct)
    {
        if (input.Day is not DateOnly date || date.Year is < 2000 or > 2100)
            throw new PlannerException("Ngày nhật ký không hợp lệ.");
        var day = date.ToDateTime(TimeOnly.MinValue);
        if (input.Scores.Values.Any(x => x is < 0 or > 10)) throw new PlannerException("Điểm cần từ 0 đến 10.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var allowed = await db.Categories.Where(x => x.UserId == owner && x.Kind == CategoryKind.Study).Select(x => x.Id).ToListAsync(ct);
        if (input.Scores.Keys.Any(x => !allowed.Contains(x))) throw new PlannerException("Môn học không hợp lệ.");
        var entry = await db.DailyReviews.Include(x => x.Scores).SingleOrDefaultAsync(x => x.UserId == owner && x.Day == day, ct)
            ?? new DailyReview { UserId = owner, Day = day };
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
        if (input.ScheduleItemId.HasValue && !await db.ScheduleItems.AnyAsync(x =>
            x.UserId == owner && x.Id == input.ScheduleItemId && !x.IsDeleted, ct))
            throw new PlannerException("Công việc không hợp lệ.");
        var now = clock.GetUtcNow().UtcDateTime;
        var session = new FocusSession
        {
            UserId = owner, StartedAt = now, ResumedAt = now, Mode = input.Mode, ScheduleItemId = input.ScheduleItemId,
            TargetSeconds = durations.Item1 * 60, BreakSeconds = durations.Item2 * 60
        };
        db.FocusSessions.Add(session);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Snapshot(session, now);
    }

    public async Task<FocusSnapshot?> RunningAsync(string owner, CancellationToken ct)
    {
        var row = await db.FocusSessions.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == owner && x.EndedAt == null, ct);
        return row is null ? null : Snapshot(row, clock.GetUtcNow().UtcDateTime);
    }

    public async Task<FocusSnapshot> FocusActionAsync(string owner, int id, string action, CancellationToken ct)
    {
        if (action is not ("pause" or "resume" or "stop" or "reset")) throw new PlannerException("Thao tác không hợp lệ.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var row = await db.FocusSessions.SingleOrDefaultAsync(x => x.Id == id && x.UserId == owner, ct) ?? throw PlannerSchedules.Missing();
        var now = clock.GetUtcNow().UtcDateTime;
        if (row.EndedAt.HasValue) return Snapshot(row, now);
        if (action == "resume")
            row.ResumedAt ??= now;
        else
        {
            if (row.ResumedAt is DateTime resumed)
                row.ActiveSeconds = Math.Min(row.TargetSeconds, row.ActiveSeconds + (int)Math.Clamp((now - resumed).TotalSeconds, 0, row.TargetSeconds));
            row.ResumedAt = null;
            if (action == "reset") db.Remove(row);
            if (action == "stop")
            {
                row.EndedAt = now;
                if (row.ScheduleItemId.HasValue)
                {
                    var seconds = await db.FocusSessions.Where(x => x.UserId == owner && x.ScheduleItemId == row.ScheduleItemId
                        && x.EndedAt != null).SumAsync(x => (long)x.ActiveSeconds, ct);
                    var credited = (int)((seconds + row.ActiveSeconds) / 60 - seconds / 60);
                    await db.ScheduleItems.Where(x => x.UserId == owner && x.Id == row.ScheduleItemId && !x.IsDeleted)
                        .ExecuteUpdateAsync(x => x.SetProperty(y => y.ActualMinutes, y => y.ActualMinutes + credited), ct);
                }
            }
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Snapshot(row, now);
    }

    public async Task<IReadOnlyList<FocusSnapshot>> HistoryAsync(string owner, CancellationToken ct)
    {
        var rows = await db.FocusSessions.AsNoTracking().Where(x => x.UserId == owner && x.EndedAt != null)
            .OrderByDescending(x => x.StartedAt).Take(50).ToListAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        return rows.Select(x => Snapshot(x, now)).ToList();
    }

    private static FocusSnapshot Snapshot(FocusSession row, DateTime now) => new(row.Id, row.Mode, row.ScheduleItemId,
        PlannerTime.IsoUtc(row.StartedAt), row.ResumedAt.HasValue ? PlannerTime.IsoUtc(row.ResumedAt.Value) : null,
        row.ActiveSeconds, row.TargetSeconds, row.BreakSeconds,
        row.EndedAt.HasValue ? PlannerTime.IsoUtc(row.EndedAt.Value) : null, PlannerTime.IsoUtc(now));
}
