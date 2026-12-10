using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Services;

public sealed record ProjectDayPreview(int ProjectId, string Project, Guid DraftId, DateOnly Day, string Source,
    string? Milestone, int AvailableMinutes, IReadOnlyList<AiItem> Items);
public sealed record ProjectDayConfirmation(DateOnly Day, int Count, bool AlreadyConfirmed);

public sealed class ProjectDailyTasks(PlannerDb db, Projects projects, TimeBudgets budgets, PlanningContext context, AiSchedules ai)
{
    public async Task<ProjectDayPreview> ProposeAsync(string owner, int id, string zone, DateOnly day, int? minutes, CancellationToken ct)
    {
        var project = await projects.ReadAsync(owner, id, ct);
        ValidateDay(project, day);
        if (minutes is < 1 or > 1440) throw new PlannerException("Nhập thời lượng từ 1 đến 1.440 phút.", field: "minutes");
        var available = await CapacityAsync(owner, project, zone, day, ct);
        var desired = TimeBudgets.Limits(project, day).Desired;
        var target = Math.Min(available, minutes ?? (desired > 0 ? desired : 60));
        if (target == 0) throw new PlannerException("Ngày này đã hết quỹ thời gian. Chọn ngày khác hoặc điều chỉnh quỹ của dự án.", field: "day");
        var milestone = MilestoneForDay(project, day);
        var done = string.Join(", ", project.Tasks.Where(x => x.Completed).OrderByDescending(x => x.Due).Take(8).Select(x => x.Title));
        var pending = string.Join(", ", project.Tasks.Where(x => !x.Completed && x.Due <= day &&
                (milestone == null ? x.Due == day : x.MilestoneId == milestone.Id))
            .OrderByDescending(x => x.Due).Take(8).Select(x => x.Title));
        var date = day.ToDateTime(TimeOnly.MinValue);
        var review = await db.DailyReviews.AsNoTracking().Where(x => x.UserId == owner && x.Day < date)
            .OrderByDescending(x => x.Day).Select(x => x.ToReview != "" ? x.ToReview : x.Unclear).FirstOrDefaultAsync(ct);
        var prompt = $"""
            Đề xuất 1 đến 5 nhiệm vụ cụ thể có thể thực hiện trong đúng ngày {day:yyyy-MM-dd} cho dự án «{project.Name}».
            Danh mục: {project.Category.Name}. Dùng type {project.Category.Kind}. Trình độ: {project.Level}. Kết quả cần đạt: {project.Outcome}.
            Cột mốc được chọn theo ngày yêu cầu: {milestone?.Title ?? "chưa có"}, hạn: {milestone?.Due:dd/MM/yyyy}.
            Đề xuất nhiệm vụ trực tiếp phục vụ nội dung của cột mốc được chọn. Các cột mốc trước chỉ là bối cảnh.
            Đã hoàn thành: {done}. Nhiệm vụ đang có trong phạm vi này: {pending}.
            Nhật ký gần nhất, chỉ dùng khi liên quan dự án: {Limit(review ?? "", 350)}.
            Tổng thời lượng các nhiệm vụ tối đa {target} phút. Tập trung vào bước tiếp theo của cột mốc đang làm.
            Mỗi scheduleItem là một nhiệm vụ cho ngày đã chọn. Dùng checklist cho các bước cụ thể.
            Các mốc giờ chỉ phục vụ schema. Không tạo kế hoạch cho các ngày khác hoặc toàn bộ lộ trình.
            """;
        var draft = await ai.GenerateAsync(owner, zone, new GenerateInput { Date = day, Prompt = prompt }, ct, roadmapProject: id,
            projectDay: new(new(target, project.Category.Name, project.Category.Kind), milestone?.Id, doc =>
            {
                var items = Candidates(doc, project, target);
                if (items.Count == 0)
                    throw new PlannerException("AI chưa đề xuất nhiệm vụ vừa quỹ thời gian này. Hãy thử thời lượng khác.", 422);
                return doc with { ScheduleItems = items.ToArray() };
            }));
        return new(id, project.Name, draft.Id, day, draft.Source, milestone?.Title, target, draft.Document.ScheduleItems);
    }

    public async Task<ProjectDayConfirmation> ConfirmAsync(string owner, int id, string zone, Guid draftId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var draft = await db.AiDrafts.SingleOrDefaultAsync(x => x.Id == draftId && x.UserId == owner
            && x.RoadmapProjectId == id && x.ProjectDayMinutes != null, ct) ?? throw PlannerSchedules.Missing();
        if (draft.ConfirmedAt != null) return new(draft.Day, draft.SavedCount, true);
        var project = await projects.ReadAsync(owner, id, ct);
        ValidateDay(project, draft.Day);
        if (draft.ProjectDayMilestoneId != MilestoneForDay(project, draft.Day)?.Id)
            throw new PlannerException("Cột mốc của ngày này đã thay đổi. Hãy tạo đề xuất mới.", 409);
        var document = AiDocuments.Parse(draft.Json);
        var items = Candidates(document, project, draft.ProjectDayMinutes!.Value);
        if (items.Count != document.ScheduleItems.Length)
            throw new PlannerException("Danh sách nhiệm vụ ngày này đã thay đổi. Hãy tạo đề xuất mới.", 409);
        if (items.Sum(x => x.DurationMinutes) > await CapacityAsync(owner, project, zone, draft.Day, ct))
            throw new PlannerException("Quỹ thời gian của ngày đã thay đổi. Hãy tạo đề xuất mới.", 409);

        foreach (var item in items)
        {
            var checklist = item.Checklist.Concat(item.Topics.SelectMany(x => x.Checklist))
                .Select(x => Limit(x.Trim(), 280)).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(12);
            db.ProjectTasks.Add(new()
            {
                ProjectId = id, MilestoneId = draft.ProjectDayMilestoneId, Title = Limit(item.Title.Trim(), 180),
                Minutes = item.DurationMinutes, Due = draft.Day, Outcome = Limit(item.Description, 600),
                Priority = AiDocuments.PriorityValue(item.Priority),
                Checklist = checklist.Select(x => new ProjectCheck { Text = x }).ToList()
            });
        }
        draft.ConfirmedAt = DateTime.UtcNow;
        draft.SavedCount = items.Count;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(draft.Day, items.Count, false);
    }

    private async Task<int> CapacityAsync(string owner, PersonalProject project, string zone, DateOnly day, CancellationToken ct)
    {
        var free = (await context.DailyAsync(owner, day, zone, ct)).AvailableMinutes;
        var range = PlannerTime.Day(day, zone);
        var booked = await db.ScheduleItems.AsNoTracking().Where(x => x.UserId == owner && x.ProjectId == project.Id &&
            x.ProjectTaskId != null && !x.IsDeleted && x.State != TaskState.Skipped && x.State != TaskState.Deferred &&
            x.StartsAt < range.End && x.EndsAt > range.Start).Select(x => x.ProjectTaskId!.Value).Distinct().ToListAsync(ct);
        var reserved = project.Tasks.Where(x => x.Due == day && !booked.Contains(x.Id)).Sum(x => x.Minutes);
        if (project.Budget != null)
        {
            var report = (await budgets.WeekAsync(owner, day, zone, ct)).Single(x => x.Project.Id == project.Id);
            var daily = report.Days.Single(x => x.Day == day);
            free = Math.Min(free, daily.Maximum - daily.Planned);
        }
        return Math.Max(0, free - reserved);
    }

    private static List<AiItem> Candidates(AiDocument doc, PersonalProject project, int limit)
    {
        var names = project.Tasks.Where(x => x.Due == doc.Date).Select(x => x.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var items = new List<AiItem>();
        foreach (var item in doc.ScheduleItems)
        {
            if (item.DurationMinutes > limit || !names.Add(Limit(item.Title.Trim(), 180))) continue;
            var localStart = PlannerTime.Local(AiDocuments.ReadTime(item.StartAt).UtcDateTime, doc.TimeZone);
            var localEnd = PlannerTime.Local(AiDocuments.ReadTime(item.EndAt).UtcDateTime, doc.TimeZone);
            if (DateOnly.FromDateTime(localStart) != doc.Date || localEnd > doc.Date.AddDays(1).ToDateTime(TimeOnly.MinValue)) continue;
            if (AiDocuments.Kind(item.Type) != project.Category.Kind) continue;
            items.Add(item);
            limit -= item.DurationMinutes;
            if (items.Count == 5 || limit == 0) break;
        }
        return items;
    }

    private static void ValidateDay(PersonalProject project, DateOnly day)
    {
        if (project.Status != ProjectStatus.Active || day < project.Start || day > project.Due)
            throw new PlannerException("Chọn một ngày trong khoảng thời gian của dự án đang hoạt động.", field: "day");
    }

    private static ProjectMilestone? MilestoneForDay(PersonalProject project, DateOnly day)
    {
        var planned = project.Milestones.Where(x => !x.Completed).OrderBy(x => x.Due).ThenBy(x => x.Id);
        return planned.FirstOrDefault(x => x.Due >= day) ?? planned.LastOrDefault();
    }

    private static string Limit(string value, int size) => value[..Math.Min(value.Length, size)];
}
