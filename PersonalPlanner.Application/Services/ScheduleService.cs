using PersonalPlanner.Domain.Entities;

namespace PersonalPlanner.Application.Services;

public static class ScheduleService
{
    public static IEnumerable<DateTime> Occurrences(ScheduleItem root, DateTime from, DateTime through)
    {
        if (root.Repeat == RepeatInterval.None)
            yield break;
        var anchor = root.StartsAt;
        var end = root.RepeatUntil?.Date < through.Date ? root.RepeatUntil.Value.Date.AddDays(1) : through;
        for (var i = 1; ; i++)
        {
            var next = root.Repeat switch
            {
                RepeatInterval.Daily => anchor.AddDays(i),
                RepeatInterval.Weekly => anchor.AddDays(7 * i),
                _ => anchor.AddMonths(i)
            };
            if (next >= end)
                yield break;
            if (next >= from)
                yield return next;
        }
    }

    public static void Validate(ScheduleItem item)
    {
        item.Title = item.Title.Trim();
        if (item.Title.Length is 0 or > 200)
            throw new ArgumentException("Tiêu đề cần từ 1 đến 200 ký tự.");
        if (item.CategoryId <= 0)
            throw new ArgumentException("Hãy chọn danh mục.");
        if (item.EndsAt <= item.StartsAt || item.PlannedMinutes > 31 * 1440 || item.PlannedMinutes < 1)
            throw new ArgumentException("Công việc cần kéo dài từ 1 phút đến 31 ngày.");
        if (item.ActualMinutes < 0 || item.Study?.Understanding is < 0 or > 10)
            throw new ArgumentException("Thời lượng thực tế hoặc mức độ hiểu bài không hợp lệ.");
        if (item.Repeat != RepeatInterval.None && item.RepeatUntil?.Date < item.StartsAt.Date)
            throw new ArgumentException("Ngày ngừng lặp phải từ ngày bắt đầu trở đi.");
        if (item.Checklist.Any(x => string.IsNullOrWhiteSpace(x.Text) || x.Text.Length > 500 || x.PlannedMinutes < 0))
            throw new ArgumentException("Kiểm tra nội dung và thời lượng của checklist.");
        if (item.Resources.Any(x => string.IsNullOrWhiteSpace(x.Name) || x.Name.Length > 200
            || string.IsNullOrWhiteSpace(x.Location) || x.Location.Length > 2048
            || (!x.IsFile && (!Uri.TryCreate(x.Location, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")))))
            throw new ArgumentException("Tài liệu cần có tên và đường dẫn tệp hoặc URL HTTP(S) hợp lệ.");
        if (item.Color is not null && !ValidColor(item.Color))
            throw new ArgumentException("Màu phải ở dạng #RRGGBB.");
    }

    public static bool ValidColor(string color) =>
        color.Length == 7 && color[0] == '#' && color.AsSpan(1).ToString().All(Uri.IsHexDigit);

    public static bool Overlaps(ScheduleItem a, ScheduleItem b) =>
        a.StartsAt < b.EndsAt && b.StartsAt < a.EndsAt;

    public static ScheduleItem Copy(ScheduleItem source, DateTime start, bool reset = true)
    {
        var delta = start - source.StartsAt;
        return new ScheduleItem
        {
            CategoryId = source.CategoryId, Title = source.Title, Description = source.Description,
            Notes = source.Notes, Details = source.Details, Color = source.Color, StartsAt = start,
            EndsAt = source.EndsAt + delta, Priority = source.Priority, ReminderAt = source.ReminderAt + delta,
            ActualMinutes = reset ? 0 : source.ActualMinutes, State = reset ? TaskState.Pending : source.State,
            Study = source.Study is { } study ? new StudySession
            {
                Objective = study.Objective, Theory = study.Theory, Examples = study.Examples,
                SampleCode = study.SampleCode, CodeLanguage = study.CodeLanguage,
                Mistakes = reset ? "" : study.Mistakes, ReviewNotes = study.ReviewNotes,
                Understanding = reset ? 0 : study.Understanding
            } : null,
            Checklist = source.Checklist.OrderBy(x => x.Position).Select(x => new ChecklistItem
            {
                Text = x.Text, Kind = x.Kind, PlannedMinutes = x.PlannedMinutes,
                Position = x.Position, IsDone = !reset && x.IsDone
            }).ToList(),
            Resources = source.Resources.Select(x => new LearningResource
            {
                Name = x.Name, Location = x.Location, IsFile = x.IsFile
            }).ToList()
        };
    }
}
