using System.ComponentModel.DataAnnotations;
using PersonalPlanner.Domain.Entities;

namespace PersonalPlanner.Application.Models;

public sealed class ProjectInput
{
    [Required, StringLength(140)] public string Name { get; set; } = "";
    [StringLength(1500)] public string? Description { get; set; }
    [StringLength(140)] public string? Level { get; set; }
    [StringLength(600)] public string? Outcome { get; set; }
    [Range(1, int.MaxValue)] public int CategoryId { get; set; }
    public DateOnly Start { get; set; }
    public DateOnly Due { get; set; }
    [EnumDataType(typeof(Priority))] public Priority Priority { get; set; }
    [EnumDataType(typeof(ProjectStatus))] public ProjectStatus Status { get; set; }
    public int[] GoalIds { get; set; } = [];
}

public sealed class ProjectTaskInput
{
    [Required, StringLength(180)] public string Title { get; set; } = "";
    [StringLength(600)] public string? Outcome { get; set; }
    [Range(1, 1440)] public int Minutes { get; set; } = 30;
    public DateOnly Due { get; set; }
    public int? MilestoneId { get; set; }
    public int? PrerequisiteId { get; set; }
    [EnumDataType(typeof(Priority))] public Priority Priority { get; set; }
    [StringLength(4000)] public string? Checklist { get; set; }
}

public class BudgetInput
{
    [Range(0, 1440)] public int Minimum { get; set; }
    [Range(0, 1440)] public int Desired { get; set; }
    [Range(0, 1440)] public int Maximum { get; set; }
    [Range(0, 10080)] public int Weekly { get; set; }
    public WeekDays[] Days { get; set; } = [];
    [EnumDataType(typeof(Priority))] public Priority Priority { get; set; }
    public bool CarryOver { get; set; }
}

public sealed class RoutineInput
{
    [Required, StringLength(180)] public string Title { get; set; } = "";
    [Range(1, int.MaxValue)] public int CategoryId { get; set; }
    public int? ProjectId { get; set; }
    public WeekDays[] Days { get; set; } = [];
    public TimeOnly Begins { get; set; }
    public TimeOnly Ends { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveThrough { get; set; }
    public bool Locked { get; set; }
    [Range(0, 1440)] public int? ReminderMinutes { get; set; }
}

public static class PlanningWeek
{
    public static readonly (WeekDays Day, string Label)[] Days =
        [(WeekDays.Monday, "Thứ Hai"), (WeekDays.Tuesday, "Thứ Ba"), (WeekDays.Wednesday, "Thứ Tư"),
         (WeekDays.Thursday, "Thứ Năm"), (WeekDays.Friday, "Thứ Sáu"), (WeekDays.Saturday, "Thứ Bảy"), (WeekDays.Sunday, "Chủ Nhật")];

    public static DateOnly Monday(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
    public static WeekDays Flag(DateOnly day) => Days[((int)day.DayOfWeek + 6) % 7].Day;
    public static WeekDays Combine(IEnumerable<WeekDays> days) => days.Aggregate(WeekDays.None, (result, day) => result | day);
    public static bool ValidDate(DateOnly day) => day.Year is >= 2000 and <= 2100;
}
