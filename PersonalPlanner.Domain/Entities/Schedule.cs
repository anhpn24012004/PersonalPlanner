namespace PersonalPlanner.Domain.Entities;

public enum CategoryKind { Study, Work, Rest, Sleep, Personal }
public enum TaskState { Pending, Active, Paused, Completed, Overdue, Skipped, Deferred }
public enum Priority { Normal, Low, High, Critical }
public enum RepeatInterval { None, Daily, Weekly, Monthly }
public enum ChecklistKind { Task, Topic, Exercise, Knowledge }

public sealed class Category
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public string Description { get; set; } = "";
    public string Level { get; set; } = "";
    public string Objective { get; set; } = "";
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#A0A0A0";
    public string Icon { get; set; } = "•";
    public CategoryKind Kind { get; set; }
}

public sealed class ScheduleItem
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Details { get; set; } = "";
    public string? Color { get; set; }
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
    public int ActualMinutes { get; set; }
    public int? ManualActualMinutes { get; set; }
    public int FocusMinutes { get; set; }
    public int? ProjectId { get; set; }
    public int? ProjectTaskId { get; set; }
    public int? CarryOverFromId { get; set; }
    public TaskState State { get; set; }
    public Priority Priority { get; set; }
    public DateTime? ReminderAt { get; set; }
    public DateTime? ReminderShownAt { get; set; }
    public RepeatInterval Repeat { get; set; }
    public DateTime? RepeatUntil { get; set; }
    public int? SeriesId { get; set; }
    public DateTime? OccurrenceDate { get; set; }
    public bool IsDeleted { get; set; }
    public StudySession? Study { get; set; }
    public List<ChecklistItem> Checklist { get; set; } = [];
    public List<LearningResource> Resources { get; set; } = [];
    public List<ScheduleTask> Assignments { get; set; } = [];

    public void Allocate(int project, int task, int minutes) => Assignments.Add(new ScheduleTask
    {
        UserId = UserId, ProjectId = project, ProjectTaskId = task, PlannedMinutes = minutes,
        SortOrder = Assignments.Count == 0 ? 0 : Assignments.Max(x => x.SortOrder) + 1
    });

    public int PlannedMinutes => (int)(EndsAt - StartsAt).TotalMinutes;
    public bool IsOpen => State is not (TaskState.Completed or TaskState.Skipped);
    public string DisplayColor => Color ?? Category?.Color ?? "#A0A0A0";
    public int Progress => Checklist.Count == 0
        ? State == TaskState.Completed ? 100 : 0
        : 100 * Checklist.Count(x => x.IsDone) / Checklist.Count;

    public TaskState StatusAt(DateTime now) => IsOpen && State != TaskState.Deferred && EndsAt <= now
        ? TaskState.Overdue : State;

    public int MinutesWithin(DateTime from, DateTime through)
    {
        var start = StartsAt > from ? StartsAt : from;
        var end = EndsAt < through ? EndsAt : through;
        return Math.Max(0, (int)(end - start).TotalMinutes);
    }
}

public sealed class StudySession
{
    public int ScheduleItemId { get; set; }
    public string Objective { get; set; } = "";
    public string Theory { get; set; } = "";
    public string Examples { get; set; } = "";
    public string SampleCode { get; set; } = "";
    public string CodeLanguage { get; set; } = "C#";
    public string Mistakes { get; set; } = "";
    public string ReviewNotes { get; set; } = "";
    public int Understanding { get; set; }
}

public sealed class ChecklistItem
{
    public int Id { get; set; }
    public int ScheduleItemId { get; set; }
    public string Text { get; set; } = "";
    public ChecklistKind Kind { get; set; }
    public int? PlannedMinutes { get; set; }
    public int Position { get; set; }
    public bool IsDone { get; set; }
    public int? ParentId { get; set; }
    public string Theory { get; set; } = "";
    public string Example { get; set; } = "";
    public string CodeLanguage { get; set; } = "";
    public string Code { get; set; } = "";
    public List<ChecklistItem> Children { get; set; } = [];
}

public sealed class LearningResource
{
    public int Id { get; set; }
    public int ScheduleItemId { get; set; }
    public string Name { get; set; } = "";
    public string Location { get; set; } = "";
    public bool IsFile { get; set; }
}

public sealed class ScheduleTemplate
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public string Name { get; set; } = "";
    public List<ScheduleTemplateItem> Items { get; set; } = [];
}

public sealed class ScheduleTemplateItem
{
    public int Id { get; set; }
    public int ScheduleTemplateId { get; set; }
    public string ItemJson { get; set; } = "";
}
