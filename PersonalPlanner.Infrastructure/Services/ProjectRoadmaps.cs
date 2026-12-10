using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Services;

public sealed record RoadmapPreview(int ProjectId, Guid DraftId, string Source, string Summary, IReadOnlyList<AiItem> Items);
public sealed record RoadmapConfirmation(int Milestones, bool AlreadyConfirmed);

public sealed class ProjectRoadmaps(PlannerDb db, Projects projects, AiSchedules ai)
{
    public async Task<RoadmapPreview> ProposeAsync(string owner, int id, string zone, CancellationToken ct)
    {
        var row = await projects.ReadAsync(owner, id, ct);
        var day = PlannerTime.Today(zone);
        var prompt = $"""
            Đề xuất 3 đến 6 giai đoạn theo thứ tự tiên quyết cho dự án «{row.Name}».
            Trình độ hiện tại: {row.Level}. Kết quả cần đạt: {row.Outcome}. Hạn: {row.Due:dd/MM/yyyy}.
            Mô tả: {row.Description}. Quỹ mỗi ngày dự kiến {row.Budget?.Desired} phút, mỗi tuần {row.Budget?.Weekly} phút.
            Đã có các cột mốc: {string.Join(", ", row.Milestones.Select(x => x.Title).Take(15))}.
            Dùng mỗi scheduleItem làm một cột mốc có kết quả đo được trong title.
            Các mốc giờ ngày {day:yyyy-MM-dd} chỉ phục vụ schema, không dùng để lưu vào lịch.
            Trả topics và checklist rỗng. Chỉ đề xuất các cột mốc, không chia nhiệm vụ theo ngày.
            """;
        var draft = await ai.GenerateAsync(owner, zone, new GenerateInput { Date = day, Prompt = prompt }, ct, roadmapProject: id);
        return new(id, draft.Id, draft.Source, draft.Document.Summary, draft.Document.ScheduleItems.Take(6).ToArray());
    }

    public async Task<RoadmapConfirmation> ConfirmAsync(string owner, int id, Guid draft, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var proposed = await db.AiDrafts.SingleOrDefaultAsync(x => x.Id == draft && x.UserId == owner && x.RoadmapProjectId == id
            && x.ProjectDayMinutes == null, ct)
            ?? throw PlannerSchedules.Missing();
        if (proposed.ConfirmedAt.HasValue) return new(0, true);
        var project = await db.Projects.Include(x => x.Milestones).SingleOrDefaultAsync(x => x.UserId == owner && x.Id == id, ct)
            ?? throw PlannerSchedules.Missing();
        var items = AiDocuments.Parse(proposed.Json).ScheduleItems.Take(6).ToArray();
        var existing = project.Milestones.Select(x => x.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var milestones = 0;
        for (var i = 0; i < items.Length; i++)
        {
            var item = items[i];
            var title = item.Title[..Math.Min(item.Title.Length, 180)];
            if (!existing.Add(title)) continue;
            var due = project.Start.AddDays((project.Due.DayNumber - project.Start.DayNumber) * (i + 1) / items.Length);
            var milestone = new ProjectMilestone { ProjectId = id, Title = title, Due = due };
            project.Milestones.Add(milestone);
            milestones++;
        }
        proposed.SavedCount = milestones;
        proposed.ConfirmedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(milestones, false);
    }
}
