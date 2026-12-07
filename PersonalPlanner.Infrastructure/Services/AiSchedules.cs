using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Application.Services;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.AIProviders;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Services;

public sealed record DraftPreview(Guid Id, AiDocument Document, string Source, string[] Conflicts,
    IReadOnlyDictionary<string, int> Minutes, bool Confirmed, int SavedCount);
public sealed record Confirmation(DateOnly Day, int SavedCount, bool AlreadyConfirmed);
public sealed record AiQuota(int Used, int Limit);
public sealed record DraftListEntry(Guid Id, DateOnly Day, string Source);

public sealed partial class AiSchedules(PlannerDb db, PlannerSchedules schedules, IAiProvider ai, IOptions<AiOptions> config,
    ILogger<AiSchedules> log)
{
    public async Task<DraftPreview> GenerateAsync(string owner, string zone, GenerateInput input, CancellationToken ct,
        AiDocument? baseline = null, int? index = null, PlanningDraftIntent? planning = null)
    {
        var day = input.Date ?? throw new PlannerException("Chọn ngày cần lập lịch.");
        if (day.Year is < 2000 or > 2100 || string.IsNullOrWhiteSpace(input.Prompt) || input.Prompt.Trim().Length < 10)
            throw new PlannerException("Nhập ít nhất 10 ký tự và một ngày từ 2000 đến 2100.");
        if (input.Wake.HasValue && input.Sleep.HasValue && input.Wake >= input.Sleep)
            throw new PlannerException("Giờ đi ngủ phải sau giờ thức dậy trong ngày.");
        var now = DateTime.UtcNow;
        var localToday = PlannerTime.Day(PlannerTime.Today(zone), zone);
        var history = new AiHistory { UserId = owner, Day = day, Prompt = input.Prompt.Trim(), Provider = ai.Name,
            Model = ai.Model, CreatedAt = now };
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.LockAsync("ai:" + owner, ct);
            var quota = await CountQuotaAsync(owner, localToday, ct);
            if (quota.Used >= quota.Limit) throw new PlannerException($"Đã dùng hết {quota.Limit} lượt AI hôm nay.", 429);
            db.AiHistory.Add(history);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        AiDraft? draft = null;
        AiDocument doc;
        try
        {
            var context = "";
            if (input.IncludeExisting)
            {
                var range = PlannerTime.Day(day, zone);
                var items = await schedules.RangeAsync(owner, range.Start, range.End, ct);
                context = string.Join("\n", items.Where(x => x.State != TaskState.Skipped).Take(40).Select(x =>
                    $"{PlannerTime.Local(x.StartsAt, zone):dd/MM HH:mm}–{PlannerTime.Local(x.EndsAt, zone):dd/MM HH:mm}: bận"));
            }
            var anchor = index.HasValue ? baseline!.ScheduleItems[index.Value] : null;
            var result = await ai.GenerateAsync(new AiProviderRequest(input, zone, context, anchor), ct);
            history.InputTokens = result.InputTokens;
            history.OutputTokens = result.OutputTokens;
            doc = AiDocuments.ParseGenerated(result.Json);
            if (doc.Date != day || doc.TimeZone != zone)
                throw new PlannerException("AI trả về ngày hoặc múi giờ khác yêu cầu.", 422);
            if (anchor is not null)
            {
                if (doc.ScheduleItems is not [var single] || single.Type != anchor.Type ||
                    !single.Category.Equals(anchor.Category, StringComparison.OrdinalIgnoreCase) ||
                    AiDocuments.ReadTime(single.StartAt) != AiDocuments.ReadTime(anchor.StartAt) ||
                    AiDocuments.ReadTime(single.EndAt) != AiDocuments.ReadTime(anchor.EndAt))
                    throw new PlannerException("Kết quả tạo lại phải giữ danh mục và đúng khung giờ của ca.", 422);
                var revised = baseline!.ScheduleItems.ToArray();
                revised[index!.Value] = single;
                doc = baseline with { ScheduleItems = revised, Warnings = baseline.Warnings.Concat(doc.Warnings).Distinct().Take(30).ToArray() };
            }
            var warnings = new List<string>(doc.Warnings);
            if (warnings.Count < 30 && input.Wake is TimeOnly wake && doc.ScheduleItems.Any(x =>
                TimeOnly.FromDateTime(PlannerTime.Local(AiDocuments.ReadTime(x.StartAt).UtcDateTime, zone)) < wake))
                warnings.Add("Có công việc bắt đầu trước giờ thức dậy đã chọn.");
            if (warnings.Count < 30 && input.Sleep is TimeOnly sleep && doc.ScheduleItems.Any(x =>
                x.Type != "Sleep" && PlannerTime.Local(AiDocuments.ReadTime(x.EndAt).UtcDateTime, zone) > day.ToDateTime(sleep)))
                warnings.Add("Có công việc ngoài giờ đi ngủ đã chọn.");
            if (anchor is null)
                warnings.AddRange(ConstraintWarnings(doc, input, zone));
            doc = doc with { Warnings = warnings.Distinct().Take(30).ToArray() };
            if (planning is not null) doc = planning.Review(doc);
            draft = CreateDraft(owner, doc, ai.Name, planning?.Id);
            history.CompletedAt = DateTime.UtcNow;
            history.Status = "Completed";
            history.DraftId = draft.Id;
            if (planning is null) await db.SaveChangesAsync(ct);
            else await PersistPlanningDraftAsync(owner, planning.Id, ct);
        }
        catch (Exception ex)
        {
            if (draft is not null) db.Entry(draft).State = EntityState.Detached;
            history.DraftId = null;
            history.CompletedAt = DateTime.UtcNow;
            history.Status = ex is OperationCanceledException ? "Canceled" : "Failed";
            history.Error = ex is PlannerException pe ? pe.Status switch
            {
                429 => "ProviderRateLimit", 504 => "ProviderTimeout", 503 => "ProviderUnavailable", _ => "InvalidResult"
            } : "GenerationFailed";
            await db.SaveChangesAsync(CancellationToken.None);
            log.LogWarning("AI generation {HistoryId} ended with {ErrorCode}", history.Id, history.Error);
            throw;
        }
        return await BuildPreviewAsync(owner, draft, doc, ct);
    }

    private async Task PersistPlanningDraftAsync(string owner, Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planning:" + owner, ct);
        var now = DateTime.UtcNow;
        var updated = await db.PlanningConversations.Where(x => x.UserId == owner && x.DraftId == id &&
                x.Status == PlanningStatus.Generating)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, PlanningStatus.Preview)
                .SetProperty(x => x.GenerationStartedAt, (DateTime?)null).SetProperty(x => x.UpdatedAt, now)
                .SetProperty(x => x.Revision, x => x.Revision + 1), ct);
        if (updated == 0) throw new PlannerException("Phiên tạo lịch này đã hết hạn.", 409);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<DraftPreview> RegenerateAsync(string owner, Guid id, int? index, CancellationToken ct)
    {
        var draft = await FindAsync(owner, id, ct);
        var current = AiDocuments.Parse(draft.Json);
        current = ResolveCategoryTypes(current, await schedules.CategoriesAsync(owner, ct));
        var savedPrompt = await db.AiHistory.AsNoTracking().Where(x => x.UserId == owner && x.DraftId == id && !x.Hidden)
            .Select(x => x.Prompt).FirstOrDefaultAsync(ct);
        if (index.HasValue && (index.Value < 0 || index.Value >= current.ScheduleItems.Length))
            throw new PlannerException("Không tìm thấy ca cần tạo lại.", 404);
        var prompt = index.HasValue
            ? "Tạo lại đúng một ca học tại khung giờ được cung cấp trong slot. Giữ nguyên loại, danh mục, giờ bắt đầu và kết thúc. Bổ sung lý thuyết, ví dụ và checklist."
            : savedPrompt ?? $"Lập lại lịch ngày {current.Date:dd/MM/yyyy}. {current.Title}. {current.Summary}";
        return await GenerateAsync(owner, current.TimeZone,
            new GenerateInput { Date = current.Date, Prompt = prompt[..Math.Min(prompt.Length, 6000)] }, ct, current, index);
    }

    private static IEnumerable<string> ConstraintWarnings(AiDocument doc, GenerateInput input, string zone)
    {
        foreach (System.Text.RegularExpressions.Match match in ExpectedStudy().Matches(input.Prompt))
        {
            var subject = match.Groups["name"].Value;
            if (subject.Equals("C#", StringComparison.OrdinalIgnoreCase)) subject = ".NET";
            var number = int.Parse(match.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture);
            var minutes = match.Groups["unit"].Value.Equals("phút", StringComparison.OrdinalIgnoreCase) ? number : 60 * number;
            var actual = doc.ScheduleItems.Where(x => x.Type == "Study" &&
                (x.Category.Equals(subject, StringComparison.OrdinalIgnoreCase)
                    || x.Category.Contains(subject, StringComparison.OrdinalIgnoreCase)))
                .Sum(x => x.DurationMinutes);
            if (actual != minutes) yield return $"{subject}: yêu cầu {minutes} phút, bản nháp có {actual} phút.";
        }
        var routines = new (TimeOnly? At, string Name)[] { (input.Breakfast, "Ăn sáng"), (input.Lunch, "Ăn trưa"),
            (input.Dinner, "Ăn tối"), (input.Nap, "Nghỉ trưa") };
        foreach (var (at, name) in routines)
        {
            if (at is not TimeOnly time) continue;
            var local = doc.Date.ToDateTime(time);
            var utc = PlannerTime.ToUtc(local, zone);
            var match = doc.ScheduleItems.Any(item => AiDocuments.ReadTime(item.StartAt).UtcDateTime <= utc &&
                AiDocuments.ReadTime(item.EndAt).UtcDateTime > utc &&
                (item.Title.Contains(name, StringComparison.OrdinalIgnoreCase)
                    || (name == "Nghỉ trưa" ? item.Type is "Sleep" or "Rest" : item.Type == "Personal")));
            if (!match) yield return $"Chưa có mục phù hợp với {name.ToLowerInvariant()} lúc {time:HH\\:mm}.";
        }
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"(?<name>IELTS|SQL|\.NET|OOP|C#)\s+(?:trong\s+)?(?<n>\d{1,4})\s*(?<unit>phút|giờ|tiếng)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex ExpectedStudy();

    public async Task<DraftPreview> ImportAsync(string owner, string json, CancellationToken ct)
    {
        var doc = AiDocuments.Parse(json);
        var row = CreateDraft(owner, doc, "Import");
        await db.SaveChangesAsync(ct);
        return await BuildPreviewAsync(owner, row, doc, ct);
    }

    public async Task<DraftPreview> SampleAsync(string owner, string zone, CancellationToken ct)
    {
        var doc = SampleSchedule.Build(SampleSchedule.Day, zone);
        AiDocuments.Validate(doc);
        var row = CreateDraft(owner, doc, "Sample");
        await db.SaveChangesAsync(ct);
        return await BuildPreviewAsync(owner, row, doc, ct);
    }

    public async Task<DraftPreview> PreviewAsync(string owner, Guid id, CancellationToken ct)
    {
        var draft = await FindAsync(owner, id, ct);
        return await BuildPreviewAsync(owner, draft, AiDocuments.Parse(draft.Json), ct);
    }

    public async Task<DraftPreview> UpdateAsync(string owner, Guid id, string json, CancellationToken ct)
    {
        var doc = AiDocuments.Parse(json);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var draft = await FindAsync(owner, id, ct);
        if (draft.ConfirmedAt.HasValue) throw new PlannerException("Bản nháp đã được xác nhận.", 409);
        draft.Json = JsonSerializer.Serialize(doc, AiDocuments.Json);
        draft.Day = doc.Date;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await BuildPreviewAsync(owner, draft, doc, ct);
    }

    public async Task<Confirmation> ConfirmAsync(string owner, Guid id, string mode, CancellationToken ct)
    {
        if (mode is not ("merge" or "skip" or "replace")) throw new PlannerException("Chế độ lưu không hợp lệ.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        await db.LockAsync("planning:" + owner, ct);
        var draft = await FindAsync(owner, id, ct);
        if (draft.ConfirmedAt.HasValue) return new(draft.Day, draft.SavedCount, true);
        var doc = AiDocuments.Parse(draft.Json);
        if (AiDocuments.Overlaps(doc).Length != 0)
            throw new PlannerException("Cần sửa các công việc bị trùng giờ trong bản nháp.", 409);
        var overlaps = await ExistingAsync(owner, doc, ct);
        var range = PlannerTime.Day(doc.Date, doc.TimeZone);
        var replaceIds = mode == "replace" ? overlaps.Where(x => x.StartsAt >= range.Start && x.StartsAt < range.End)
            .Select(x => x.Id).ToArray() : [];
        if (mode == "replace")
        {
            await db.ScheduleItems.Where(x => x.UserId == owner && replaceIds.Contains(x.Id))
                .ExecuteUpdateAsync(x => x.SetProperty(y => y.IsDeleted, true), ct);
            await db.GoalScheduleItems.Where(x => replaceIds.Contains(x.ScheduleItemId)).ExecuteDeleteAsync(ct);
        }
        var categories = await schedules.CategoriesAsync(owner, ct);
        var resolved = ResolveCategoryTypes(doc, categories);
        var byName = categories.ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);
        var active = overlaps.Where(x => !replaceIds.Contains(x.Id) && x.State != TaskState.Skipped).ToArray();
        var newItems = new List<ScheduleItem>();
        foreach (var item in resolved.ScheduleItems)
        {
            var start = AiDocuments.ReadTime(item.StartAt).UtcDateTime;
            var end = AiDocuments.ReadTime(item.EndAt).UtcDateTime;
            if (active.Any(x => x.Title.Equals(item.Title.Trim(), StringComparison.OrdinalIgnoreCase) && x.StartsAt == start && x.EndsAt == end))
                continue;
            if (active.Any(x => x.StartsAt < end && x.EndsAt > start))
            {
                if (mode == "skip") continue;
                throw new PlannerException($"«{item.Title}» trùng lịch đã có. Chọn bỏ qua mục trùng hoặc chỉnh giờ.", 409);
            }
            var name = item.Category.Trim();
            var kind = AiDocuments.Kind(item.Type);
            if (!byName.TryGetValue(name, out var category))
            {
                category = new Category { UserId = owner, Name = name, Kind = kind };
                db.Categories.Add(category);
                byName.Add(name, category);
            }
            newItems.Add(Map(owner, category, item, start, end));
        }
        db.ScheduleItems.AddRange(newItems);
        if (!ReferenceEquals(resolved, doc)) draft.Json = JsonSerializer.Serialize(resolved, AiDocuments.Json);
        draft.ConfirmedAt = DateTime.UtcNow;
        draft.SavedCount = newItems.Count;
        var confirmedAt = draft.ConfirmedAt.Value;
        await db.PlanningConversations.Where(x => x.UserId == owner && x.DraftId == id && x.Status == PlanningStatus.Preview)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, PlanningStatus.Completed)
                .SetProperty(x => x.UpdatedAt, confirmedAt).SetProperty(x => x.Revision, x => x.Revision + 1), ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(doc.Date, newItems.Count, false);
    }

    public async Task DeleteDraftAsync(string owner, Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        await db.LockAsync("planning:" + owner, ct);
        var count = await db.AiDrafts.Where(x => x.UserId == owner && x.Id == id).ExecuteDeleteAsync(ct);
        if (count == 0) throw PlannerSchedules.Missing();
        await db.AiHistory.Where(x => x.UserId == owner && x.DraftId == id)
            .ExecuteUpdateAsync(x => x.SetProperty(y => y.DraftId, (Guid?)null), ct);
        var now = DateTime.UtcNow;
        await db.PlanningConversations.Where(x => x.UserId == owner && x.DraftId == id && x.Status == PlanningStatus.Preview)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, PlanningStatus.ReadyToGenerate)
                .SetProperty(x => x.DraftId, (Guid?)null).SetProperty(x => x.UpdatedAt, now)
                .SetProperty(x => x.Revision, x => x.Revision + 1), ct);
        await tx.CommitAsync(ct);
    }

    public Task<List<AiHistory>> HistoryAsync(string owner, int page, CancellationToken ct) =>
        db.AiHistory.AsNoTracking().Where(x => x.UserId == owner && !x.Hidden)
            .OrderByDescending(x => x.CreatedAt).Skip((Math.Clamp(page, 1, 1000) - 1) * 20).Take(20).ToListAsync(ct);

    public Task<List<DraftListEntry>> RecentDraftsAsync(string owner, CancellationToken ct) =>
        db.AiDrafts.AsNoTracking().Where(x => x.UserId == owner && x.ConfirmedAt == null)
            .OrderByDescending(x => x.CreatedAt).Take(12)
            .Select(x => new DraftListEntry(x.Id, x.Day, x.Source)).ToListAsync(ct);

    public Task<AiQuota> QuotaAsync(string owner, string zone, CancellationToken ct) =>
        CountQuotaAsync(owner, PlannerTime.Day(PlannerTime.Today(zone), zone), ct);

    private async Task<AiQuota> CountQuotaAsync(string owner, (DateTime Start, DateTime End) day, CancellationToken ct)
    {
        var limit = await db.SystemOptions.Where(x => x.Id == 1).Select(x => x.DailyAiLimit).SingleOrDefaultAsync(ct)
            ?? config.Value.MaxRequestsPerUserPerDay;
        var count = await db.AiHistory.CountAsync(x => x.UserId == owner && x.CreatedAt >= day.Start && x.CreatedAt < day.End, ct);
        return new(count, limit);
    }

    public Task<int> DeleteHistoryAsync(string owner, long id, CancellationToken ct) =>
        db.AiHistory.Where(x => x.UserId == owner && x.Id == id && !x.Hidden)
            .ExecuteUpdateAsync(x => x.SetProperty(y => y.Prompt, "").SetProperty(y => y.Hidden, true)
                .SetProperty(y => y.DraftId, (Guid?)null), ct);

    public async Task<AiDocument> ExportAsync(string owner, DateOnly day, string zone, CancellationToken ct)
    {
        var range = PlannerTime.Day(day, zone);
        var items = await schedules.Query(owner).AsNoTrackingWithIdentityResolution()
            .Include(x => x.Checklist).Include(x => x.Study).Include(x => x.Resources).AsSplitQuery()
            .Where(x => x.StartsAt >= range.Start && x.StartsAt < range.End).OrderBy(x => x.StartsAt).ToListAsync(ct);
        string Time(DateTime utc) => TimeZoneInfo.ConvertTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)),
            PlannerTime.Zone(zone)).ToString("yyyy-MM-dd'T'HH:mm:sszzz");
        return new AiDocument("1.0", day, zone, $"Lịch {day:dd/MM/yyyy}", "", [],
            items.Select(x => new AiItem(x.Title, x.Category.Name, x.Category.Kind.ToString(), Time(x.StartsAt), Time(x.EndsAt),
                x.PlannedMinutes, x.Priority switch { Priority.Normal => "Medium", Priority.Critical => "Urgent", _ => x.Priority.ToString() },
                x.Description, string.IsNullOrWhiteSpace(x.Study?.Objective) ? [] : PlannerSchedules.Split(x.Study!.Objective, 500),
                x.Checklist.Where(c => c.Kind == ChecklistKind.Topic).Select(c => new AiTopic(c.Text, c.PlannedMinutes ?? 1,
                    c.Theory, c.Example, c.CodeLanguage, c.Code, c.Children.Where(y => y.Kind == ChecklistKind.Exercise).Select(y => y.Text).ToArray(),
                    c.Children.Where(y => y.Kind == ChecklistKind.Knowledge).Select(y => y.Text).ToArray())).ToArray(),
                x.Checklist.Where(c => c.ParentId == null && c.Kind == ChecklistKind.Task).Select(c => c.Text).ToArray(),
                x.Resources.Where(r => !r.IsFile).Select(r => r.Location).ToArray(), x.Notes)).ToArray());
    }

    private AiDraft CreateDraft(string owner, AiDocument doc, string source, Guid? id = null)
    {
        var row = new AiDraft { Id = id ?? Guid.NewGuid(), UserId = owner, Day = doc.Date, Source = source,
            Json = JsonSerializer.Serialize(doc, AiDocuments.Json) };
        db.AiDrafts.Add(row);
        return row;
    }

    private async Task<AiDraft> FindAsync(string owner, Guid id, CancellationToken ct) =>
        await db.AiDrafts.SingleOrDefaultAsync(x => x.UserId == owner && x.Id == id, ct) ?? throw PlannerSchedules.Missing();

    private async Task<DraftPreview> BuildPreviewAsync(string owner, AiDraft row, AiDocument doc, CancellationToken ct)
    {
        if (!row.ConfirmedAt.HasValue)
            doc = ResolveCategoryTypes(doc, await schedules.CategoriesAsync(owner, ct));
        var existing = row.ConfirmedAt.HasValue ? [] : await ExistingAsync(owner, doc, ct);
        var conflicts = AiDocuments.Overlaps(doc).Concat(doc.ScheduleItems.SelectMany(a => existing.Where(b =>
            b.State != TaskState.Skipped && b.StartsAt < AiDocuments.ReadTime(a.EndAt).UtcDateTime &&
            b.EndsAt > AiDocuments.ReadTime(a.StartAt).UtcDateTime).Select(b => $"{a.Title} ↔ {b.Title} (lịch đã có)"))).Take(60).ToArray();
        return new(row.Id, doc, row.Source, conflicts, doc.ScheduleItems.GroupBy(x => x.Type)
            .ToDictionary(x => x.Key, x => x.Sum(y => y.DurationMinutes)), row.ConfirmedAt.HasValue, row.SavedCount);
    }

    private static AiDocument ResolveCategoryTypes(AiDocument doc, IReadOnlyList<Category> categories)
    {
        var types = categories.ToDictionary(category => category.Name, category => category.Kind.ToString(),
            StringComparer.OrdinalIgnoreCase);
        var adjusted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = doc.ScheduleItems.Select(item =>
        {
            var name = item.Category.Trim();
            if (types.TryAdd(name, item.Type) || types[name] == item.Type) return item;
            adjusted.Add(name);
            return item with { Type = types[name] };
        }).ToArray();
        if (adjusted.Count == 0) return doc;
        var warnings = adjusted.Select(name => $"«{name}» dùng loại của danh mục cùng tên khi lưu.")
            .Concat(doc.Warnings).Distinct().Take(30).ToArray();
        return doc with { ScheduleItems = items, Warnings = warnings };
    }

    private async Task<List<ScheduleItem>> ExistingAsync(string owner, AiDocument doc, CancellationToken ct)
    {
        var range = PlannerTime.Day(doc.Date, doc.TimeZone);
        var end = doc.ScheduleItems.Max(x => AiDocuments.ReadTime(x.EndAt).UtcDateTime);
        return await schedules.RangeAsync(owner, range.Start, end > range.End ? end : range.End, ct);
    }

    private static ScheduleItem Map(string userId, Category category, AiItem item, DateTime start, DateTime end)
    {
        var result = new ScheduleItem
        {
            UserId = userId, Category = category, Title = item.Title.Trim(), StartsAt = start, EndsAt = end,
            Description = item.Description, Notes = item.Notes, Priority = AiDocuments.PriorityValue(item.Priority),
            Study = category.Kind == CategoryKind.Study ? new StudySession { Objective = string.Join("\n", item.Objectives) } : null,
            Resources = item.Resources.Select(x => new LearningResource { Location = x, Name = new Uri(x).Host }).ToList()
        };
        result.Checklist.AddRange(item.Checklist.Select((x, i) => new ChecklistItem { Text = x, Position = i }));
        foreach (var topic in item.Topics)
        {
            var parent = new ChecklistItem { Text = topic.Title, Kind = ChecklistKind.Topic, PlannedMinutes = topic.DurationMinutes,
                Theory = topic.Theory, Example = topic.Example, CodeLanguage = topic.CodeLanguage ?? "", Code = topic.CodeSample ?? "",
                Position = result.Checklist.Count };
            parent.Children = topic.Exercises.Select(x => new ChecklistItem { Text = x, Kind = ChecklistKind.Exercise })
                .Concat(topic.Checklist.Select(x => new ChecklistItem { Text = x, Kind = ChecklistKind.Knowledge })).ToList();
            result.Checklist.Add(parent);
            result.Checklist.AddRange(parent.Children);
        }
        return result;
    }
}
