using PersonalPlanner.Domain.Entities;

namespace PersonalPlanner.Application.Services;

public sealed record DailySummary(int Study, int Work, int Rest, int Sleep, int Actual, int Total,
    int Completed, int Active, int Overdue)
{
    public int Incomplete => Total - Completed;
    public int Completion => Total == 0 ? 0 : 100 * Completed / Total;
}

public static class Analytics
{
    public static DailySummary Summarize(IEnumerable<ScheduleItem> source, DateTime from, DateTime through, DateTime now)
    {
        var items = source.Where(x => x.MinutesWithin(from, through) > 0).ToList();
        int Minutes(CategoryKind kind) => items.Where(x => x.Category.Kind == kind && x.State != TaskState.Skipped)
            .Sum(x => x.MinutesWithin(from, through));
        return new DailySummary(Minutes(CategoryKind.Study), Minutes(CategoryKind.Work),
            Minutes(CategoryKind.Rest), Minutes(CategoryKind.Sleep),
            items.Where(x => x.Category.Kind == CategoryKind.Study && x.StartsAt >= from)
                .Sum(x => x.ActualMinutes),
            items.Count, items.Count(x => x.State == TaskState.Completed),
            items.Count(x => x.StatusAt(now) == TaskState.Active), items.Count(x => x.StatusAt(now) == TaskState.Overdue));
    }
}
