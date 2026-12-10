using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Application.Services;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Services;

public sealed class PlannerSchedules(PlannerDb db, WeeklyRoutines routines)
{
    public IQueryable<ScheduleItem> Query(string userId) =>
        db.ScheduleItems.Where(x => x.UserId == userId && !x.IsDeleted).Include(x => x.Category);

    public Task<List<Category>> CategoriesAsync(string userId, CancellationToken ct) =>
        db.Categories.Where(x => x.UserId == userId).OrderBy(x => x.Name).ToListAsync(ct);

    public Task<List<ScheduleItem>> RangeAsync(string userId, DateTime from, DateTime through, CancellationToken ct) =>
        Query(userId).AsNoTracking().Where(x => x.StartsAt < through && x.EndsAt > from)
            .OrderBy(x => x.StartsAt).ThenBy(x => x.Id).ToListAsync(ct);

    public Task<ScheduleItem?> FindAsync(string userId, int id, CancellationToken ct) =>
        Query(userId).AsNoTrackingWithIdentityResolution().Include(x => x.Study).Include(x => x.Checklist)
            .Include(x => x.Assignments).ThenInclude(x => x.Task).ThenInclude(x => x.Checklist)
            .Include(x => x.Resources).AsSplitQuery().SingleOrDefaultAsync(x => x.Id == id, ct);

    public async Task<Category> SaveCategoryAsync(string userId, int id, CategoryInput input, CancellationToken ct)
    {
        var name = input.Name.Trim();
        if (name.Length == 0) throw new PlannerException("Nhập tên danh mục.", field: "Name");
        if (!ScheduleService.ValidColor(input.Color)) throw new PlannerException("Nhập mã màu hợp lệ.", field: "Color");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + userId, ct);
        if (await db.Categories.AnyAsync(x => x.UserId == userId && x.Id != id && x.Name == name, ct))
            throw new PlannerException("Tên danh mục đã được dùng.", 409, field: "Name");
        var row = id == 0 ? new Category { UserId = userId } :
            await db.Categories.SingleOrDefaultAsync(x => x.UserId == userId && x.Id == id, ct) ?? throw Missing();
        row.Name = name;
        row.Color = input.Color;
        row.Kind = input.Kind;
        row.Icon = input.Icon;
        row.Description = input.Description ?? "";
        row.Level = input.Level ?? "";
        row.Objective = input.Objective ?? "";
        if (id == 0) db.Categories.Add(row);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return row;
    }

    public async Task<int> SaveAsync(string userId, string zone, int id, ScheduleInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + userId, ct);
        var category = await db.Categories.SingleOrDefaultAsync(x => x.Id == input.CategoryId && x.UserId == userId, ct)
            ?? throw new PlannerException("Danh mục không hợp lệ.", field: "CategoryId");
        var item = id == 0 ? new ScheduleItem { UserId = userId } :
            await Query(userId).Include(x => x.Study).Include(x => x.Checklist).Include(x => x.Resources).Include(x => x.Assignments).AsSplitQuery()
                .SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw Missing();
        var priorStart = item.StartsAt;
        var priorEnd = item.EndsAt;
        var priorReminder = item.ReminderAt;
        var priorState = item.State;
        if (input.ProjectId is int project)
        {
            if (!await db.Projects.AnyAsync(x => x.UserId == userId && x.Id == project, ct)) throw Missing();
            if (item.Assignments.Count > 0 && (project != item.ProjectId ||
                input.ProjectTaskId != item.ProjectTaskId))
                throw new PlannerException("Quản lý phân bổ nhiệm vụ ở chi tiết ca.", field: "ProjectId");
            if (input.ProjectTaskId is int taskId)
            {
                var task = await db.ProjectTasks.SingleOrDefaultAsync(x => x.ProjectId == project && x.Id == taskId, ct) ?? throw Missing();
                if (task.PrerequisiteId is int previous && !await db.ProjectTasks.AnyAsync(x => x.ProjectId == project && x.Id == previous && x.Completed, ct))
                    throw new PlannerException("Hoàn thành nhiệm vụ tiên quyết trước khi xếp lịch.");
            }
            item.ProjectId = input.ProjectId;
            item.ProjectTaskId = input.ProjectTaskId;
        }
        var start = input.Start ?? throw new PlannerException("Hãy nhập giờ bắt đầu.", field: "Start");
        var end = input.End ?? throw new PlannerException("Hãy nhập giờ kết thúc.", field: "End");
        if (start.Year is < 2000 or > 2100 || end.Year is < 2000 or > 2101)
            throw new PlannerException("Ngày phải thuộc khoảng 2000–2100.", field: "Start");
        var utcStart = PlannerTime.ToUtc(start, zone);
        var utcEnd = PlannerTime.ToUtc(end, zone);
        ValidateRange(utcStart, utcEnd);
        var duration = (int)(utcEnd - utcStart).TotalMinutes;
        if (item.Assignments.Count == 0 && item.ProjectId is int assignedProject && item.ProjectTaskId is int assignedTask)
            item.Allocate(assignedProject, assignedTask, duration);
        else if (item.Assignments is [var only] && only.PlannedMinutes == item.PlannedMinutes)
            only.PlannedMinutes = duration;
        if (item.Assignments.Sum(x => x.PlannedMinutes) > duration)
            throw new PlannerException("Khung giờ ngắn hơn tổng số phút đã phân cho nhiệm vụ.", field: "End");
        if (item.Checklist.Where(x => x.Kind == ChecklistKind.Topic).Sum(x => x.PlannedMinutes ?? 0) > (utcEnd - utcStart).TotalMinutes)
            throw new PlannerException("Thời lượng mới ngắn hơn tổng các chủ đề của ca.", field: "End");
        var title = input.Title.Trim();
        if (title.Length == 0) throw new PlannerException("Nhập tiêu đề.", field: "Title");
        if (input.State is not (TaskState.Skipped or TaskState.Deferred) &&
            (id == 0 || utcStart != priorStart || utcEnd != priorEnd || priorState is TaskState.Skipped or TaskState.Deferred))
            await AssertNoConflictAsync(userId, zone, id, utcStart, utcEnd, input.AcceptConflict, ct);
        item.Title = title;
        item.CategoryId = category.Id;
        item.Category = category;
        item.StartsAt = utcStart;
        item.EndsAt = utcEnd;
        item.Description = input.Description ?? "";
        item.Notes = input.Notes ?? "";
        item.Color = string.IsNullOrWhiteSpace(input.Color) ? null : input.Color;
        item.Details = input.Details ?? "";
        if (id == 0 || input.ActualMinutes != item.ActualMinutes)
        {
            item.ManualActualMinutes = input.ActualMinutes;
            item.ActualMinutes = Math.Max(input.ActualMinutes, item.FocusMinutes);
        }
        item.Priority = input.Priority;
        item.State = input.State;
        item.UpdatedAt = DateTime.UtcNow;
        var reminder = input.Reminder.HasValue ? PlannerTime.ToUtc(input.Reminder.Value, zone) : (DateTime?)null;
        if (reminder != priorReminder || utcStart != priorStart) item.ReminderShownAt = null;
        item.ReminderAt = reminder;
        if (id != 0 && (priorStart != utcStart || priorEnd != utcEnd || priorReminder != reminder || priorState != item.State))
            await PlannerNotices.ClearScheduleRemindersAsync(db, userId, id, ct);

        var desired = Split(input.Checklist, 500);
        var rootTasks = item.Checklist.Where(x => x.Kind == ChecklistKind.Task && x.ParentId == null).OrderBy(x => x.Position).ToList();
        if (!rootTasks.Select(x => x.Text).SequenceEqual(desired))
        {
            db.ChecklistItems.RemoveRange(rootTasks);
            item.Checklist.RemoveAll(rootTasks.Contains);
            for (var i = 0; i < desired.Length; i++)
                item.Checklist.Add(new ChecklistItem { Text = desired[i], Position = i, Kind = ChecklistKind.Task,
                    IsDone = rootTasks.Any(x => x.Text == desired[i] && x.IsDone) });
        }
        var links = Split(input.Resources, 2048);
        if (links.Any(x => !AiDocuments.IsWebUrl(x))) throw new PlannerException("Tài liệu phải là URL HTTP(S).", field: "Resources");
        if (!item.Resources.Where(x => !x.IsFile).Select(x => x.Location).Order().SequenceEqual(links.Order()))
        {
            var old = item.Resources.Where(x => !x.IsFile).ToArray();
            db.LearningResources.RemoveRange(old);
            item.Resources.RemoveAll(x => !x.IsFile);
            item.Resources.AddRange(links.Select(x => new LearningResource { Location = x, Name = new Uri(x).Host }));
        }
        if (item.Study is not null || category.Kind == CategoryKind.Study)
        {
            item.Study ??= new StudySession();
            item.Study.Objective = input.Objective ?? "";
            item.Study.SampleCode = input.Code ?? "";
            item.Study.CodeLanguage = input.Language ?? "";
            item.Study.Understanding = input.Understanding;
        }

        var rule = id == 0 ? input.Repeat : item.Repeat;
        item.Repeat = rule;
        if (id == 0 && rule != RepeatInterval.None)
        {
            var until = input.RepeatUntil?.Date ?? start.Date.AddDays(90);
            if (until < start.Date || until > start.Date.AddYears(1))
                throw new PlannerException("Ngày hết lặp phải nằm trong vòng một năm từ ngày bắt đầu.", field: "RepeatUntil");
            item.RepeatUntil = until;
        }
        var occurrences = new List<ScheduleItem>();
        if (id == 0 && rule != RepeatInterval.None)
        {
            var localRoot = new ScheduleItem { StartsAt = start, Repeat = rule, RepeatUntil = item.RepeatUntil };
            var starts = ScheduleService.Occurrences(localRoot, start.Date, item.RepeatUntil!.Value.AddDays(1)).ToArray();
            var planned = new List<ScheduleItem> { item };
            foreach (var local in starts)
            {
                var occurrence = Clone(item, PlannerTime.ToUtc(local, zone));
                occurrence.OccurrenceDate = local.Date;
                await AssertNoConflictAsync(userId, zone, 0, occurrence.StartsAt, occurrence.EndsAt, input.AcceptConflict, ct);
                if (!input.AcceptConflict && planned.Any(row => ScheduleService.Overlaps(occurrence, row)))
                    throw new PlannerException("Thời lượng công việc dài hơn khoảng lặp.", 409);
                planned.Add(occurrence);
                occurrences.Add(occurrence);
            }
        }
        if (id == 0) db.ScheduleItems.Add(item);
        await db.SaveChangesAsync(ct);
        if (occurrences.Count > 0)
        {
            foreach (var occurrence in occurrences) occurrence.SeriesId = item.Id;
            db.ScheduleItems.AddRange(occurrences);
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        return item.Id;
    }

    public async Task AssignAsync(string owner, int id, int taskId, int minutes, bool remove, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var row = await Query(owner).Include(x => x.Assignments).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw Missing();
        var existing = row.Assignments.SingleOrDefault(x => x.ProjectTaskId == taskId);
        if (remove)
        {
            if (existing != null) db.ScheduleTasks.Remove(existing);
            if (row.ProjectTaskId == taskId) row.ProjectTaskId = null;
        }
        else
        {
            var candidate = await (from p in db.Projects from task in p.Tasks
                where p.UserId == owner && p.Status == ProjectStatus.Active && task.Id == taskId select task).SingleOrDefaultAsync(ct) ?? throw Missing();
            if (row.ProjectId.HasValue && candidate.ProjectId != row.ProjectId)
                throw new PlannerException("Chọn nhiệm vụ thuộc cùng dự án với ca.", field: "taskId");
            if (candidate.Completed || candidate.PrerequisiteId is int previous && !await db.ProjectTasks.AnyAsync(x =>
                    x.ProjectId == candidate.ProjectId && x.Id == previous && x.Completed, ct))
                throw new PlannerException("Nhiệm vụ đã xong hoặc còn việc tiên quyết.", field: "taskId");
            if (minutes is < 1 || row.Assignments.Where(x => x.ProjectTaskId != taskId).Sum(x => x.PlannedMinutes) + (long)minutes > row.PlannedMinutes)
                throw new PlannerException("Số phút phân bổ vượt thời lượng còn lại của ca.", field: "minutes");
            row.ProjectId = candidate.ProjectId;
            if (existing == null) row.Allocate(candidate.ProjectId, taskId, minutes);
            else existing.PlannedMinutes = minutes;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task MoveAsync(string userId, string zone, int id, DateTime start, DateTime end, bool accept, CancellationToken ct)
    {
        ValidateRange(start, end);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + userId, ct);
        var item = await Query(userId).Include(x => x.Assignments).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw Missing();
        var topicMinutes = await db.ChecklistItems.Where(x => x.ScheduleItemId == id && x.Kind == ChecklistKind.Topic)
            .SumAsync(x => x.PlannedMinutes ?? 0, ct);
        if (topicMinutes > (end - start).TotalMinutes) throw new PlannerException("Thời lượng mới ngắn hơn tổng các chủ đề của ca.", field: "End");
        if (item.Assignments.Sum(x => x.PlannedMinutes) > (end - start).TotalMinutes)
            throw new PlannerException("Thời lượng mới ngắn hơn tổng số phút đã phân bổ cho nhiệm vụ.", field: "End");
        if (item.StartsAt == start && item.EndsAt == end) return;
        if (item.State is not (TaskState.Skipped or TaskState.Deferred))
            await AssertNoConflictAsync(userId, zone, id, start, end, accept, ct);
        await PlannerNotices.ClearScheduleRemindersAsync(db, userId, id, ct);
        if (item.ReminderAt.HasValue)
        {
            item.ReminderAt += start - item.StartsAt;
            item.ReminderShownAt = null;
        }
        item.StartsAt = start;
        item.EndsAt = end;
        item.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task DeleteAsync(string userId, int id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + userId, ct);
        var count = await Query(userId).Where(x => x.Id == id).ExecuteUpdateAsync(x => x.SetProperty(y => y.IsDeleted, true), ct);
        if (count == 0) throw Missing();
        await PlannerNotices.ClearScheduleRemindersAsync(db, userId, id, ct);
        await db.GoalScheduleItems.Where(x => x.ScheduleItemId == id && x.Item!.UserId == userId).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task StatusAsync(string userId, string zone, int id, TaskState state, CancellationToken ct)
    {
        if (!Enum.IsDefined(state)) throw new PlannerException("Trạng thái không hợp lệ.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + userId, ct);
        var now = DateTime.UtcNow;
        var query = Query(userId).Where(x => x.Id == id);
        if (state is not (TaskState.Skipped or TaskState.Deferred))
        {
            var inactive = await query.Where(x => x.State == TaskState.Skipped || x.State == TaskState.Deferred)
                .Select(x => new { x.StartsAt, x.EndsAt }).SingleOrDefaultAsync(ct);
            if (inactive != null)
                await AssertNoConflictAsync(userId, zone, id, inactive.StartsAt, inactive.EndsAt, false, ct);
        }
        var changed = await query.Where(x => x.State != state)
            .ExecuteUpdateAsync(x => x.SetProperty(y => y.State, state).SetProperty(y => y.UpdatedAt, now), ct);
        if (changed == 0 && !await query.AnyAsync(ct)) throw Missing();
        if (changed != 0 && state is (TaskState.Completed or TaskState.Skipped or TaskState.Deferred))
            await PlannerNotices.ClearScheduleRemindersAsync(db, userId, id, ct);
        await tx.CommitAsync(ct);
    }

    public async Task<CheckResult> CheckAsync(string userId, int id, bool done, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + userId, ct);
        var query = from check in db.ChecklistItems
            join item in db.ScheduleItems on check.ScheduleItemId equals item.Id
            where item.UserId == userId && !item.IsDeleted
            select check;
        var row = await query.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw Missing();
        row.IsDone = done;
        await db.SaveChangesAsync(ct);
        var stats = await query.Where(x => x.ScheduleItemId == row.ScheduleItemId)
            .GroupBy(x => x.ScheduleItemId).Select(g => new { Total = g.Count(), Done = g.Count(x => x.IsDone) }).SingleAsync(ct);
        await tx.CommitAsync(ct);
        return new(id, done, 100 * stats.Done / stats.Total);
    }

    public async Task<int> AddCheckAsync(string userId, int id, string text, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + userId, ct);
        if (!await Query(userId).AnyAsync(x => x.Id == id, ct)) throw Missing();
        text = text.Trim();
        if (text.Length is 0 or > 500) throw new PlannerException("Checklist cần từ 1 đến 500 ký tự.");
        var position = (await db.ChecklistItems.Where(x => x.ScheduleItemId == id).MaxAsync(x => (int?)x.Position, ct) ?? -1) + 1;
        var row = new ChecklistItem { ScheduleItemId = id, Text = text, Position = position };
        db.ChecklistItems.Add(row);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return row.Id;
    }

    public async Task DeleteCheckAsync(string userId, int id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + userId, ct);
        var row = await (from check in db.ChecklistItems join item in db.ScheduleItems on check.ScheduleItemId equals item.Id
            where item.UserId == userId && !item.IsDeleted && check.Id == id select check).SingleOrDefaultAsync(ct) ?? throw Missing();
        await db.ChecklistItems.Where(x => x.ParentId == id).ExecuteDeleteAsync(ct);
        db.Remove(row);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<int> CopyAsync(string userId, string zone, int? id, DateOnly sourceDay, DateOnly targetDay, bool accept, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + userId, ct);
        var day = PlannerTime.Day(sourceDay, zone);
        var query = Query(userId).Include(x => x.Checklist).Include(x => x.Study).Include(x => x.Resources)
            .Include(x => x.Assignments).AsSplitQuery();
        var source = await (id.HasValue ? query.Where(x => x.Id == id) :
            query.Where(x => x.StartsAt >= day.Start && x.StartsAt < day.End)).ToListAsync(ct);
        if (source.Count == 0) throw Missing();
        var copies = new List<ScheduleItem>();
        foreach (var item in source)
        {
            var local = PlannerTime.Local(item.StartsAt, zone);
            var target = PlannerTime.ToUtc(targetDay.ToDateTime(TimeOnly.FromDateTime(local)), zone);
            var copy = Clone(item, target);
            await AssertNoConflictAsync(userId, zone, 0, copy.StartsAt, copy.EndsAt, accept, ct);
            if (!accept && copy.State != TaskState.Skipped && copies.Any(x => x.State != TaskState.Skipped && ScheduleService.Overlaps(x, copy)))
                throw new PlannerException("Các công việc sao chép trùng giờ.", 409);
            copies.Add(copy);
        }
        db.ScheduleItems.AddRange(copies);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return source.Count;
    }

    private async Task AssertNoConflictAsync(string userId, string zone, int id, DateTime from, DateTime through, bool accepted, CancellationToken ct)
    {
        var fixedTimes = await routines.RangeAsync(userId, zone, from, through, ct);
        if (fixedTimes.FirstOrDefault() is { } routine)
            throw new PlannerException($"Trùng giờ với lịch cố định «{routine.Title}». Chọn khung giờ khác.", 422, field: "Start");
        if (accepted) return;
        var conflict = await Query(userId).Where(x => x.Id != id && x.State != TaskState.Skipped && x.State != TaskState.Deferred &&
                x.StartsAt < through && x.EndsAt > from)
            .Select(x => x.Title).FirstOrDefaultAsync(ct);
        if (conflict is not null) throw new PlannerException($"Trùng giờ với «{conflict}».", 409, field: "Start");
    }

    internal static string[] Split(string? input, int max)
    {
        var entries = (input ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray();
        if (entries.Length > 100 || entries.Any(x => x.Length > max))
            throw new PlannerException("Danh sách quá dài hoặc có dòng vượt giới hạn.");
        return entries;
    }

    private static ScheduleItem Clone(ScheduleItem source, DateTime utcStart)
    {
        var copy = ScheduleService.Copy(source, utcStart);
        copy.UserId = source.UserId;
        copy.ProjectId = source.ProjectId;
        copy.ProjectTaskId = source.ProjectTaskId;
        foreach (var link in source.Assignments.OrderBy(x => x.SortOrder))
            copy.Allocate(link.ProjectId, link.ProjectTaskId, link.PlannedMinutes);
        var checks = source.Checklist.Where(x => x.ParentId == null).Select(x => CloneCheck(x, source.Checklist)).ToList();
        copy.Checklist = checks.Concat(checks.SelectMany(x => x.Children)).ToList();
        return copy;
    }

    private static ChecklistItem CloneCheck(ChecklistItem item, List<ChecklistItem> all) => new()
    {
        Text = item.Text, Kind = item.Kind, PlannedMinutes = item.PlannedMinutes, Position = item.Position,
        Theory = item.Theory, Example = item.Example, Code = item.Code, CodeLanguage = item.CodeLanguage,
        Children = item.ParentId is null ? all.Where(x => x.ParentId == item.Id && item.Id != 0).Select(x => CloneCheck(x, all)).ToList() : []
    };

    internal static PlannerException Missing() => new("Không tìm thấy dữ liệu.", 404);
    internal static void ValidateRange(DateTime start, DateTime end)
    {
        if (start.Year < 1999 || end.Year > 2101 || end <= start || end - start > TimeSpan.FromDays(31)
            || (end - start).Ticks % TimeSpan.TicksPerMinute != 0)
            throw new PlannerException("Thời lượng phải từ 1 phút đến 31 ngày.", field: "End");
    }
}

public sealed record CheckResult(int Id, bool Done, int Progress);
