using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Services;

public sealed record TaskExecution(int ScheduleId, DateTime Start, DateTime End, int Planned, int Actual, ExecutionStatus Status);
public sealed record TaskProgress(int TaskId, int Estimate, int ContentPercent, int MissingChecks, IReadOnlyList<TaskExecution> Sessions)
{
    public int Actual => Sessions.Sum(x => x.Actual);
    public int Scheduled => Sessions.Where(x => x.Status is not (ExecutionStatus.Skipped or ExecutionStatus.Deferred)).Sum(x => x.Planned);
    public int Remaining => Math.Max(0, Estimate - Actual);
}

public sealed class ProgressTracking(PlannerDb db)
{
    public async Task<IReadOnlyDictionary<int, TaskProgress>> ProjectAsync(string owner, int project, CancellationToken ct, DateOnly? day = null)
    {
        var tasks = await db.ProjectTasks.AsNoTracking().Where(t => t.ProjectId == project && (day == null || t.Due == day) &&
                db.Projects.Any(p => p.Id == t.ProjectId && p.UserId == owner))
            .Include(x => x.Checklist).ToListAsync(ct);
        if (tasks.Count == 0) return new Dictionary<int, TaskProgress>();
        var ids = tasks.Select(x => x.Id).ToHashSet();
        var rows = await db.ScheduleItems.AsNoTrackingWithIdentityResolution().Where(x => x.UserId == owner &&
            !x.IsDeleted && x.Assignments.Any(a => a.ProjectId == project && ids.Contains(a.ProjectTaskId))).Include(x => x.Assignments).ToListAsync(ct);
        var sessions = rows.SelectMany(s => s.Assignments.Where(x => ids.Contains(x.ProjectTaskId))
            .Select(x => (s, x))).ToLookup(entry => entry.x.ProjectTaskId, entry => new TaskExecution(entry.s.Id,
                entry.s.StartsAt, entry.s.EndsAt, entry.x.PlannedMinutes,
                ProgressRules.CreditedMinutes(entry.s, entry.x.ProjectTaskId), entry.x.ExecutionStatus));
        return tasks.ToDictionary(x => x.Id, x => new TaskProgress(x.Id, x.Minutes, ProgressRules.TaskPercent(x),
            x.Checklist.Count(c => !c.Done), sessions[x.Id].OrderBy(s => s.Start).ToArray()));
    }

    public async Task SetCheckAsync(string owner, int schedule, int check, bool done, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var row = await (from link in db.ScheduleTasks
            from item in link.Task.Checklist
            where link.UserId == owner && link.ScheduleItemId == schedule && !link.Schedule.IsDeleted && item.Id == check
            select item).SingleOrDefaultAsync(ct) ?? throw PlannerSchedules.Missing();
        await UpdateCheckAsync(db, row, done, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public static async Task UpdateCheckAsync(PlannerDb db, ProjectCheck check, bool done, CancellationToken ct)
    {
        check.Done = done;
        if (done) return;
        var task = await db.ProjectTasks.SingleAsync(x => x.Id == check.ProjectTaskId, ct);
        if (!task.Completed) return;
        task.Completed = false;
        if (task.MilestoneId is int milestone)
            await db.ProjectMilestones.Where(x => x.Id == milestone && x.ProjectId == task.ProjectId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Completed, false), ct);
    }
}
