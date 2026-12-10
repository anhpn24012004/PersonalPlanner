namespace PersonalPlanner.Domain.Entities;

public enum GoalPeriod { Day, Week, Month, Quarter, Year, Custom }
public enum GoalMetric { Minutes, CompletedTasks, Milestones }

public sealed class FocusSession
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public int? ScheduleItemId { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public DateTime? ResumedAt { get; set; }
    public int TargetSeconds { get; set; }
    public int BreakSeconds { get; set; }
    public byte[] Version { get; set; } = [];
    public int ActiveSeconds { get; set; }
    public string Mode { get; set; } = "";
}

public sealed class Goal
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public int? CategoryId { get; set; }
    public Category? Category { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public DateTime StartsOn { get; set; }
    public DateTime DueOn { get; set; }
    public GoalPeriod Period { get; set; }
    public GoalMetric Metric { get; set; }
    public int Target { get; set; } = 1;
    public List<GoalMilestone> Milestones { get; set; } = [];
    public List<GoalScheduleItem> Links { get; set; } = [];
    public List<GoalProject> ProjectLinks { get; set; } = [];

    private IEnumerable<ScheduleItem> CountableItems => Links.Select(x => x.Item).Concat(
        ProjectLinks.Where(x => x.Project != null).SelectMany(x => x.Project.ScheduledItems))
        .OfType<ScheduleItem>().Where(x => !x.IsDeleted).DistinctBy(x => x.Id);

    public int Actual => Metric switch
    {
        GoalMetric.Milestones => Milestones.Count(x => x.IsDone) +
            ProjectLinks.Where(x => x.Project != null).SelectMany(x => x.Project.Milestones).DistinctBy(x => x.Id).Count(x => x.Completed),
        GoalMetric.CompletedTasks => ProjectLinks.Where(x => x.Project != null).SelectMany(x => x.Project.Tasks)
            .Concat(Links.Select(x => x.Item).OfType<ScheduleItem>().Where(x => !x.IsDeleted)
                .SelectMany(x => x.Assignments).Select(x => x.Task).OfType<ProjectTask>())
            .DistinctBy(x => x.Id).Count(x => x.Completed)
            + CountableItems.Count(x => x.State == TaskState.Completed && x.ProjectTaskId == null && x.Assignments.Count == 0),
        _ => CountableItems.Sum(x => x.ActualMinutes)
    };
    public int Progress => (int)Math.Clamp(100.0 * Actual / Math.Max(Target, 1), 0, 100);
}

public sealed class GoalMilestone
{
    public int Id { get; set; }
    public int GoalId { get; set; }
    public string Title { get; set; } = "";
    public bool IsDone { get; set; }
}

public sealed class GoalScheduleItem
{
    public int GoalId { get; set; }
    public int ScheduleItemId { get; set; }
    public ScheduleItem? Item { get; set; }
}

public sealed class DailyReview
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public DateTime Day { get; set; }
    public int Focus { get; set; }
    public int Energy { get; set; }
    public int Understanding { get; set; }
    public int Satisfaction { get; set; }
    public string Learned { get; set; } = "";
    public string Unclear { get; set; } = "";
    public string Mistakes { get; set; } = "";
    public string Vocabulary { get; set; } = "";
    public string Distractions { get; set; } = "";
    public string Improvements { get; set; } = "";
    public string ToReview { get; set; } = "";
    public List<SubjectReview> Scores { get; set; } = [];
    public double Average => Scores.Count == 0 ? 0 : Scores.Average(x => x.Score);
}

public sealed class SubjectReview
{
    public int DailyReviewId { get; set; }
    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;
    public int Score { get; set; }
}

public sealed class AppSettings
{
    public int Id { get; set; } = 1;
    public string DisplayName { get; set; } = "Bạn";
    public bool DarkMode { get; set; }
    public bool Notifications { get; set; } = true;
    public bool MinimizeToTray { get; set; }
    public bool StartWithWindows { get; set; }
    public int PomodoroMinutes { get; set; } = 25;
    public int PomodoroBreakMinutes { get; set; } = 5;
    public int DayStartHour { get; set; } = 7;
    public string DateFormat { get; set; } = "dd/MM/yyyy";
    public bool Use24HourClock { get; set; } = true;
    public double WindowWidth { get; set; } = 1360;
    public double WindowHeight { get; set; } = 900;
}
