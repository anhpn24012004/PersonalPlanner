using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Services;

public sealed class Projects(PlannerDb db)
{
    public IQueryable<PersonalProject> Query(string owner) => db.Projects.Where(x => x.UserId == owner);

    public Task<List<PersonalProject>> ListAsync(string owner, CancellationToken ct) =>
        Query(owner).AsNoTracking().Include(x => x.Category).Include(x => x.Tasks)
            .OrderBy(x => x.Status).ThenByDescending(x => x.Priority).ThenBy(x => x.Due).AsSplitQuery().ToListAsync(ct);

    public Task<PersonalProject> ReadAsync(string owner, int id, CancellationToken ct) =>
        RequireAsync(Query(owner).AsNoTracking().Include(x => x.Category).Include(x => x.Goals).ThenInclude(x => x.Goal)
            .Include(x => x.Milestones).Include(x => x.Tasks).ThenInclude(x => x.Checklist)
            .Include(x => x.Budget).ThenInclude(x => x!.Overrides).AsSplitQuery(), id, ct);

    public async Task<int> SaveAsync(string owner, int id, ProjectInput input, CancellationToken ct)
    {
        if (!PlanningWeek.ValidDate(input.Start) || !PlanningWeek.ValidDate(input.Due) || input.Due < input.Start)
            throw new PlannerException("Ngày kết thúc phải từ ngày bắt đầu trở đi và nằm trong khoảng 2000–2100.", field: "Due");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var category = await db.Categories.SingleOrDefaultAsync(x => x.UserId == owner && x.Id == input.CategoryId, ct)
            ?? throw PlannerSchedules.Missing();
        var goals = input.GoalIds.Distinct().ToArray();
        if (goals.Length > 30 || await db.Goals.CountAsync(x => x.UserId == owner && goals.Contains(x.Id), ct) != goals.Length)
            throw new PlannerException("Mục tiêu liên kết không hợp lệ.", field: "GoalIds");
        var item = id == 0 ? new PersonalProject { UserId = owner } :
            await RequireAsync(Query(owner).Include(x => x.Goals), id, ct);
        item.Name = input.Name.Trim();
        item.Description = input.Description?.Trim() ?? "";
        item.Level = input.Level?.Trim() ?? "";
        item.Outcome = input.Outcome?.Trim() ?? "";
        item.Category = category;
        item.Start = input.Start;
        item.Due = input.Due;
        item.Priority = input.Priority;
        item.Status = input.Status;
        db.GoalProjects.RemoveRange(item.Goals.Where(x => !goals.Contains(x.GoalId)));
        item.Goals.AddRange(goals.Except(item.Goals.Select(x => x.GoalId)).Select(goal => new GoalProject { UserId = owner, GoalId = goal }));
        if (id == 0) db.Projects.Add(item);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return item.Id;
    }

    public async Task SaveTaskAsync(string owner, int project, int id, ProjectTaskInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var row = await RequireAsync(Query(owner).Include(x => x.Milestones).Include(x => x.Tasks)
            .ThenInclude(x => x.Checklist).AsSplitQuery(), project, ct);
        if (input.Title.Trim().Length == 0) throw new PlannerException("Nhập tên nhiệm vụ.", field: "Title");
        if (input.Due < row.Start || input.Due > row.Due)
            throw new PlannerException("Chọn ngày trong khoảng thời gian của dự án.", field: "Due");
        if (input.MilestoneId.HasValue && row.Milestones.All(x => x.Id != input.MilestoneId))
            throw PlannerSchedules.Missing();
        var cursor = input.PrerequisiteId;
        var visited = new HashSet<int> { id };
        while (cursor is int dependency)
        {
            if (!visited.Add(dependency)) throw new PlannerException("Thứ tự phụ thuộc tạo thành vòng lặp.", field: "PrerequisiteId");
            cursor = (row.Tasks.SingleOrDefault(x => x.Id == dependency) ?? throw PlannerSchedules.Missing()).PrerequisiteId;
        }
        var task = id == 0 ? new ProjectTask { ProjectId = project } : row.Tasks.SingleOrDefault(x => x.Id == id) ?? throw PlannerSchedules.Missing();
        var previousMilestone = task.MilestoneId;
        task.Title = input.Title.Trim();
        task.Outcome = input.Outcome?.Trim() ?? "";
        task.Minutes = input.Minutes;
        task.Due = input.Due;
        task.MilestoneId = input.MilestoneId;
        task.PrerequisiteId = input.PrerequisiteId;
        task.Priority = input.Priority;
        var checklist = PlannerSchedules.Split(input.Checklist, 280).Distinct().ToArray();
        db.ProjectChecks.RemoveRange(task.Checklist.Where(x => !checklist.Contains(x.Text)));
        var newChecks = checklist.Except(task.Checklist.Select(x => x.Text)).Select(text => new ProjectCheck { Text = text }).ToArray();
        task.Checklist.AddRange(newChecks);
        if (newChecks.Length != 0 || task.PrerequisiteId is int prerequisite && row.Tasks.Any(x => x.Id == prerequisite && !x.Completed))
            task.Completed = false;
        if (!task.Completed && task.MilestoneId is int milestone)
            row.Milestones.Single(x => x.Id == milestone).Completed = false;
        if (previousMilestone != task.MilestoneId && previousMilestone is int oldMilestone)
            row.Milestones.Single(x => x.Id == oldMilestone).Completed = false;
        if (id == 0) row.Tasks.Add(task);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task SaveMilestoneAsync(string owner, int project, int id, string title, DateOnly due, CancellationToken ct)
    {
        var row = await RequireAsync(Query(owner).Include(x => x.Milestones), project, ct);
        if (string.IsNullOrWhiteSpace(title) || title.Length > 180)
            throw new PlannerException("Tên cột mốc cần từ 1 đến 180 ký tự.", field: "title");
        if (due < row.Start || due > row.Due)
            throw new PlannerException("Chọn hạn trong khoảng thời gian của dự án.", field: "due");
        var milestone = id == 0 ? new ProjectMilestone { ProjectId = project } : row.Milestones.SingleOrDefault(x => x.Id == id) ?? throw PlannerSchedules.Missing();
        milestone.Title = title.Trim();
        milestone.Due = due;
        if (id == 0) row.Milestones.Add(milestone);
        await db.SaveChangesAsync(ct);
    }

    public async Task SetCompletionAsync(string owner, int project, string item, int id, bool done, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var row = await RequireAsync(Query(owner).Include(x => x.Milestones).Include(x => x.Tasks)
            .ThenInclude(x => x.Checklist).AsSplitQuery(), project, ct);
        switch (item)
        {
            case "task":
                var task = row.Tasks.SingleOrDefault(x => x.Id == id) ?? throw PlannerSchedules.Missing();
                if (done && (task.Checklist.Any(x => !x.Done) || task.PrerequisiteId.HasValue &&
                    row.Tasks.Any(x => x.Id == task.PrerequisiteId && !x.Completed)))
                    throw new PlannerException("Hoàn tất checklist và nhiệm vụ tiên quyết trước.");
                task.Completed = done;
                if (!done && task.MilestoneId is int taskMilestone)
                    row.Milestones.Single(x => x.Id == taskMilestone).Completed = false;
                break;
            case "milestone":
                var milestone = row.Milestones.SingleOrDefault(x => x.Id == id) ?? throw PlannerSchedules.Missing();
                if (done && row.Tasks.Any(x => x.MilestoneId == id && !x.Completed))
                    throw new PlannerException("Cột mốc vẫn còn nhiệm vụ chưa hoàn thành.");
                milestone.Completed = done;
                break;
            case "check":
                var check = row.Tasks.SelectMany(x => x.Checklist).SingleOrDefault(x => x.Id == id) ?? throw PlannerSchedules.Missing();
                await ProgressTracking.UpdateCheckAsync(db, check, done, ct);
                break;
            default: throw PlannerSchedules.Missing();
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private static async Task<PersonalProject> RequireAsync(IQueryable<PersonalProject> query, int id, CancellationToken ct) =>
        await query.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw PlannerSchedules.Missing();
}
