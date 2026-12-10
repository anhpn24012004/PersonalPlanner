using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Services;

public sealed record BudgetDay(DateOnly Day, int Minimum, int Desired, int Maximum, int Planned, int Actual);
public sealed record ProjectBudget(PersonalProject Project, IReadOnlyList<BudgetDay> Days, int WeeklyTarget)
{
    public int Planned => Days.Sum(x => x.Planned);
    public int Actual => Days.Sum(x => x.Actual);
    public int Remaining => Math.Max(0, WeeklyTarget - Actual);
    public int Progress => WeeklyTarget == 0 ? 0 : Math.Min(100, 100 * Actual / WeeklyTarget);
}

public sealed class TimeBudgets(PlannerDb db, WeeklyRoutines routines)
{
    public async Task<IReadOnlyList<ProjectBudget>> WeekAsync(string owner, DateOnly day, string zone, CancellationToken ct)
    {
        var start = PlanningWeek.Monday(day);
        var days = Enumerable.Range(0, 7).Select(start.AddDays).ToArray();
        var end = start.AddDays(7);
        var (beginUtc, endUtc) = (PlannerTime.Day(start, zone).Start, PlannerTime.Day(end, zone).Start);
        var projects = await db.Projects.AsNoTracking().Where(x => x.UserId == owner && x.Start < end && x.Due >= start && x.Budget != null)
            .Include(x => x.Budget).ThenInclude(x => x!.Overrides)
            .OrderByDescending(x => x.Budget!.Priority).ThenBy(x => x.Due).ToListAsync(ct);
        var items = await db.ScheduleItems.AsNoTracking().Where(x => x.UserId == owner && x.ProjectId != null && !x.IsDeleted &&
            x.State != TaskState.Skipped && x.StartsAt < endUtc && x.EndsAt > beginUtc).ToListAsync(ct);
        var ranges = days.Select(d => PlannerTime.Day(d, zone)).ToArray();
        var rows = items.ToLookup(x => x.ProjectId);
        var routineRows = projects.Count == 0 ? null : (await routines.RangeAsync(owner, zone, beginUtc, endUtc, ct))
            .Where(x => x.ProjectId != null).ToLookup(x => x.ProjectId);
        return projects.Select(project => new ProjectBudget(project, days.Select((date, index) =>
        {
            var minutes = Limits(project, date);
            var range = ranges[index];
            var projectItems = rows[project.Id];
            var routineMinutes = routineRows?[project.Id].Sum(x => Math.Max(0, (int)(
                (x.End < range.End ? x.End : range.End) - (x.Start > range.Start ? x.Start : range.Start)).TotalMinutes)) ?? 0;
            return new BudgetDay(date, minutes.Minimum, minutes.Desired, minutes.Maximum,
                projectItems.Where(x => x.State != TaskState.Deferred).Sum(x => x.MinutesWithin(range.Start, range.End)) + routineMinutes,
                projectItems.Where(x => x.StartsAt >= range.Start && x.StartsAt < range.End).Sum(x => x.ActualMinutes));
        }).ToArray(), project.Budget!.Weekly)).ToArray();
    }

    public static (int Minimum, int Desired, int Maximum) Limits(PersonalProject project, DateOnly day)
    {
        if (project.Budget is not { } budget || day < project.Start || day > project.Due) return default;
        var exception = budget.Overrides.FirstOrDefault(x => x.CalendarDate == day)
            ?? budget.Overrides.FirstOrDefault(x => x.Weekday == (int)day.DayOfWeek);
        if (exception is not null) return (exception.Minimum, exception.Desired, exception.Maximum);
        return budget.Days.HasFlag(PlanningWeek.Flag(day)) ? (budget.Minimum, budget.Desired, budget.Maximum) : default;
    }

    public async Task SaveAsync(string owner, int project, BudgetInput input, CancellationToken ct)
    {
        Validate(input.Minimum, input.Desired, input.Maximum);
        var days = PlanningWeek.Combine(input.Days);
        if (days is WeekDays.None || (days & ~WeekDays.EveryDay) != 0)
            throw new PlannerException("Chọn ít nhất một ngày trong tuần.", field: "Days");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var row = await db.Projects.Include(x => x.Budget).SingleOrDefaultAsync(x => x.UserId == owner && x.Id == project, ct)
            ?? throw PlannerSchedules.Missing();
        row.Budget ??= new TimeBudget();
        row.Budget.Minimum = input.Minimum;
        row.Budget.Desired = input.Desired;
        row.Budget.Maximum = input.Maximum;
        row.Budget.Weekly = input.Weekly;
        row.Budget.Days = days;
        row.Budget.Priority = input.Priority;
        row.Budget.CarryOver = input.CarryOver;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task OverrideAsync(string owner, int project, DateOnly? date, int? weekday, int minimum, int desired, int maximum,
        bool remove, CancellationToken ct)
    {
        if ((date.HasValue == weekday.HasValue) || weekday is < 0 or > 6 || date.HasValue && !PlanningWeek.ValidDate(date.Value))
            throw new PlannerException("Chọn một thứ trong tuần hoặc một ngày cụ thể.", field: "date");
        if (!remove) Validate(minimum, desired, maximum);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var budget = (await db.Projects.Include(x => x.Budget).ThenInclude(x => x!.Overrides)
            .SingleOrDefaultAsync(x => x.UserId == owner && x.Id == project, ct))?.Budget ?? throw PlannerSchedules.Missing();
        var exception = budget.Overrides.SingleOrDefault(x => x.CalendarDate == date && x.Weekday == weekday);
        if (remove)
        {
            if (exception is not null) db.TimeBudgetOverrides.Remove(exception);
        }
        else if (exception is null) budget.Overrides.Add(new TimeBudgetOverride
            { CalendarDate = date, Weekday = weekday, Minimum = minimum, Desired = desired, Maximum = maximum });
        else (exception.Minimum, exception.Desired, exception.Maximum) = (minimum, desired, maximum);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private static void Validate(int min, int desired, int max)
    {
        if (min < 0 || min > desired || desired > max || max > 1440)
            throw new PlannerException("Thời lượng cần theo thứ tự tối thiểu, mong muốn và tối đa, trong giới hạn 1.440 phút.", field: "Maximum");
    }
}
