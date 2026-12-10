using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using PersonalPlanner.Domain.Entities;

namespace PersonalPlanner.Application.Models;

public sealed record AiDocument(string SchemaVersion, DateOnly Date, string TimeZone, string Title, string Summary,
    string[] Warnings, AiItem[] ScheduleItems);
public sealed record AiItem(string Title, string Category, string Type, string StartAt, string EndAt, int DurationMinutes,
    string Priority, string Description, string[] Objectives, AiTopic[] Topics, string[] Checklist, string[] Resources, string Notes);
public sealed record AiTopic(string Title, int DurationMinutes, string Theory, string Example, string? CodeLanguage,
    string? CodeSample, string[] Exercises, string[] Checklist);
public sealed class GenerateInput
{
    [Required, StringLength(6000, MinimumLength = 10)] public string Prompt { get; set; } = "";
    [Required] public DateOnly? Date { get; set; }
    public TimeOnly? Wake { get; set; }
    public TimeOnly? Sleep { get; set; }
    public TimeOnly? Breakfast { get; set; }
    public TimeOnly? Lunch { get; set; }
    public TimeOnly? Dinner { get; set; }
    public TimeOnly? Nap { get; set; }
    [Range(0, 120)] public int? BreakMinutes { get; set; }
    [StringLength(500)] public string? Goals { get; set; }
    [StringLength(200)] public string? Subjects { get; set; }
    [StringLength(80)] public string? Detail { get; set; }
    public bool IncludeExisting { get; set; }
}

public sealed record AiProjectDay(int Minutes, string Category, CategoryKind Kind);
public sealed record AiProviderRequest(GenerateInput Input, string TimeZone, string Context, AiItem? Anchor = null,
    AiProjectDay? ProjectDay = null, string? ModelOverride = null, int? TokenLimit = null);
public sealed record AiProviderResult(string Json, int? InputTokens = null, int? OutputTokens = null,
    string? Provider = null, string? Model = null);
public interface IAiProvider
{
    string Name { get; }
    string Model { get; }
    Task<AiProviderResult> GenerateAsync(AiProviderRequest request, CancellationToken token);
}

public static partial class AiDocuments
{
    public const int MaxBytes = 250_000;
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, MaxDepth = 16, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    public const string Instructions = """
        Tạo lịch học, làm việc và sinh hoạt thực tế bằng tiếng Việt theo ngày, múi giờ và quy tắc được giao.
        Không xếp chồng các công việc. Chia ca học thành chủ đề, bài tập và checklist. Tuân theo tổng phút
        yêu cầu, giờ ăn, nghỉ và ngủ nếu khả thi. Báo cảnh báo khi các ràng buộc xung đột.
        Dùng các loại Study, Work, Rest, Sleep, Personal và ưu tiên Low, Medium, High, Urgent.
        Trường resources chỉ chứa URL tuyệt đối bắt đầu bằng https:// hoặc http://, mỗi URL là một chuỗi riêng.
        Dùng resources: [] nếu chưa có URL chính xác. Đưa tên hoặc gợi ý tài liệu vào notes.
        Không bịa URL, không chạy lệnh và không đưa HTML vào dữ liệu. Dùng ISO 8601 kèm UTC offset.
        Với một ca qua nửa đêm, ngày bắt đầu vẫn là ngày kế hoạch và ngày kết thúc là ngày liền sau.
        Chỉ xuất một đối tượng JSON đúng schema.
        """;

    public static AiDocument Parse(string json)
    {
        var doc = Deserialize(json);
        Validate(doc);
        return doc;
    }

    public static AiDocument ParseGenerated(string json)
    {
        var doc = Deserialize(json);
        var removed = false;
        if (doc.ScheduleItems is { Length: > 0 and <= 100 } items)
        {
            for (var i = 0; i < items.Length; i++)
            {
                if (items[i] is not { Resources: { } resources } item) continue;
                var links = resources.Where(link => link is { Length: <= 2048 } && IsWebUrl(link)
                    && !DangerousHtml().IsMatch(link)).ToArray();
                if (links.Length == resources.Length) continue;
                items[i] = item with { Resources = links };
                removed = true;
            }
        }

        Validate(doc);
        return removed ? doc with { Warnings = doc.Warnings
            .Prepend("Đã bỏ qua tài liệu do AI đề xuất có liên kết HTTP(S) không hợp lệ.").Distinct().Take(30).ToArray() } : doc;
    }

    private static AiDocument Deserialize(string json)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxBytes)
            throw new PlannerException("JSON vượt quá 250 KB.");
        try { return JsonSerializer.Deserialize<AiDocument>(json, Json) ?? throw new JsonException(); }
        catch (JsonException e) { throw new PlannerException($"JSON sai cấu trúc tại {e.Path ?? "$"}."); }
    }

    public static void Validate(AiDocument doc)
    {
        if (doc.SchemaVersion != "1.0" || doc.Date.Year is < 2000 or > 2100 || doc.TimeZone is null)
            throw new PlannerException("schemaVersion, date hoặc timeZone không hợp lệ.");
        TimeZoneInfo zone;
        try { zone = PlannerTime.Zone(doc.TimeZone); }
        catch (TimeZoneNotFoundException) { throw new PlannerException("Múi giờ không hợp lệ."); }
        Text(doc.Title, 200, true);
        Text(doc.Summary, 4000);
        TextList(doc.Warnings, 30, 500);
        if (doc.ScheduleItems is null or { Length: 0 or > 100 })
            throw new PlannerException("Bản nháp cần từ 1 đến 100 công việc.");
        foreach (var item in doc.ScheduleItems)
        {
            if (item is null) throw new PlannerException("Công việc không được để trống.");
            Text(item.Title, 200, true);
            Text(item.Category, 80, true);
            _ = Kind(item.Type);
            _ = PriorityValue(item.Priority);
            var start = ReadTime(item.StartAt);
            var end = ReadTime(item.EndAt);
            var startLocal = TimeZoneInfo.ConvertTime(start, zone);
            var endLocal = TimeZoneInfo.ConvertTime(end, zone);
            if (start.Offset != startLocal.Offset || end.Offset != endLocal.Offset
                || DateOnly.FromDateTime(startLocal.DateTime) != doc.Date
                || DateOnly.FromDateTime(endLocal.DateTime) > doc.Date.AddDays(1)
                || end <= start || end - start > TimeSpan.FromHours(24)
                || item.DurationMinutes != (end - start).TotalMinutes)
                throw new PlannerException($"Thời gian hoặc thời lượng không hợp lệ cho «{item.Title}».");
            Text(item.Description, 4000);
            Text(item.Notes, 4000);
            TextList(item.Objectives, 30, 500);
            TextList(item.Checklist, 30, 500);
            TextList(item.Resources, 30, 2048);
            if (item.Resources.Any(x => !IsWebUrl(x)))
                throw new PlannerException($"Tài liệu của «{item.Title}» phải là URL HTTP(S).");
            if (item.Topics is null or { Length: > 30 })
                throw new PlannerException($"Danh sách chủ đề của «{item.Title}» không hợp lệ.");
            var topicMinutes = 0;
            foreach (var topic in item.Topics)
            {
                if (topic is null || topic.DurationMinutes is < 1 or > 1440)
                    throw new PlannerException($"Thời lượng chủ đề của «{item.Title}» không hợp lệ.");
                topicMinutes += topic.DurationMinutes;
                Text(topic.Title, 500, true);
                Text(topic.Theory, 12000);
                Text(topic.Example, 6000);
                if (topic.CodeLanguage is { Length: > 24 } || topic.CodeSample is { Length: > 12000 })
                    throw new PlannerException("Đoạn mã quá dài.");
                TextList(topic.Exercises, 20, 500);
                TextList(topic.Checklist, 20, 500);
            }
            if (topicMinutes > item.DurationMinutes)
                throw new PlannerException($"Tổng thời lượng chủ đề vượt quá ca «{item.Title}».");
        }
    }

    public static string[] Overlaps(AiDocument document)
    {
        var items = document.ScheduleItems.OrderBy(x => ReadTime(x.StartAt)).ToArray();
        return items.SelectMany((item, i) => items.Take(i).Where(other => ReadTime(other.EndAt) > ReadTime(item.StartAt))
            .Select(other => $"{other.Title} ↔ {item.Title}")).Take(50).ToArray();
    }

    public static DateTimeOffset ReadTime(string? value)
    {
        if (value is null || !ExplicitTime().IsMatch(value) ||
            !DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var result))
            throw new PlannerException("Thời điểm cần theo ISO 8601 và có UTC offset.");
        return result;
    }

    public static CategoryKind Kind(string? value) => value switch
    {
        "Study" => CategoryKind.Study, "Work" => CategoryKind.Work, "Rest" => CategoryKind.Rest,
        "Sleep" => CategoryKind.Sleep, "Personal" => CategoryKind.Personal, _ => throw new PlannerException("Loại công việc không hợp lệ.")
    };
    public static Priority PriorityValue(string? value) => value switch
    {
        "Low" => Priority.Low, "Medium" => Priority.Normal, "High" => Priority.High, "Urgent" => Priority.Critical,
        _ => throw new PlannerException("Mức ưu tiên không hợp lệ.")
    };
    public static bool IsWebUrl(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme is "https" or "http" && string.IsNullOrEmpty(uri.UserInfo) && !string.IsNullOrWhiteSpace(uri.Host);

    private static void Text(string? value, int max, bool required = false)
    {
        if (value is null || value.Length > max || (required && string.IsNullOrWhiteSpace(value)))
            throw new PlannerException("Một trường văn bản bị thiếu, trống hoặc quá dài.");
        if (DangerousHtml().IsMatch(value))
            throw new PlannerException("Dữ liệu văn bản chứa HTML có khả năng thực thi.");
    }

    private static void TextList(string[]? values, int count, int width)
    {
        if (values is null || values.Length > count) throw new PlannerException("Danh sách bị thiếu hoặc quá dài.");
        foreach (var value in values) Text(value, width, true);
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?(?:Z|[+-]\d{2}:\d{2})$")]
    private static partial Regex ExplicitTime();
    [GeneratedRegex(@"<\s*/?\s*(script|iframe|object|embed|style|svg|img|form)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DangerousHtml();
}
