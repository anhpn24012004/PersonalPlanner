using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Services;

public sealed class StudyContent(PlannerDb db)
{
    public const int MaxAttachmentBytes = 2 * 1024 * 1024;
    public const int MaxAttachments = 10;

    public async Task SaveTopicAsync(string owner, int schedule, int id, StudyInput input, CancellationToken ct)
    {
        if (input.Title.Trim().Length == 0) throw new PlannerException("Nhập tên chủ đề.", field: "Title");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var item = await db.ScheduleItems.Include(x => x.Category).Include(x => x.Checklist).AsSplitQuery()
            .SingleOrDefaultAsync(x => x.UserId == owner && x.Id == schedule && !x.IsDeleted, ct) ?? throw PlannerSchedules.Missing();
        if (item.Category.Kind != CategoryKind.Study) throw new PlannerException("Chủ đề học cần thuộc một ca học.");
        if (item.Checklist.Where(x => x.Kind == ChecklistKind.Topic && x.Id != id).Sum(x => x.PlannedMinutes ?? 0)
            + input.Minutes > item.PlannedMinutes) throw new PlannerException("Tổng số phút của các chủ đề vượt thời lượng ca.", field: "Minutes");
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
         orderby file.Id
         select new AttachmentInfo(file.Id, file.FileName, file.ContentType)).ToListAsync(ct);

    public async Task<Attachment> AttachmentAsync(string owner, int id, CancellationToken ct) =>
        await (from file in db.Attachments.AsNoTracking() join row in db.ScheduleItems.AsNoTracking() on file.ScheduleItemId equals row.Id
            where file.Id == id && row.UserId == owner && !row.IsDeleted select file).SingleOrDefaultAsync(ct) ?? throw PlannerSchedules.Missing();

    public async Task SaveAttachmentsAsync(string owner, int item, IReadOnlyList<AttachmentUpload> files, CancellationToken ct)
    {
        if (files.Count == 0) throw new PlannerException("Chọn ảnh hoặc tệp để đính kèm.");
        if (files.Count > MaxAttachments) throw new PlannerException($"Mỗi công việc chứa tối đa {MaxAttachments} tệp.");
        var attachments = files.Select(file => ValidateAttachment(item, file)).ToArray();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        if (!await db.ScheduleItems.AnyAsync(x => x.UserId == owner && x.Id == item && !x.IsDeleted, ct))
            throw PlannerSchedules.Missing();
        var remaining = Math.Max(0, MaxAttachments - await db.Attachments.CountAsync(x => x.ScheduleItemId == item, ct));
        if (attachments.Length > remaining)
            throw new PlannerException(remaining == 0
                ? $"Công việc này đã đủ {MaxAttachments} tệp đính kèm."
                : $"Công việc này chỉ còn chỗ cho {remaining} tệp đính kèm.");
        db.Attachments.AddRange(attachments);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private static Attachment ValidateAttachment(int item, AttachmentUpload upload)
    {
        var name = Path.GetFileName(upload.Name);
        var data = upload.Content;
        if (name.Length is 0 or > 180 || data.Length is 0 or > MaxAttachmentBytes)
            throw new PlannerException("Mỗi tệp cần có tên hợp lệ và dung lượng tối đa 2 MB.");
        var mime = Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".pdf" when data.AsSpan().StartsWith("%PDF-"u8) => "application/pdf",
            ".txt" or ".md" when IsText(data) => "text/plain; charset=utf-8",
            ".jpg" or ".jpeg" when data.AsSpan().StartsWith(new byte[] { 0xff, 0xd8, 0xff }) &&
                data.AsSpan().EndsWith(new byte[] { 0xff, 0xd9 }) => "image/jpeg",
            ".png" when data.Length >= 45 && data.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13 })
                && data.AsSpan(12, 4).SequenceEqual("IHDR"u8) && data.AsSpan(data.Length - 8, 4).SequenceEqual("IEND"u8) => "image/png",
            ".webp" when IsWebp(data) => "image/webp",
            _ => ""
        };
        if (mime.Length == 0)
            throw new PlannerException($"«{name}» có định dạng không hợp lệ. Chọn ảnh JPG, PNG, WebP hoặc tệp PDF, TXT, Markdown.");
        return new Attachment { ScheduleItemId = item, FileName = name, ContentType = mime, Content = data };
    }

    private static bool IsWebp(ReadOnlySpan<byte> data) =>
        data.Length >= 20 && data.StartsWith("RIFF"u8) && data.Slice(8, 4).SequenceEqual("WEBP"u8)
        && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4, 4)) == data.Length - 8
        && (data.Slice(12, 4).SequenceEqual("VP8 "u8) || data.Slice(12, 4).SequenceEqual("VP8L"u8)
            || data.Slice(12, 4).SequenceEqual("VP8X"u8));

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
public sealed record AttachmentUpload(string Name, byte[] Content);
