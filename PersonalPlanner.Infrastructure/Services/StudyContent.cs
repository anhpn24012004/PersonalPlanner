using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Services;

public sealed class StudyContent(PlannerDb db)
{
    public async Task SaveTopicAsync(string owner, int schedule, int id, StudyInput input, CancellationToken ct)
    {
        if (input.Title.Trim().Length == 0) throw new PlannerException("Nhập tên chủ đề.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var item = await db.ScheduleItems.Include(x => x.Category).Include(x => x.Checklist).AsSplitQuery()
            .SingleOrDefaultAsync(x => x.UserId == owner && x.Id == schedule && !x.IsDeleted, ct) ?? throw PlannerSchedules.Missing();
        if (item.Category.Kind != CategoryKind.Study) throw new PlannerException("Chủ đề học cần thuộc một ca học.");
        if (item.Checklist.Where(x => x.Kind == ChecklistKind.Topic && x.Id != id).Sum(x => x.PlannedMinutes ?? 0)
            + input.Minutes > item.PlannedMinutes) throw new PlannerException("Tổng số phút của các chủ đề vượt thời lượng ca.");
        var row = id == 0 ? new ChecklistItem { ScheduleItemId = schedule, Kind = ChecklistKind.Topic,
            Position = item.Checklist.Count == 0 ? 0 : item.Checklist.Max(x => x.Position) + 1 } :
            item.Checklist.SingleOrDefault(x => x.Id == id && x.Kind == ChecklistKind.Topic) ?? throw PlannerSchedules.Missing();
        row.Text = input.Title.Trim();
        row.PlannedMinutes = input.Minutes;
        row.Theory = input.Theory ?? "";
        row.Example = input.Example ?? "";
        row.Code = input.Code ?? "";
        row.CodeLanguage = input.CodeLanguage ?? "";
        SyncChildren(row, schedule, ChecklistKind.Exercise, input.Exercises);
        SyncChildren(row, schedule, ChecklistKind.Knowledge, input.Checklist);
        if (id == 0) db.ChecklistItems.Add(row);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public Task<List<AttachmentInfo>> AttachmentsAsync(string owner, int item, CancellationToken ct) =>
        (from file in db.Attachments.AsNoTracking() join row in db.ScheduleItems.AsNoTracking() on file.ScheduleItemId equals row.Id
         where row.Id == item && row.UserId == owner && !row.IsDeleted
         select new AttachmentInfo(file.Id, file.FileName, file.ContentType)).ToListAsync(ct);

    public async Task<Attachment> AttachmentAsync(string owner, int id, CancellationToken ct) =>
        await (from file in db.Attachments.AsNoTracking() join row in db.ScheduleItems.AsNoTracking() on file.ScheduleItemId equals row.Id
            where file.Id == id && row.UserId == owner && !row.IsDeleted select file).SingleOrDefaultAsync(ct) ?? throw PlannerSchedules.Missing();

    public async Task SaveAttachmentAsync(string owner, int item, string name, byte[] data, CancellationToken ct)
    {
        name = Path.GetFileName(name);
        var mime = Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".pdf" when data.AsSpan().StartsWith("%PDF-"u8) => "application/pdf",
            ".txt" or ".md" when IsText(data) => "text/plain; charset=utf-8",
            _ => ""
        };
        if (name.Length is 0 or > 180 || data.Length is 0 or > 2_097_152 || mime.Length == 0)
            throw new PlannerException("Chọn PDF, TXT hoặc Markdown hợp lệ, tối đa 2 MB.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        if (!await db.ScheduleItems.AnyAsync(x => x.UserId == owner && x.Id == item && !x.IsDeleted, ct))
            throw PlannerSchedules.Missing();
        if (await db.Attachments.CountAsync(x => x.ScheduleItemId == item, ct) >= 10)
            throw new PlannerException("Mỗi công việc chứa tối đa 10 tệp.");
        db.Attachments.Add(new Attachment { ScheduleItemId = item, FileName = name, ContentType = mime, Content = data });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<int> DeleteAttachmentAsync(string owner, int id, CancellationToken ct)
    {
        var row = await AttachmentAsync(owner, id, ct);
        await db.Attachments.Where(x => x.Id == row.Id).ExecuteDeleteAsync(ct);
        return row.ScheduleItemId;
    }

    private void SyncChildren(ChecklistItem parent, int item, ChecklistKind kind, string? text)
    {
        var wanted = PlannerSchedules.Split(text, 500);
        var removed = parent.Children.Where(x => x.Kind == kind && !wanted.Contains(x.Text)).ToArray();
        db.RemoveRange(removed);
        parent.Children.RemoveAll(removed.Contains);
        for (var i = 0; i < wanted.Length; i++)
        {
            var value = wanted[i];
            var child = parent.Children.FirstOrDefault(x => x.Kind == kind && x.Text == value);
            if (child is null) parent.Children.Add(new ChecklistItem { ScheduleItemId = item, Kind = kind, Text = value, Position = i });
            else child.Position = i;
        }
    }

    private static bool IsText(byte[] bytes)
    {
        if (bytes.Contains((byte)0)) return false;
        try { _ = new System.Text.UTF8Encoding(false, true).GetCharCount(bytes); return true; }
        catch (System.Text.DecoderFallbackException) { return false; }
    }
}

public sealed record AttachmentInfo(int Id, string Name, string ContentType);
