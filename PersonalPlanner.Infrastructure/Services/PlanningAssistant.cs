using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Application.Services;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;
using static PersonalPlanner.Application.Services.PlanningQuestions;

namespace PersonalPlanner.Infrastructure.Services;

public sealed record PlanningDraftIntent(Guid Id, Func<AiDocument, AiDocument> Review);

public sealed class PlanningAssistant(PlannerDb db, AiSchedules ai, PlanningContext context, TimeProvider clock)
{
    private static readonly TimeSpan GenerationLease = TimeSpan.FromMinutes(4);
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<PlanningView> ReadAsync(string owner, string zone, CancellationToken ct)
    {
        var row = await db.PlanningConversations.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == owner, ct) ?? new();
        Recover(row);
        return await ViewAsync(owner, zone, row, ct);
    }

    public async Task<PlanningView> ChangeAsync(string owner, string zone, PlanningCommand command, CancellationToken ct)
    {
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.LockAsync("planning:" + owner, ct);
            var row = await LoadAsync(owner, ct) ?? new PlanningConversation { UserId = owner };
            MatchRevision(row, command.Revision);
            Recover(row);
            if (row.Status == PlanningStatus.Generating)
                throw new PlannerException("Đang tạo bản nháp. Hãy đợi kết quả hoặc tải lại trang.", 409);
            var data = Deserialize(row);
            switch (command.Action)
            {
                case "restart":
                    data.Clear();
                    row.DraftId = null;
                    SetQuestion(row, "date");
                    break;
                case "cancel":
                    if (row.Status is PlanningStatus.Completed or PlanningStatus.Preview)
                        throw new PlannerException("Hãy mở bản nháp để quản lý lịch đã tạo.", 409);
                    row.Status = PlanningStatus.Cancelled;
                    row.CurrentStep = null;
                    break;
                case "reuse":
                    EnsureEditable(row);
                    var day = Day(data) ?? throw new PlannerException("Chọn ngày trước khi dùng lại lịch.");
                    data = await context.ReuseAsync(owner, day, zone, ct);
                    SetReview(row);
                    break;
                case "go":
                    EnsureEditable(row);
                    var target = Find(command.Step);
                    var steps = Active(data);
                    var currentIndex = steps.FindIndex(q => q.Key == row.CurrentStep);
                    var targetIndex = steps.FindIndex(q => q.Key == target.Key);
                    if (targetIndex < 0 || row.Status != PlanningStatus.ReadyToGenerate &&
                        !data.ContainsKey(target.Key) && targetIndex != currentIndex - 1)
                        throw new PlannerException("Câu hỏi này chưa sẵn sàng để chỉnh.", 409);
                    SetQuestion(row, target.Key);
                    break;
                case "review":
                    EnsureEditable(row);
                    if (!CanReview(data)) throw new PlannerException("Hãy chọn ngày và hoạt động trước.");
                    SetReview(row);
                    break;
                case "answer":
                case "skip":
                    EnsureEditable(row);
                    var question = Find(row.CurrentStep ?? "date");
                    if (question.Key != command.Step || row.Status == PlanningStatus.ReadyToGenerate)
                        throw new PlannerException("Câu hỏi hiện tại đã thay đổi. Hãy tải lại phiên.", 409);
                    if (command.Action == "skip" && question.Required)
                        throw new PlannerException("Hãy trả lời câu hỏi này để tiếp tục.");
                    data[question.Key] = command.Action == "skip" ? JsonSerializer.SerializeToElement<object?>(null)
                        : Normalize(question, command.Values);
                    if (question.Key == "date" && !data.ContainsKey("activities") && Day(data) is DateOnly selectedDay)
                    {
                        var profile = await context.DailyAsync(owner, selectedDay, zone, ct);
                        if (profile.Activities.Length > 0)
                        {
                            data["activities"] = JsonSerializer.SerializeToElement(new { selected = profile.Activities });
                            if (profile.Preferences is { } prefs && !data.ContainsKey("hours"))
                                data["hours"] = JsonSerializer.SerializeToElement(new { wake = prefs.Wake?.ToString("HH:mm"), sleep = prefs.Sleep?.ToString("HH:mm") });
                        }
                    }
                    if (question.Key == "hours")
                    {
                        var hours = data["hours"];
                        if (hours.Time("wake") >= hours.Time("sleep"))
                            throw new PlannerException("Giờ đi ngủ cần sau giờ thức dậy trong ngày lập lịch.", field: "sleep");
                    }
                    var next = Active(data).FirstOrDefault(q => !data.ContainsKey(q.Key));
                    if (next is null) SetReview(row); else SetQuestion(row, next.Key);
                    break;
                default:
                    throw new PlannerException("Thao tác hội thoại không hợp lệ.");
            }
            row.AnswersJson = JsonSerializer.Serialize(data, AiDocuments.Json);
            row.UpdatedAt = Now;
            if (row.Revision == 0) db.PlanningConversations.Add(row);
            row.Revision++;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        return await ReadAsync(owner, zone, ct);
    }

    public async Task<PlanningView> GenerateAsync(string owner, string zone, int revision, CancellationToken ct)
    {
        GenerateInput request;
        Dictionary<string, JsonElement> data;
        CategoryKind[]? projectKinds = null;
        var intent = Guid.NewGuid();

        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.LockAsync("planning:" + owner, ct);
            var row = await LoadAsync(owner, ct) ?? throw new PlannerException("Chưa bắt đầu phiên lập lịch.");
            MatchRevision(row, revision);
            Recover(row);
            if (row.Status != PlanningStatus.ReadyToGenerate)
                throw new PlannerException("Bạn cần xem lại yêu cầu trước khi tạo lịch.", 409);
            data = Deserialize(row);
            var day = Day(data) ?? throw new PlannerException("Chọn ngày trước khi tạo lịch.");
            var busy = Values(data, "fixed").Flag("existing") ? await context.BusyAsync(owner, day, zone, ct) : [];
            var issues = PlanningRules.Check(data, busy);
            if (issues.Count > 0) throw new PlannerException(issues[0].Message);
            var suggestions = Values(data, "preferences").Flag("personalize") ? await context.SuggestionsAsync(owner, day, zone, ct) : [];
            request = PlanningRules.BuildRequest(data, suggestions);
            var selected = Values(data, "activities").Get("selected").EnumerateArray().Select(x => x.GetString()).ToHashSet();
            var candidates = new[] { CategoryKind.Study, CategoryKind.Work, CategoryKind.Personal }
                .Where(kind => selected.Contains("auto") || selected.Contains(kind.ToString().ToLowerInvariant())).ToArray();
            if (await db.Projects.AnyAsync(p => p.UserId == owner && p.Status == ProjectStatus.Active &&
                p.Start <= day && candidates.Contains(p.Category.Kind) && p.Tasks.Any(t => !t.Completed), ct))
                projectKinds = candidates;
            row.Status = PlanningStatus.Generating;
            row.GenerationStartedAt = Now;
            row.DraftId = intent;
            row.UpdatedAt = Now;
            row.Revision++;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            db.Entry(row).State = EntityState.Detached;
        }

        try
        {
            if (projectKinds is not null)
            {
                var day = request.Date!.Value;
                var reserved = PlanningRules.Fixed(data).Select(block => (
                    PlannerTime.ToUtc(day.ToDateTime(block.Start), zone),
                    PlannerTime.ToUtc(day.ToDateTime(block.End), zone))).ToList();
                foreach (var (time, duration) in new[] { (request.Breakfast, 30), (request.Lunch, 45),
                    (request.Dinner, 45), (request.Nap, 30) })
                {
                    if (time is not TimeOnly at) continue;
                    var starts = PlannerTime.ToUtc(day.ToDateTime(at), zone);
                    reserved.Add((starts, starts.AddMinutes(duration)));
                }
                await ai.PlanProjectsAsync(owner, zone, day, ct, intent, request.Wake, request.Sleep,
                    request.BreakMinutes, reserved, kinds: projectKinds);
            }
            else await ai.GenerateAsync(owner, zone, request, ct, planning: new(intent, doc => PlanningRules.ReviewDraft(doc, data)));
        }
        catch
        {
            await ResetGenerationAsync(owner, intent);
            throw;
        }
        return await ReadAsync(owner, zone, ct);
    }

    private Task ResetGenerationAsync(string owner, Guid intent)
    {
        var now = Now;
        return db.PlanningConversations.Where(x => x.UserId == owner && x.DraftId == intent && x.Status == PlanningStatus.Generating)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, PlanningStatus.ReadyToGenerate)
                .SetProperty(x => x.DraftId, (Guid?)null).SetProperty(x => x.GenerationStartedAt, (DateTime?)null)
                .SetProperty(x => x.UpdatedAt, now).SetProperty(x => x.Revision, x => x.Revision + 1), CancellationToken.None);
    }

    private async Task<PlanningView> ViewAsync(string owner, string zone, PlanningConversation row, CancellationToken ct)
    {
        var data = Deserialize(row);
        var day = Day(data);
        var today = PlannerTime.Today(zone);
        var displayDay = day ?? today;
        var steps = Active(data);
        var question = row.Status is PlanningStatus.NotStarted or PlanningStatus.CollectingInformation
            ? Find(row.CurrentStep ?? "date") : null;
        var position = question is null ? steps.Count : steps.FindIndex(q => q.Key == question.Key) + 1;
        var suggestions = question?.Key is "study" or "goals" or "focus" or "preferences" ||
            row.Status == PlanningStatus.ReadyToGenerate && Values(data, "preferences").Flag("personalize")
            ? await context.SuggestionsAsync(owner, displayDay, zone, ct) : [];
        var showBusy = question?.Key == "fixed" ||
            row.Status == PlanningStatus.ReadyToGenerate && Values(data, "fixed").Flag("existing");
        var busy = day.HasValue && showBusy
            ? await context.BusyAsync(owner, displayDay, zone, ct) : [];
        var savedDay = row.Status == PlanningStatus.Completed && row.DraftId.HasValue
            ? await db.AiDrafts.Where(x => x.UserId == owner && x.Id == row.DraftId)
                .Select(x => (DateOnly?)x.Day).SingleOrDefaultAsync(ct) : null;

        JsonElement? values = null;
        if (question is not null && data.TryGetValue(question.Key, out var answer))
            values = answer;
        else if (question?.Key == "focus" && int.TryParse(suggestions.FirstOrDefault(x => x.Kind == "energy")?.Value, out var energy)
            && energy is >= 0 and <= 10)
            values = JsonSerializer.SerializeToElement(new { energy }, AiDocuments.Json);

        return new(row.Status.ToString(), row.Revision, displayDay, today, zone, question, position, steps.Count,
            question is not null && position > 1 ? steps[position - 2].Key : null,
            Summarize(data, row.Status == PlanningStatus.ReadyToGenerate),
            values, suggestions, busy, row.Status == PlanningStatus.ReadyToGenerate ? PlanningRules.Check(data, busy) : [],
            row.Status is PlanningStatus.Preview or PlanningStatus.Completed ? row.DraftId : null,
            savedDay, CanReview(data));
    }

    private Task<PlanningConversation?> LoadAsync(string owner, CancellationToken ct) =>
        db.PlanningConversations.SingleOrDefaultAsync(x => x.UserId == owner, ct);

    private void Recover(PlanningConversation row)
    {
        if (row.Status == PlanningStatus.Generating && row.GenerationStartedAt < Now - GenerationLease)
        {
            SetReview(row);
            row.DraftId = null;
            row.GenerationStartedAt = null;
        }
    }

    private static void MatchRevision(PlanningConversation row, int revision)
    {
        if (row.Revision != revision) throw new PlannerException("Phiên đã được cập nhật ở tab khác. Hãy tải lại.", 409);
    }

    private static bool CanReview(IReadOnlyDictionary<string, JsonElement> data) =>
        Day(data).HasValue && Values(data, "activities").Get("selected") is { ValueKind: JsonValueKind.Array } selected &&
        selected.GetArrayLength() > 0;

    private static Dictionary<string, JsonElement> Deserialize(PlanningConversation row) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(row.AnswersJson, AiDocuments.Json) ?? [];

    private static void EnsureEditable(PlanningConversation row)
    {
        if (row.Status is not (PlanningStatus.NotStarted or PlanningStatus.CollectingInformation or PlanningStatus.ReadyToGenerate))
            throw new PlannerException("Phiên này đã kết thúc hoặc có bản nháp. Hãy bắt đầu phiên mới.", 409);
    }

    private static void SetQuestion(PlanningConversation row, string key)
    {
        row.Status = PlanningStatus.CollectingInformation;
        row.CurrentStep = key;
    }

    private static void SetReview(PlanningConversation row)
    {
        row.Status = PlanningStatus.ReadyToGenerate;
        row.CurrentStep = null;
    }
}
