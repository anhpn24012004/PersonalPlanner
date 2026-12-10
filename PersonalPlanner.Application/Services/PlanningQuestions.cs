using System.Globalization;
using System.Text.Json;
using PersonalPlanner.Application.Models;

namespace PersonalPlanner.Application.Services;

public static class PlanningQuestions
{
    public const int MaxRows = 6;

    private static readonly PlanningChoice[] Activities =
        [new("study", "Học tập"), new("work", "Làm việc"), new("personal", "Sinh hoạt cá nhân"), new("auto", "AI tự cân đối")];
    private static readonly PlanningChoice[] Priorities =
        [new("Normal", "Bình thường"), new("High", "Cao"), new("Critical", "Khẩn cấp")];
    public static IReadOnlyList<PlanningQuestion> All { get; } =
    [
        new("date", "Ngày lập lịch", "Bạn muốn mình lên lịch cho ngày nào?",
            [new("day", "Ngày lập lịch", "date", Required: true)], true),
        new("hours", "Khung thời gian", "Bạn thường thức dậy và đi ngủ lúc mấy giờ?",
            [new("wake", "Thức dậy", "time"), new("sleep", "Đi ngủ", "time")]),
        new("fixed", "Lịch cố định", "Có khung giờ nào cần giữ trống cho lịch hẹn hoặc việc cố định?",
            [new("existing", "Giữ các khung giờ đã bận trong lịch của tôi", "checkbox")],
            RowsKey: "blocks", AddLabel: "Thêm lịch hẹn",
            RowFields: [new("title", "Tên lịch hẹn", "text", Max: 90, Required: true),
                new("start", "Bắt đầu", "time", Required: true), new("end", "Kết thúc", "time", Required: true)]),
        new("activities", "Hoạt động", "Bạn muốn dành thời gian cho những hoạt động nào?",
            [new("selected", "Hoạt động trong ngày", "multi", Options: Activities, Required: true)], true),
        new("goals", "Mục tiêu", "Cuối ngày, điều gì sẽ khiến bạn thấy hôm nay có kết quả?",
            [new("main", "Mục tiêu quan trọng nhất", "text", Max: 200),
             new("must", "Việc bắt buộc hoàn thành", "textarea", Max: 330),
             new("deadline", "Hạn hoàn thành trong ngày", "time"),
             new("priority", "Mức ưu tiên", "select", Options: Priorities)]),
        new("study", "Học tập", "Bạn muốn học môn nào và dành bao nhiêu thời gian cho mỗi môn?", [],
            RowsKey: "subjects", AddLabel: "Thêm môn học",
            RowFields: [new("name", "Môn học", "text", Max: 80, Required: true),
                new("minutes", "Thời lượng (phút)", "number", 5, 960),
                new("level", "Trình độ hiện tại", "text", Max: 80),
                new("topic", "Chủ đề muốn học", "textarea", Max: 180),
                new("known", "Kiến thức đã học", "textarea", Max: 130),
                new("unclear", "Kiến thức chưa hiểu", "textarea", Max: 130),
                new("sessions", "Số ca học", "number", 1, 8),
                new("practice", "Tỷ lệ thực hành (%)", "range", 0, 100),
                new("objective", "Mục tiêu cần đạt", "text", Max: 160)]),
        new("work", "Làm việc", "Có công việc cụ thể nào cần đưa vào lịch?", [],
            RowsKey: "tasks", AddLabel: "Thêm công việc",
            RowFields: [new("name", "Tên công việc", "text", Max: 100, Required: true),
                new("minutes", "Thời lượng (phút)", "number", 5, 960),
                new("deadline", "Hạn hoàn thành trong ngày", "time"),
                new("priority", "Mức ưu tiên", "select", Options: Priorities),
                new("result", "Kết quả cần hoàn thành", "textarea", Max: 180)]),
        new("meals", "Ăn uống và ngủ trưa", "Bạn muốn giữ giờ ăn hoặc ngủ trưa cố định không?",
            [new("breakfast", "Ăn sáng", "time"), new("lunch", "Ăn trưa", "time"),
             new("dinner", "Ăn tối", "time"), new("nap", "Ngủ trưa", "time")]),
        new("routine", "Sinh hoạt", "Bạn muốn dành bao nhiêu phút cho sinh hoạt và nghỉ giữa ca?",
            [new("exercise", "Tập thể dục", "number", 0, 180), new("shower", "Tắm rửa", "number", 0, 90),
             new("leisure", "Giải trí", "number", 0, 240), new("break", "Nghỉ giữa ca", "number", 0, 120),
             new("buffer", "Thời gian dự phòng", "number", 0, 240)]),
        new("focus", "Tập trung", "Bạn tập trung tốt nhất lúc nào và muốn một ngày với cường độ ra sao?",
            [new("best", "Khung giờ tập trung tốt", "select", Options: [new("morning","Buổi sáng"), new("afternoon","Buổi chiều"), new("evening","Buổi tối")]),
             new("energy", "Mức năng lượng (0–10)", "range", 0, 10),
             new("intensity", "Cường độ", "select", Options: [new("light","Nhẹ"), new("balanced","Cân bằng"), new("high","Cao")])]),
        new("preferences", "Tùy chỉnh", "Bạn muốn lịch chi tiết đến mức nào? Có lưu ý gì thêm không?",
            [new("detail", "Mức chi tiết", "select", Options: [new("basic","Tóm tắt"), new("detailed","Chi tiết theo ca")]),
             new("notes", "Yêu cầu bổ sung", "textarea", Max: 550),
             new("personalize", "Dùng đề xuất từ mục tiêu và tiến độ của tôi", "checkbox")])
    ];

    public static List<PlanningQuestion> Active(IReadOnlyDictionary<string, JsonElement> data)
    {
        var selected = Values(data, "activities").Get("selected");
        var choices = selected.ValueKind == JsonValueKind.Array ? selected.EnumerateArray().Select(x => x.GetString()).ToHashSet() : [];
        return All.Where(q => q.Key switch
        {
            "study" => choices.Contains("study"),
            "work" => choices.Contains("work"),
            _ => true
        }).ToList();
    }

    public static PlanningQuestion Find(string? key) =>
        All.SingleOrDefault(q => q.Key == key) ?? throw new PlannerException("Câu hỏi không hợp lệ.");

    public static JsonElement Normalize(PlanningQuestion question, JsonElement submitted)
    {
        if (submitted.ValueKind != JsonValueKind.Object)
            throw new PlannerException("Dữ liệu câu trả lời không hợp lệ.");
        var normalized = NormalizeFields(question.Fields, submitted);
        if (question.RowsKey is { } key && submitted.TryGetProperty(key, out var rows))
        {
            if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > MaxRows)
                throw new PlannerException($"Mỗi nhóm chỉ nhận tối đa {MaxRows} mục.");
            var list = new List<Dictionary<string, object>>();
            foreach (var row in rows.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object) throw new PlannerException("Mục trong danh sách không hợp lệ.");
                list.Add(NormalizeFields(question.RowFields!, row, $"{key}[{list.Count}]."));
            }
            if (question.Key == "study" && list.Select(x => (string)x["name"]).Distinct(StringComparer.OrdinalIgnoreCase).Count() != list.Count)
                throw new PlannerException("Mỗi môn học chỉ nên xuất hiện một lần. Bạn có thể chỉnh số ca ở cùng một mục.");
            if (list.Count > 0) normalized[key] = list;
        }
        return JsonSerializer.SerializeToElement(normalized, AiDocuments.Json);
    }

    private static Dictionary<string, object> NormalizeFields(IEnumerable<PlanningField> fields, JsonElement input, string prefix = "")
    {
        var result = new Dictionary<string, object>();
        foreach (var field in fields)
        {
            var raw = input.Get(field.Key);
            var name = prefix + field.Key;
            var value = NormalizeField(field, raw, name);
            if (value is not null) result[field.Key] = value;
            else if (field.Required) throw new PlannerException($"Hãy nhập hoặc chọn «{field.Label}».", field: name);
        }
        return result;
    }

    private static object? NormalizeField(PlanningField field, JsonElement raw, string name)
    {
        if (raw.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return null;
        if (field.Type == "checkbox" && raw.ValueKind is JsonValueKind.True or JsonValueKind.False)
            return raw.GetBoolean();
        if (field.Type is "number" or "range")
        {
            if (raw.ValueKind == JsonValueKind.Number && raw.TryGetInt32(out var number) && number >= field.Min && number <= field.Max)
                return number;
        }
        else if (field.Type == "multi" && raw.ValueKind == JsonValueKind.Array && raw.GetArrayLength() <= field.Options!.Length)
        {
            var values = raw.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() : null).Distinct().ToArray();
            if (values.Length == 0) return null;
            if (values.All(v => field.Options.Any(x => x.Value == v)) && (!values.Contains("auto") || values.Length == 1))
                return values;
            throw new PlannerException("Chọn hoạt động cụ thể hoặc để AI tự cân đối.", field: name);
        }
        else if (raw.ValueKind == JsonValueKind.String)
        {
            var value = raw.GetString()!.Trim();
            if (value.Length == 0) return null;
            if (field.Type is "text" or "textarea" && value.Length <= field.Max) return value;
            if (field.Type == "select" && field.Options!.Any(x => x.Value == value)) return value;
            if (field.Type == "time" && TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                return value;
            if (field.Type == "date" && DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                && day.Year is >= 2000 and <= 2100) return value;
        }
        throw new PlannerException($"«{field.Label}» không hợp lệ.", field: name);
    }

    public static JsonElement Values(IReadOnlyDictionary<string, JsonElement> data, string step) => data.GetValueOrDefault(step);
    public static JsonElement Get(this JsonElement data, string key) =>
        data.ValueKind == JsonValueKind.Object && data.TryGetProperty(key, out var value) ? value : default;
    public static string? Text(this JsonElement data, string key) => data.Get(key) is { ValueKind: JsonValueKind.String } item ? item.GetString() : null;
    public static int? Number(this JsonElement data, string key) => data.Get(key) is { ValueKind: JsonValueKind.Number } item ? item.GetInt32() : null;
    public static bool Flag(this JsonElement data, string key) => data.Get(key).ValueKind == JsonValueKind.True;
    public static TimeOnly? Time(this JsonElement data, string key) =>
        TimeOnly.TryParseExact(data.Text(key), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;
    public static IEnumerable<JsonElement> Rows(this JsonElement data, string key) =>
        data.Get(key) is { ValueKind: JsonValueKind.Array } rows ? rows.EnumerateArray().ToArray() : [];
    public static DateOnly? Day(IReadOnlyDictionary<string, JsonElement> data) =>
        DateOnly.TryParseExact(Values(data, "date").Text("day"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var day) ? day : null;

    public static List<PlanningAnswer> Summarize(IReadOnlyDictionary<string, JsonElement> data, bool includeUnanswered = false) =>
        Active(data).Where(q => includeUnanswered || data.ContainsKey(q.Key)).Select(q =>
        {
            var values = Values(data, q.Key);
            var lines = Answers(q.Fields, values).ToList();
            if (q.RowsKey is { } key)
                lines.AddRange(values.Rows(key).Select(row => string.Join(" · ", Answers(q.RowFields!, row))));
            return new PlanningAnswer(q.Key, q.Group, lines.Count > 0 ? lines.ToArray() : ["AI tự quyết định"]);
        }).ToList();

    private static IEnumerable<string> Answers(IEnumerable<PlanningField> fields, JsonElement values)
    {
        foreach (var field in fields)
        {
            var value = values.Get(field.Key);
            var formatted = value.ValueKind switch
            {
                JsonValueKind.String when field.Type == "select" => field.Options!.Single(x => x.Value == value.GetString()).Label,
                JsonValueKind.String when field.Type == "date" => DateOnly.ParseExact(value.GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("dd/MM/yyyy"),
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                JsonValueKind.True => "Có",
                JsonValueKind.Array => string.Join(", ", value.EnumerateArray().Select(x => field.Options!.Single(o => o.Value == x.GetString()).Label)),
                _ => null
            };
            if (formatted is not null) yield return $"{field.Label}: {formatted}";
        }
    }
}
