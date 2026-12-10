using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Application.Services;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Services;

public sealed record DailyPlanningContext(PersonalPreferences? Preferences, int AvailableMinutes, string[] Activities);

public sealed class PlanningContext(PlannerDb db, PlannerSchedules schedules, WeeklyRoutines routines)
{
    public async Task<DailyPlanningContext> DailyAsync(string owner, DateOnly day, string zone, CancellationToken ct)
    {
        var prefs = await db.PersonalPreferences.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == owner, ct);
        var range = PlannerTime.Day(day, zone);
        var booked = await db.ScheduleItems.AsNoTracking().Where(x => x.UserId == owner && !x.IsDeleted &&
            x.StartsAt < range.End && x.EndsAt > range.Start && x.State != TaskState.Skipped && x.State != TaskState.Deferred)
            .Select(x => new { x.StartsAt, x.EndsAt }).ToListAsync(ct);
        var slots = await routines.RangeAsync(owner, zone, range.Start, range.End, ct);
        var types = await db.Projects.AsNoTracking().Where(x => x.UserId == owner && x.Status == ProjectStatus.Active &&
                x.Start <= day && x.Due >= day)
            .Select(x => x.Category.Kind).Distinct().ToArrayAsync(ct);
        var from = prefs?.Wake is TimeOnly wake ? PlannerTime.ToUtc(day.ToDateTime(wake), zone) : range.Start;
        var to = prefs?.Sleep is TimeOnly sleep ? PlannerTime.ToUtc(day.ToDateTime(sleep), zone) : range.End;
        var occupied = booked.Select(x => (x.StartsAt, x.EndsAt))
            .Concat(slots.Select(x => (x.Start, x.End))).OrderBy(x => x.Item1);
        var free = 0;
        var cursor = from;
        foreach (var (start, end) in occupied)
        {
            if (end <= cursor || start >= to) continue;
            if (start > cursor) free += (int)(start - cursor).TotalMinutes;
            cursor = end > to ? to : end;
        }
        free += Math.Max(0, (int)(to - cursor).TotalMinutes);
        var activities = types.Select(x => x switch { CategoryKind.Study => "study", CategoryKind.Work => "work", _ => "personal" })
            .Distinct().ToArray();
        return new(prefs, free, activities);
    }

    public async Task<IReadOnlyList<PlanningBlock>> BusyAsync(string owner, DateOnly day, string zone, CancellationToken ct)
    {
        var (start, end) = PlannerTime.Day(day, zone);
        var rows = await schedules.Query(owner).AsNoTracking().Where(x => x.StartsAt < end && x.EndsAt > start && x.State != TaskState.Skipped)
            .OrderBy(x => x.StartsAt).Take(100).Select(x => new { x.StartsAt, x.EndsAt }).ToListAsync(ct);
        return rows.Select(x => new PlanningBlock("Bận",
            x.StartsAt <= start ? TimeOnly.MinValue : TimeOnly.FromDateTime(PlannerTime.Local(x.StartsAt, zone)),
            x.EndsAt >= end ? TimeOnly.MaxValue : TimeOnly.FromDateTime(PlannerTime.Local(x.EndsAt, zone)))).ToArray();
    }

    public async Task<IReadOnlyList<PlanningSuggestion>> SuggestionsAsync(string owner, DateOnly day, string zone, CancellationToken ct)
    {
        var start = PlannerTime.Day(day.AddDays(-14), zone).Start;
        var through = PlannerTime.Day(day, zone).Start;
        var yesterday = PlannerTime.Day(day.AddDays(-1), zone).Start;
        var study = await schedules.Query(owner).AsNoTracking().Where(x => x.StartsAt >= start && x.StartsAt < through
            && x.Category.Kind == CategoryKind.Study && x.State != TaskState.Skipped)
            .OrderByDescending(x => x.StartsAt).Take(40).Include(x => x.Study).Include(x => x.Checklist).AsSplitQuery().ToListAsync(ct);
        var bySubject = study.ToLookup(x => x.CategoryId);
        var categories = await db.Categories.AsNoTracking().Where(x => x.UserId == owner && x.Kind == CategoryKind.Study)
            .OrderBy(x => x.Name).Take(30).ToListAsync(ct);
        var result = new List<PlanningSuggestion>();
        foreach (var subject in categories.OrderByDescending(x => bySubject[x.Id].Any()).ThenBy(x => x.Name).Take(6))
        {
            var sessions = bySubject[subject.Id].ToArray();
            var outstanding = sessions.FirstOrDefault(x => x.StartsAt >= yesterday && (x.IsOpen || x.Checklist.Any(c => !c.IsDone)));
            var recent = outstanding ?? sessions.FirstOrDefault();
            var topic = recent?.Checklist.OrderBy(x => x.Position).FirstOrDefault(x => !x.IsDone && x.Kind == ChecklistKind.Topic)?.Text;
            topic ??= recent?.Checklist.OrderBy(x => x.Position).FirstOrDefault(x => !x.IsDone)?.Text;
            topic ??= recent?.Study?.ReviewNotes;
            if (string.IsNullOrWhiteSpace(topic)) topic = outstanding?.Title;
            if (string.IsNullOrWhiteSpace(topic)) topic = recent?.Study?.Objective;
            var minutes = recent is null ? 45 : Math.Clamp(recent.ActualMinutes > 0 ? recent.ActualMinutes : recent.PlannedMinutes, 5, 240);
            var boundedTopic = Clean(topic, 145);
            var suggestionTopic = boundedTopic.Length == 0 ? null : outstanding is null ? boundedTopic : "Ôn lại " + boundedTopic;
            var description = suggestionTopic is null ? $"Dành khoảng {minutes} phút." : $"{suggestionTopic} · {minutes} phút.";
            result.Add(new("subject", subject.Name, subject.Name, description, minutes, Clean(subject.Level, 80),
                suggestionTopic, Clean(subject.Objective, 160)));
        }

        var selected = day.ToDateTime(TimeOnly.MinValue);
        var goals = await db.Goals.AsNoTracking().Where(x => x.UserId == owner && x.StartsOn <= selected && x.DueOn >= selected)
            .OrderBy(x => x.DueOn).Take(8).Include(x => x.Milestones).Include(x => x.Links).ThenInclude(x => x.Item).AsSplitQuery().ToListAsync(ct);
        foreach (var goal in goals.Where(x => x.Progress < 100).Take(3))
            result.Add(new("goal", Clean(goal.Title, 120), Clean(goal.Title, 200), $"Đã đạt {goal.Progress}% · hạn {goal.DueOn:dd/MM}."));

        var review = await db.DailyReviews.AsNoTracking().Where(x => x.UserId == owner && x.Day < selected && x.Day >= selected.AddDays(-14))
            .OrderByDescending(x => x.Day).Select(x => new { x.ToReview, x.Unclear, x.Energy }).FirstOrDefaultAsync(ct);
        if (review is not null)
        {
            var note = Clean(string.IsNullOrWhiteSpace(review.ToReview) ? review.Unclear : review.ToReview, 140);
            if (note.Length > 0) result.Add(new("review", "Nội dung cần ôn", note, note));
            result.Add(new("energy", "Năng lượng lần gần nhất", review.Energy.ToString(), $"Bạn đã ghi {review.Energy}/10 trong nhật ký."));
        }
        return result;
    }

    public async Task<Dictionary<string, JsonElement>> ReuseAsync(string owner, DateOnly day, string zone, CancellationToken ct)
    {
        var before = PlannerTime.Day(day.AddDays(-1), zone);
        var rows = await schedules.Query(owner).AsNoTracking().Where(x => x.StartsAt >= before.Start && x.StartsAt < before.End
            && x.State != TaskState.Skipped).OrderBy(x => x.StartsAt).Take(100).ToListAsync(ct);
        if (rows.Count == 0) throw new PlannerException("Ngày trước chưa có lịch để dùng lại.", 404);

        var study = rows.Where(x => x.Category.Kind == CategoryKind.Study).GroupBy(x => x.CategoryId).Take(PlanningQuestions.MaxRows)
            .Select(g => new { name = g.First().Category.Name, minutes = Math.Clamp(g.Sum(x => x.PlannedMinutes), 5, 960),
                sessions = Math.Min(g.Count(), 8), topic = Clean(string.Join(", ", g.Select(x => x.Title)), 180) }).ToArray();
        var work = rows.Where(x => x.Category.Kind == CategoryKind.Work).Take(PlanningQuestions.MaxRows)
            .Select(x => new { name = Clean(x.Title, 100), minutes = Math.Clamp(x.PlannedMinutes, 5, 960) }).ToArray();
        var activities = new List<string>();
        if (study.Length > 0) activities.Add("study");
        if (work.Length > 0) activities.Add("work");
        if (rows.Any(x => x.Category.Kind is CategoryKind.Personal or CategoryKind.Sleep or CategoryKind.Rest)) activities.Add("personal");
        if (activities.Count == 0) activities.Add("auto");
        var reuse = new Dictionary<string, JsonElement>
        {
            ["date"] = Save(new { day }),
            ["activities"] = Save(new { selected = activities }),
            ["preferences"] = Save(new { notes = Clean("Giữ nhịp sinh hoạt giống lịch ngày trước nếu phù hợp: "
                + string.Join("; ", rows.Where(x => x.Category.Kind is CategoryKind.Personal or CategoryKind.Rest or CategoryKind.Sleep)
                    .Take(8).Select(x => $"{PlannerTime.Local(x.StartsAt, zone):HH:mm} {x.Title}")), 550) })
        };
        if (study.Length > 0) reuse["study"] = Save(new { subjects = study });
        if (work.Length > 0) reuse["work"] = Save(new { tasks = work });
        return reuse;
    }

    private static JsonElement Save(object value) => JsonSerializer.SerializeToElement(value, AiDocuments.Json);
    private static string Clean(string? text, int length)
    {
        var value = text?.Trim() ?? "";
        return value[..Math.Min(value.Length, length)];
    }
}
