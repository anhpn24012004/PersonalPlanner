using System.ComponentModel.DataAnnotations;
using PersonalPlanner.Domain.Entities;

namespace PersonalPlanner.Application.Models;

public sealed class GoalInput
{
    [Required, StringLength(200)] public string Title { get; set; } = "";
    [StringLength(4000)] public string? Description { get; set; }
    public int? CategoryId { get; set; }
    [Required] public DateOnly? Start { get; set; }
    [Required] public DateOnly? Due { get; set; }
    [Range(1, 1000000)] public int Target { get; set; } = 60;
    [EnumDataType(typeof(GoalMetric))] public GoalMetric Metric { get; set; }
    [EnumDataType(typeof(GoalPeriod))] public GoalPeriod Period { get; set; }
    [StringLength(4000)] public string? Milestones { get; set; }
    public List<int> LinkedItems { get; set; } = [];
}

public sealed class ReviewInput
{
    [Required] public DateOnly? Day { get; set; }
    [Range(0, 10)] public int Focus { get; set; } = 5;
    [Range(0, 10)] public int Energy { get; set; } = 5;
    [Range(0, 10)] public int Understanding { get; set; } = 5;
    [Range(0, 10)] public int Satisfaction { get; set; } = 5;
    [StringLength(4000)] public string? Learned { get; set; }
    [StringLength(4000)] public string? Unclear { get; set; }
    [StringLength(4000)] public string? Mistakes { get; set; }
    [StringLength(4000)] public string? Vocabulary { get; set; }
    [StringLength(4000)] public string? Distractions { get; set; }
    [StringLength(4000)] public string? Improvements { get; set; }
    [StringLength(4000)] public string? ToReview { get; set; }
    public Dictionary<int, int> Scores { get; set; } = [];
}

public sealed record FocusInput([Required, StringLength(20)] string Mode,
    [Range(1, 720)] int? Minutes, [Range(0, 120)] int? BreakMinutes, int? ScheduleItemId);
