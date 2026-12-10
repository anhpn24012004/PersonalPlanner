using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Services;

public sealed record RoutineSlot(int Id, DateOnly Day, string Title, DateTime Start, DateTime End,
    bool Locked, string Color, int? ReminderMinutes, int? ProjectId);

public sealed class WeeklyRoutines(PlannerDb db)
{
    public IQueryable<WeeklyRoutine> Query(string owner) => db.WeeklyRoutines.Where(x => x.UserId == owner);
    public Task<List<WeeklyRoutine>> ListAsync(string owner, CancellationToken ct) =>
        Query(owner).AsNoTracking().Include(x => x.Category).Include(x => x.Exceptions).AsSplitQuery()
            .OrderBy(x => x.Begins).ToListAsync(ct);

    public async Task<IReadOnlyList<RoutineSlot>> RangeAsync(string owner, string zone, DateTime start, DateTime end, CancellationToken ct)
    {
        var first = DateOnly.FromDateTime(PlannerTime.Local(start, zone)).AddDays(-1);
        var last = DateOnly.FromDateTime(PlannerTime.Local(end, zone));
        var rows = await Query(owner).AsNoTracking()
            .Include(x => x.Category).Include(x => x.Exceptions.Where(y => (y.Date >= first && y.Date <= last) ||
                (y.StartsLocal >= first.ToDateTime(TimeOnly.MinValue) && y.StartsLocal < last.AddDays(1).ToDateTime(TimeOnly.MinValue))))
            .Where(x => (x.EffectiveFrom <= last && (x.EffectiveThrough == null || x.EffectiveThrough >= first)) ||
                x.Exceptions.Any(y => y.StartsLocal >= first.ToDateTime(TimeOnly.MinValue)
                    && y.StartsLocal < last.AddDays(1).ToDateTime(TimeOnly.MinValue)))
            .AsSplitQuery().ToListAsync(ct);
        return rows.SelectMany(row => Occurrences(row, first, last, zone))
            .Where(x => x.Start < end && x.End > start).OrderBy(x => x.Start).ToArray();
    }

    public static IEnumerable<RoutineSlot> Occurrences(WeeklyRoutine row, DateOnly first, DateOnly last, string zone)
    {
        var changes = row.Exceptions.ToDictionary(x => x.Date);
        var dates = Enumerable.Range(0, last.DayNumber - first.DayNumber + 1).Select(first.AddDays).Concat(changes.Keys).Distinct();
        foreach (var day in dates)
        {
            if (day < row.EffectiveFrom || day > row.EffectiveThrough || !row.Days.HasFlag(PlanningWeek.Flag(day))) continue;
            var change = changes.GetValueOrDefault(day);
            if (change?.Cancelled == true) continue;
            var start = change?.StartsLocal ?? day.ToDateTime(row.Begins);
            var end = change?.EndsLocal ?? (row.Ends < row.Begins ? day.AddDays(1) : day).ToDateTime(row.Ends);
            var timezone = PlannerTime.Zone(zone);
            if (timezone.IsInvalidTime(start) || timezone.IsAmbiguousTime(start) ||
                timezone.IsInvalidTime(end) || timezone.IsAmbiguousTime(end)) continue;
            yield return new(row.Id, day, row.Title, PlannerTime.ToUtc(start, zone), PlannerTime.ToUtc(end, zone),
                row.Locked, row.Category.Color, row.ReminderMinutes, row.ProjectId);
        }
    }

    public async Task SaveAsync(string owner, string zone, int id, RoutineInput input, DateOnly? future, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Title))
            throw new PlannerException("Nhập tên lịch cố định.", field: "Title");
        var days = PlanningWeek.Combine(input.Days);
        if (days == WeekDays.None || (days & ~WeekDays.EveryDay) != 0)
            throw new PlannerException("Chọn ít nhất một thứ trong tuần.", field: "Days");
        if (input.Begins == input.Ends) throw new PlannerException("Giờ kết thúc phải khác giờ bắt đầu.", field: "Ends");
        if (!PlanningWeek.ValidDate(input.EffectiveFrom))
            throw new PlannerException("Chọn ngày bắt đầu hiệu lực hợp lệ.", field: "EffectiveFrom");
        if (input.EffectiveThrough < input.EffectiveFrom ||
            input.EffectiveThrough.HasValue && !PlanningWeek.ValidDate(input.EffectiveThrough.Value))
            throw new PlannerException("Ngày hết hiệu lực phải từ ngày bắt đầu trở đi.", field: "EffectiveThrough");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var prior = id == 0 ? null : await FindAsync(owner, id, ct);
        if (future is DateOnly split && (prior is null || split <= prior.EffectiveFrom || split > prior.EffectiveThrough ||
            input.EffectiveThrough < split || !PlanningWeek.ValidDate(split)))
            throw new PlannerException("Chọn ngày tách nằm trong chuỗi hiện tại và sau ngày bắt đầu.", field: "future");
        var changedWindow = prior is null || future.HasValue || prior.Begins != input.Begins || prior.Ends != input.Ends ||
            prior.Days != days || prior.EffectiveFrom != input.EffectiveFrom || prior.EffectiveThrough != input.EffectiveThrough ||
            input.Locked && !prior.Locked;
        var row = prior is null || future.HasValue ? new WeeklyRoutine { UserId = owner } : prior;
        row.Category = await db.Categories.SingleOrDefaultAsync(x => x.UserId == owner && x.Id == input.CategoryId, ct)
            ?? throw new PlannerException("Chọn danh mục hợp lệ.", field: "CategoryId");
        if (input.ProjectId is int project && !await db.Projects.AnyAsync(x => x.UserId == owner && x.Id == project, ct))
            throw new PlannerException("Chọn dự án hợp lệ hoặc bỏ liên kết.", field: "ProjectId");
        row.ProjectId = input.ProjectId;
        row.Title = input.Title.Trim();
        row.Days = days;
        row.Begins = input.Begins;
        row.Ends = input.Ends;
        row.EffectiveFrom = future ?? input.EffectiveFrom;
        row.EffectiveThrough = input.EffectiveThrough;
        row.Locked = input.Locked;
        row.ReminderMinutes = input.ReminderMinutes;
        if (future is DateOnly splitDate)
        {
            prior!.EffectiveThrough = splitDate.AddDays(-1);
            foreach (var exception in prior.Exceptions.Where(x => x.Date >= splitDate).ToArray())
            {
                if (exception.Date <= row.EffectiveThrough || !row.EffectiveThrough.HasValue)
                    row.Exceptions.Add(new() { Date = exception.Date, Cancelled = exception.Cancelled,
                        StartsLocal = exception.StartsLocal, EndsLocal = exception.EndsLocal });
                prior.Exceptions.Remove(exception);
                db.Remove(exception);
            }
        }
        if (changedWindow) await AssertRoutineFitsAsync(row, zone, ct, id, future.HasValue ? prior : null);
        if (prior != row) db.WeeklyRoutines.Add(row);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task ChangeOccurrenceAsync(string owner, string zone, int id, DateOnly date, DateTime? start, DateTime? end, bool cancel, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var row = await FindAsync(owner, id, ct);
        if (date < row.EffectiveFrom || date > row.EffectiveThrough || !row.Days.HasFlag(PlanningWeek.Flag(date)))
            throw PlannerSchedules.Missing();
        if (!cancel)
        {
            if (start is not DateTime from || end is not DateTime through || from >= through ||
                through - from > TimeSpan.FromDays(1) || !PlanningWeek.ValidDate(DateOnly.FromDateTime(from)))
                throw new PlannerException("Khung giờ thay thế không hợp lệ.", field: "end");
            var utcStart = PlannerTime.ToUtc(from, zone);
            var utcEnd = PlannerTime.ToUtc(through, zone);
            var other = (await RangeAsync(owner, zone, utcStart, utcEnd, ct)).FirstOrDefault(x => x.Id != id || x.Day != date);
            if (other != null)
                throw new PlannerException($"Khung giờ thay thế trùng lịch cố định «{other.Title}».", 409, field: "start");
            var task = await ConflictingSchedules(owner).Where(x => x.StartsAt < utcEnd && x.EndsAt > utcStart)
                .Select(x => x.Title).FirstOrDefaultAsync(ct);
            if (task != null) throw new PlannerException($"Khung giờ thay thế trùng công việc «{task}».", 409, field: "start");
        }
        var exception = row.Exceptions.SingleOrDefault(x => x.Date == date);
        if (exception is null) row.Exceptions.Add(exception = new RoutineException { Date = date });
        (exception.Cancelled, exception.StartsLocal, exception.EndsLocal) = (cancel, cancel ? null : start, cancel ? null : end);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task DeleteAsync(string owner, int id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        if (await Query(owner).Where(x => x.Id == id).ExecuteDeleteAsync(ct) == 0) throw PlannerSchedules.Missing();
        await tx.CommitAsync(ct);
    }

    private async Task<WeeklyRoutine> FindAsync(string owner, int id, CancellationToken ct) =>
        await Query(owner).Include(x => x.Exceptions).Include(x => x.Category).SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw PlannerSchedules.Missing();

    private IQueryable<ScheduleItem> ConflictingSchedules(string owner) =>
        db.ScheduleItems.AsNoTracking().Where(x => x.UserId == owner && !x.IsDeleted &&
            x.State != TaskState.Skipped && x.State != TaskState.Deferred);

    internal async Task AssertRoutineFitsAsync(WeeklyRoutine row, string zone, CancellationToken ct, int excluded = 0,
        WeeklyRoutine? shortened = null)
    {
        var existing = await Query(row.UserId).AsNoTracking().Where(x => x.Id != excluded)
            .Include(x => x.Category).Include(x => x.Exceptions).AsSplitQuery().ToListAsync(ct);
        var other = existing.FirstOrDefault(x => Overlaps(row, x, zone));
        if (other == null && shortened != null && Overlaps(row, shortened, zone)) other = shortened;
        if (other != null)
            throw new PlannerException($"Trùng lịch cố định «{other.Title}». Chọn khung giờ khác.", 409, field: "Begins");

        var exceptions = row.Exceptions.Where(x => !x.Cancelled && x.StartsLocal.HasValue && x.EndsLocal.HasValue).ToArray();
        var first = exceptions.Select(x => DateOnly.FromDateTime(x.StartsLocal!.Value)).Append(row.EffectiveFrom).Min();
        var fromUtc = PlannerTime.Day(first, zone).Start;
        var schedules = ConflictingSchedules(row.UserId).Where(x => x.EndsAt > fromUtc);
        if (row.EffectiveThrough is DateOnly through)
        {
            var last = exceptions.Select(x => DateOnly.FromDateTime(x.EndsLocal!.Value)).Append(through.AddDays(1)).Max();
            var untilUtc = PlannerTime.Day(last, zone).End;
            schedules = schedules.Where(x => x.StartsAt < untilUtc);
        }
        var windows = await schedules.OrderBy(x => x.StartsAt).Select(x => new { x.Title, x.StartsAt, x.EndsAt }).ToListAsync(ct);
        foreach (var item in windows)
        {
            var from = DateOnly.FromDateTime(PlannerTime.Local(item.StartsAt, zone)).AddDays(-1);
            var to = DateOnly.FromDateTime(PlannerTime.Local(item.EndsAt, zone));
            if (Occurrences(row, from, to, zone).Any(slot => slot.Start < item.EndsAt && slot.End > item.StartsAt))
                throw new PlannerException($"Trùng công việc «{item.Title}» ngày {PlannerTime.Local(item.StartsAt, zone):dd/MM/yyyy}. Chọn khung giờ khác.",
                    409, field: "Begins");
        }
    }

    private static bool Overlaps(WeeklyRoutine first, WeeklyRoutine second, string zone)
    {
        var from = first.EffectiveFrom > second.EffectiveFrom ? first.EffectiveFrom : second.EffectiveFrom;
        var last = new DateOnly(2100, 12, 31);
        var to = first.EffectiveThrough ?? last;
        if (second.EffectiveThrough is DateOnly through && through < to) to = through;
        from = from.AddDays(-1);
        to = to.AddDays(1);
        if (to < from && first.Exceptions.Count == 0 && second.Exceptions.Count == 0) return false;
        var exceptions = first.Exceptions.Concat(second.Exceptions).ToArray();
        var scanEnd = from.AddDays(14 + 7 * exceptions.Length);
        if (to < scanEnd) scanEnd = to;
        var pairs = new List<(DateOnly From, DateOnly To)>();
        if (from <= scanEnd) pairs.Add((from, scanEnd));
        foreach (var exception in exceptions.Where(x => !x.Cancelled && x.StartsLocal.HasValue))
        {
            var day = DateOnly.FromDateTime(exception.StartsLocal!.Value);
            pairs.Add((day.AddDays(-1), day.AddDays(1)));
        }
        return pairs.Any(range =>
        {
            var a = Occurrences(first, range.From, range.To, zone).ToArray();
            var b = Occurrences(second, range.From, range.To, zone).ToArray();
            return a.Any(slot => b.Any(other => other.Start < slot.End && other.End > slot.Start));
        });
    }
}
