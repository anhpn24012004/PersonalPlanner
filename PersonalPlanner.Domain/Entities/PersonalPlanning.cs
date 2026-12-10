namespace PersonalPlanner.Domain.Entities;

public enum ProjectStatus { Active, Paused, Completed, Archived }

[Flags]
public enum WeekDays { None = 0, Monday = 1, Tuesday = 2, Wednesday = 4, Thursday = 8, Friday = 16, Saturday = 32, Sunday = 64, EveryDay = 127 }

public sealed class PersonalProject
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Level { get; set; } = "";
    public string Outcome { get; set; } = "";
    public DateOnly Start { get; set; }
    public DateOnly Due { get; set; }
    public Priority Priority { get; set; }
    public ProjectStatus Status { get; set; }
    public TimeBudget? Budget { get; set; }
    public List<GoalProject> Goals { get; set; } = [];
    public List<ProjectMilestone> Milestones { get; set; } = [];
    public List<ProjectTask> Tasks { get; set; } = [];
    public List<ScheduleItem> ScheduledItems { get; set; } = [];
}

public sealed class GoalProject
{
    public string UserId { get; set; } = "";
    public int GoalId { get; set; }
    public int ProjectId { get; set; }
    public Goal Goal { get; set; } = null!;
    public PersonalProject Project { get; set; } = null!;
}

public sealed class ProjectMilestone
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public string Title { get; set; } = "";
    public DateOnly Due { get; set; }
    public bool Completed { get; set; }
}

public sealed class ProjectTask
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public int? MilestoneId { get; set; }
    public int? PrerequisiteId { get; set; }
    public string Title { get; set; } = "";
    public string Outcome { get; set; } = "";
    public int Minutes { get; set; }
    public DateOnly Due { get; set; }
    public Priority Priority { get; set; }
    public bool Completed { get; set; }
    public List<ProjectCheck> Checklist { get; set; } = [];
    public List<ScheduleTask> Assignments { get; set; } = [];
}

public enum ExecutionStatus { Planned, InProgress, Finished, Deferred, Skipped }

public sealed class ScheduleTask
{
    public string UserId { get; set; } = "";
    public int ScheduleItemId { get; set; }
    public ScheduleItem Schedule { get; set; } = null!;
    public int ProjectTaskId { get; set; }
    public ProjectTask Task { get; set; } = null!;
    public int ProjectId { get; set; }
    public int PlannedMinutes { get; set; }
    public int SortOrder { get; set; }

    public ExecutionStatus ExecutionStatus => Schedule.State switch
    {
        TaskState.Active or TaskState.Paused => ExecutionStatus.InProgress,
        TaskState.Completed => ExecutionStatus.Finished,
        TaskState.Deferred => ExecutionStatus.Deferred,
        TaskState.Skipped => ExecutionStatus.Skipped,
        _ => ExecutionStatus.Planned
    };
}

public sealed class ProjectCheck
{
    public int Id { get; set; }
    public int ProjectTaskId { get; set; }
    public string Text { get; set; } = "";
    public bool Done { get; set; }
}

public sealed class TimeBudget
{
    public int ProjectId { get; set; }
    public int Minimum { get; set; }
    public int Desired { get; set; }
    public int Maximum { get; set; }
    public int Weekly { get; set; }
    public WeekDays Days { get; set; }
    public Priority Priority { get; set; }
    public bool CarryOver { get; set; }
    public List<TimeBudgetOverride> Overrides { get; set; } = [];
}

public sealed class TimeBudgetOverride
{
    public int ProjectId { get; set; }
    public DateOnly? CalendarDate { get; set; }
    public int? Weekday { get; set; }
    public int Id { get; set; }
    public int Minimum { get; set; }
    public int Desired { get; set; }
    public int Maximum { get; set; }
}

public sealed class WeeklyRoutine
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;
    public int? ProjectId { get; set; }
    public string Title { get; set; } = "";
    public WeekDays Days { get; set; }
    public TimeOnly Begins { get; set; }
    public TimeOnly Ends { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveThrough { get; set; }
    public bool Locked { get; set; } = true;
    public int? ReminderMinutes { get; set; }
    public List<RoutineException> Exceptions { get; set; } = [];
}

public sealed class RoutineException
{
    public int WeeklyRoutineId { get; set; }
    public DateOnly Date { get; set; }
    public bool Cancelled { get; set; }
    public DateTime? StartsLocal { get; set; }
    public DateTime? EndsLocal { get; set; }
}

public sealed class PersonalPreferences
{
    public string UserId { get; set; } = "";
    public TimeOnly? Wake { get; set; }
    public TimeOnly? Sleep { get; set; }
    public int DailyMinutes { get; set; }
    public int WeeklyMinutes { get; set; }
}

public sealed class OnboardingState
{
    public string UserId { get; set; } = "";
    public int Step { get; set; } = 1;
    public int Revision { get; set; }
    public string AnswersJson { get; set; } = "{}";
    public DateTime? CompletedAt { get; set; }
    public bool Deferred { get; set; }
}
