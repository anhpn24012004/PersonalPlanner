using System.Text.Json;
using PersonalPlanner.Application.Models;
using static PersonalPlanner.Application.Services.PlanningQuestions;

namespace PersonalPlanner.Application.Services;

public static class PlanningRules
{
    public static IReadOnlyList<PlanningIssue> Check(IReadOnlyDictionary<string, JsonElement> data, IReadOnlyList<PlanningBlock> busy)
    {
        var issues = new List<PlanningIssue>();
        if (Day(data) is null) issues.Add(new("date", "Chọn ngày trước khi tạo lịch."));
        var activities = Values(data, "activities");
        if (activities.Get("selected") is not { ValueKind: JsonValueKind.Array } selected || selected.GetArrayLength() == 0)
            issues.Add(new("activities", "Chọn ít nhất một hoạt động hoặc để AI tự cân đối."));

        var hours = Values(data, "hours");
        var wake = hours.Time("wake") ?? TimeOnly.MinValue;
        var sleep = hours.Time("sleep") ?? TimeOnly.MaxValue;
        if (wake >= sleep)
        {
            issues.Add(new("hours", "Giờ đi ngủ cần sau giờ thức dậy trong ngày lập lịch."));
            return issues;
        }

        var blocks = Fixed(data);
        foreach (var block in blocks)
        {
            if (block.End <= block.Start)
                issues.Add(new("fixed", $"Giờ kết thúc của «{block.Title}» cần sau giờ bắt đầu."));
            else if (block.Start < wake || block.End > sleep)
                issues.Add(new("fixed", $"«{block.Title}» nằm ngoài khung giờ thức."));
        }
        for (var i = 0; i < blocks.Length; i++)
        {
            if (blocks[i].End <= blocks[i].Start) continue;
            foreach (var other in blocks.Take(i).Where(x => x.End > x.Start && x.Start < blocks[i].End && blocks[i].Start < x.End))
                issues.Add(new("fixed", $"«{blocks[i].Title}» trùng giờ với «{other.Title}»."));
            if (Values(data, "fixed").Flag("existing") && busy.Any(x => x.Start < blocks[i].End && blocks[i].Start < x.End))
                issues.Add(new("fixed", $"«{blocks[i].Title}» trùng lịch đã có. Bạn có thể giữ khung giờ bằng tùy chọn lịch bận."));
        }

        var meals = Values(data, "meals");
        var mealTimes = new[] { meals.Time("breakfast"), meals.Time("lunch"), meals.Time("dinner") }.OfType<TimeOnly>().ToArray();
        if (!mealTimes.SequenceEqual(mealTimes.Order().Distinct()))
            issues.Add(new("meals", "Giờ ăn sáng, trưa và tối cần theo đúng thứ tự."));
        if (mealTimes.Append(meals.Time("nap") ?? wake).Any(time => time < wake || time >= sleep))
            issues.Add(new("meals", "Có giờ ăn hoặc ngủ trưa nằm ngoài khung giờ thức."));

        var goals = Values(data, "goals");
        if (goals.Time("deadline") is TimeOnly goalDeadline && (goalDeadline <= wake || goalDeadline > sleep))
            issues.Add(new("goals", "Hạn hoàn thành mục tiêu nằm ngoài khung giờ thức."));

        var active = Active(data);
        var study = active.Any(x => x.Key == "study") ? Values(data, "study").Rows("subjects").ToArray() : [];
        var work = active.Any(x => x.Key == "work") ? Values(data, "work").Rows("tasks").ToArray() : [];
        foreach (var item in work)
        {
            if (item.Time("deadline") is not TimeOnly deadline) continue;
            if (deadline > sleep || deadline <= wake || (item.Number("minutes") ?? 0) > Available(wake, deadline))
                issues.Add(new("work", $"Thời lượng hoặc khung giờ không đủ để làm «{item.Text("name")}» trước hạn."));
        }

        var routine = Values(data, "routine");
        var requested = study.Concat(work).Sum(x => x.Number("minutes") ?? 0)
            + new[] { "exercise", "shower", "leisure", "buffer" }.Sum(key => routine.Number(key) ?? 0)
            + Math.Max(0, study.Sum(x => x.Number("sessions") ?? 1) + work.Length - 1) * (routine.Number("break") ?? 0);
        if (requested > Available(wake, sleep))
            issues.Add(new("hours", $"Cần {requested} phút cho các hoạt động đã nhập, nhưng lịch chỉ còn {Available(wake, sleep):0} phút trống."));

        return issues.Distinct().ToList();

        double Available(TimeOnly start, TimeOnly end)
        {
            var occupied = Values(data, "fixed").Flag("existing") ? blocks.Concat(busy) : blocks;
            var cursor = start;
            var free = 0.0;
            foreach (var slot in occupied.Where(x => x.End > x.Start && x.Start < end && x.End > start).OrderBy(x => x.Start))
            {
                if (slot.Start > cursor) free += (slot.Start - cursor).TotalMinutes;
                if (slot.End > cursor) cursor = slot.End < end ? slot.End : end;
                if (cursor == end) return free;
            }
            return free + (end - cursor).TotalMinutes;
        }
    }

    public static PlanningBlock[] Fixed(IReadOnlyDictionary<string, JsonElement> data) =>
        Values(data, "fixed").Rows("blocks").Select(x => new PlanningBlock(x.Text("title")!, x.Time("start")!.Value, x.Time("end")!.Value)).ToArray();

    public static GenerateInput BuildRequest(IReadOnlyDictionary<string, JsonElement> data, IReadOnlyList<PlanningSuggestion> suggestions)
    {
        var day = Day(data) ?? throw new PlannerException("Hãy chọn ngày lập lịch.");
        var preferences = Values(data, "preferences");
        var sections = Summarize(data).Where(x => x.Step != "date").Select(x => $"{x.Label}: {string.Join("; ", x.Lines)}");
        var sources = preferences.Flag("personalize")
            ? "\nGợi ý đã được người dùng cho phép sử dụng, ưu tiên thông tin đã nhập: "
                + string.Join(" | ", suggestions.Select(x => x.Label + ": " + x.Detail))
            : "";
        var prompt = $"""
            Lập lịch cho ngày {day:yyyy-MM-dd} từ các câu trả lời dưới đây. Chỉ có một ngày cần lập lịch.
            Nếu người dùng chọn hoạt động cụ thể, chỉ xếp các nhóm đã chọn cùng các khoảng nghỉ, sinh hoạt thiết yếu và lịch hẹn cố định.
            Giữ nguyên giờ và tên các lịch hẹn được nhập. Các khoảng bận đã có trong lịch chỉ dùng để tránh xung đột, không đưa chúng vào bản nháp.
            Ưu tiên việc bắt buộc và các hạn hoàn thành. Tôn trọng phút học theo từng môn, số ca và tỷ lệ thực hành.
            Dùng tên môn làm trường category. Giữ tên công việc người dùng nhập trong trường title để đối chiếu.
            Với những phần để trống, hãy tự cân đối. Nêu cảnh báo ngắn nếu có ràng buộc chưa thực hiện được.
            {string.Join("\n", sections)}{sources}
            """;
        var hours = Values(data, "hours");
        var meals = Values(data, "meals");
        return new GenerateInput
        {
            Date = day, Prompt = prompt, Wake = hours.Time("wake"), Sleep = hours.Time("sleep"),
            Breakfast = meals.Time("breakfast"), Lunch = meals.Time("lunch"), Dinner = meals.Time("dinner"), Nap = meals.Time("nap"),
            BreakMinutes = Values(data, "routine").Number("break"), IncludeExisting = Values(data, "fixed").Flag("existing")
        };
    }

    public static AiDocument ReviewDraft(AiDocument document, IReadOnlyDictionary<string, JsonElement> data)
    {
        var warnings = new List<string>();
        var slots = document.ScheduleItems.Select(x => (Item: x,
            Start: PlannerTime.Local(AiDocuments.ReadTime(x.StartAt).UtcDateTime, document.TimeZone),
            End: PlannerTime.Local(AiDocuments.ReadTime(x.EndAt).UtcDateTime, document.TimeZone))).ToArray();
        foreach (var block in Fixed(data))
        {
            if (!slots.Any(x => x.Item.Title.Contains(block.Title, StringComparison.OrdinalIgnoreCase)
                && x.Start == document.Date.ToDateTime(block.Start) && x.End == document.Date.ToDateTime(block.End)))
                warnings.Add($"Kiểm tra lại giờ cố định của «{block.Title}».");
        }

        foreach (var question in Active(data).Where(q => q.Key is "study" or "work"))
        {
            var study = question.Key == "study";
            foreach (var target in Values(data, question.Key).Rows(study ? "subjects" : "tasks"))
            {
                var name = target.Text("name")!;
                var matching = slots.Where(x => study
                    ? x.Item.Type == "Study" && x.Item.Category.Equals(name, StringComparison.OrdinalIgnoreCase)
                    : x.Item.Type == "Work" && x.Item.Title.Contains(name, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (matching.Length == 0)
                {
                    warnings.Add($"Chưa tìm thấy «{name}» trong bản nháp.");
                    continue;
                }
                var total = matching.Sum(x => x.Item.DurationMinutes);
                if (target.Number("minutes") is int expected && total != expected)
                    warnings.Add($"«{name}» có {total} phút, so với {expected} phút bạn yêu cầu.");
                if (study && target.Number("sessions") is int sessions && matching.Length != sessions)
                    warnings.Add($"«{name}» có {matching.Length} ca, so với {sessions} ca bạn yêu cầu.");
                if (!study && target.Time("deadline") is TimeOnly deadline && matching.Any(x => x.End > document.Date.ToDateTime(deadline)))
                    warnings.Add($"«{name}» kết thúc sau hạn bạn đã chọn.");
            }
        }
        return document with { Warnings = warnings.Concat(document.Warnings).Distinct().Take(30).ToArray() };
    }
}
