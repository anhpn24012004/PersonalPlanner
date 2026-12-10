namespace PersonalPlanner.Domain.Entities;

public static class ProgressRules
{
    public static int TaskPercent(ProjectTask task) => task.Completed ? 100 : task.Checklist.Count == 0 ? 0
        : 100 * task.Checklist.Count(x => x.Done) / task.Checklist.Count;

    public static int ContentPercent(IEnumerable<ProjectTask> tasks)
    {
        var values = tasks.Select(TaskPercent).ToArray();
        return values.Length == 0 ? 0 : values.Sum() / values.Length;
    }

    public static int CreditedMinutes(ScheduleItem schedule, int taskId)
    {
        var ordered = schedule.Assignments.OrderBy(x => x.SortOrder).ThenBy(x => x.ProjectTaskId).ToArray();
        var total = ordered.Sum(x => x.PlannedMinutes);
        if (total == 0) return schedule.ProjectTaskId == taskId ? schedule.ActualMinutes : 0;
        var before = 0;
        foreach (var link in ordered)
        {
            var after = before + link.PlannedMinutes;
            if (link.ProjectTaskId == taskId)
                return (int)((long)schedule.ActualMinutes * after / total - (long)schedule.ActualMinutes * before / total);
            before = after;
        }
        return 0;
    }
}
