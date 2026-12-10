using System.ComponentModel.DataAnnotations;
using PersonalPlanner.Domain.Entities;

namespace PersonalPlanner.Application.Models;

public sealed class ScheduleInput
{
    [Required, StringLength(200)] public string Title { get; set; } = "";
    [Range(1, int.MaxValue)] public int CategoryId { get; set; }
    public int? ProjectId { get; set; }
    public int? ProjectTaskId { get; set; }
    [Required] public DateTime? Start { get; set; }
    [Required] public DateTime? End { get; set; }
    [StringLength(4000)] public string? Description { get; set; }
    [StringLength(4000)] public string? Notes { get; set; }
    [RegularExpression("^#[0-9a-fA-F]{6}$")] public string? Color { get; set; }
    [StringLength(12000)] public string? Details { get; set; }
    [StringLength(12000)] public string? Objective { get; set; }
    [StringLength(12000)] public string? Code { get; set; }
    [StringLength(16)] public string? Language { get; set; }
    [StringLength(4000)] public string? Checklist { get; set; }
    [StringLength(4000)] public string? Resources { get; set; }
    [Range(0, 44640)] public int ActualMinutes { get; set; }
    [Range(0, 10)] public int Understanding { get; set; }
    [EnumDataType(typeof(Priority))] public Priority Priority { get; set; }
    [EnumDataType(typeof(TaskState))] public TaskState State { get; set; }
    [EnumDataType(typeof(RepeatInterval))] public RepeatInterval Repeat { get; set; }
    public DateTime? RepeatUntil { get; set; }
    public DateTime? Reminder { get; set; }
    public bool AcceptConflict { get; set; }
}

public sealed class CategoryInput
{
    [Required, StringLength(80)] public string Name { get; set; } = "";
    [Required, RegularExpression("^#[0-9a-fA-F]{6}$")] public string Color { get; set; } = "#4385E0";
    [Required, StringLength(10)] public string Icon { get; set; } = "•";
    [EnumDataType(typeof(CategoryKind))] public CategoryKind Kind { get; set; }
    [StringLength(300)] public string? Description { get; set; }
    [StringLength(100)] public string? Level { get; set; }
    [StringLength(500)] public string? Objective { get; set; }
}

public static class PlannerTime
{
    public const string DefaultZone = "Asia/Ho_Chi_Minh";
    public static TimeZoneInfo Zone(string? id) => TimeZoneInfo.FindSystemTimeZoneById(id ?? DefaultZone);
    public static DateTime ToUtc(DateTime local, string zone)
    {
        var wall = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        var tz = Zone(zone);
        if (tz.IsInvalidTime(wall) || tz.IsAmbiguousTime(wall))
            throw new ArgumentException("Giờ này mơ hồ hoặc không tồn tại trong múi giờ đã chọn.");
        return TimeZoneInfo.ConvertTimeToUtc(wall, tz);
    }

    public static DateTime Local(DateTime utc, string zone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone(zone));

    public static DateOnly Today(string zone) => DateOnly.FromDateTime(Local(DateTime.UtcNow, zone));
    public static (DateTime Start, DateTime End) Day(DateOnly day, string zone)
    {
        if (day.Year is < 1999 or > 2101) throw new PlannerException("Ngày phải nằm trong khoảng 2000–2100.");
        return (ToUtc(day.ToDateTime(TimeOnly.MinValue), zone), ToUtc(day.AddDays(1).ToDateTime(TimeOnly.MinValue), zone));
    }

    public static string IsoUtc(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("O");
}

public sealed class PlannerException(string message, int status = 400, string? field = null) : Exception(message)
{
    public int Status { get; } = status;
    public string? Field { get; } = field;
    public TimeSpan? RetryAfter { get; init; }
}
