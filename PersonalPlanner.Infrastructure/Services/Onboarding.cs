using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Services;

public sealed class SetupAnswers
{
    public string? Goal { get; set; }
    public string? AdditionalGoals { get; set; }
    public DateOnly? Deadline { get; set; }
    public string? Level { get; set; }
    public string? Outcome { get; set; }
    public Priority Priority { get; set; }
    public string? Project { get; set; }
    public string? AdditionalProjects { get; set; }
    public string? Category { get; set; }
    public CategoryKind CategoryKind { get; set; }
    public int Daily { get; set; }
    public int WeeklyHours { get; set; }
    public TimeOnly? Wake { get; set; }
    public TimeOnly? Sleep { get; set; }
    public string? Routine { get; set; }
    public TimeOnly? Begins { get; set; }
    public TimeOnly? Ends { get; set; }
    public WeekDays[] Days { get; set; } = [];
    public string? Milestone { get; set; }
    public string? Tasks { get; set; }
}

public sealed record SetupPage(int Step, int Revision, bool Completed, bool Deferred, SetupAnswers Answers);

public sealed class Onboarding(PlannerDb db, AiSchedules ai, WeeklyRoutines routines)
{
    public Task<bool> HasStartedAsync(string owner, CancellationToken ct) =>
        db.OnboardingStates.AnyAsync(x => x.UserId == owner, ct);
    public async Task<SetupPage> ReadAsync(string owner, CancellationToken ct)
    {
        var state = await db.OnboardingStates.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == owner, ct) ?? new();
        return new(state.Step, state.Revision, state.CompletedAt.HasValue, state.Deferred, Decode(state));
    }

    public async Task ChangeAsync(string owner, string zone, int revision, string action, SetupAnswers input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var row = await db.OnboardingStates.SingleOrDefaultAsync(x => x.UserId == owner, ct);
        if (row is null) db.OnboardingStates.Add(row = new OnboardingState { UserId = owner });
        if (row.Revision != revision) throw new PlannerException("Thiết lập vừa thay đổi ở một tab khác.", 409);
        if (row.CompletedAt.HasValue) throw new PlannerException("Thiết lập đã hoàn tất. Bạn có thể chỉnh dự án và sở thích riêng.", 409);
        var answers = Decode(row);
        var today = PlannerTime.Today(zone);
        switch (action)
        {
            case "later": row.Deferred = true; break;
            case "back": row.Step = Math.Max(1, row.Step - 1); break;
            case "next" when row.Step < 6:
                Merge(answers, input, row.Step, today);
                row.Step++;
                row.Deferred = false;
                break;
            case "confirm" when row.Step == 6:
                await CompleteAsync(owner, answers, today, zone, ct);
                row.CompletedAt = DateTime.UtcNow;
                break;
            default: throw new PlannerException("Thao tác thiết lập không hợp lệ.");
        }
        row.AnswersJson = JsonSerializer.Serialize(answers, AiDocuments.Json);
        row.Revision++;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task SuggestAsync(string owner, string zone, int revision, CancellationToken ct)
    {
        var page = await ReadAsync(owner, ct);
        if (page.Revision != revision || page.Step is not (2 or 5) || page.Completed)
            throw new PlannerException("Chỉ đề xuất ở bước chọn dự án hoặc xây dựng lộ trình.", 409);
        var today = PlannerTime.Today(zone);
        var answers = page.Answers;
        var prompt = page.Step == 2 ? $"""
            Đề xuất dự án theo mục tiêu {answers.Goal}, trình độ {answers.Level}, hạn {answers.Deadline} và kết quả {answers.Outcome}.
            Trong JSON ngày {today:yyyy-MM-dd}, mỗi scheduleItem đại diện một dự án, title là tên dự án và category là danh mục phân loại.
            Đề xuất tối đa ba dự án. Dự án ưu tiên đứng đầu. Giờ trong JSON chỉ phục vụ schema.
            """ : $"""
            Đề xuất một cột mốc đầu tiên và 3–5 nhiệm vụ có thể kiểm tra cho mục tiêu {answers.Goal}.
            Dự án {answers.Project}, trình độ {answers.Level}, kết quả {answers.Outcome}, hạn {answers.Deadline}.
            Người dùng có {answers.Daily} phút mỗi ngày và {answers.WeeklyHours} giờ mỗi tuần.
            Đặt cột mốc trong title và dùng tiêu đề các scheduleItems hoặc topic cho nhiệm vụ.
            Dùng ngày {today:yyyy-MM-dd} để trả JSON đúng schema; các giờ trong JSON chỉ mang tính kỹ thuật.
            """;
        var proposal = await ai.GenerateAsync(owner, zone, new GenerateInput { Date = today, Prompt = prompt }, ct, setupProposal: true);
        var names = proposal.Document.ScheduleItems.SelectMany(x => x.Topics.Length > 0 ? x.Topics.Select(t => t.Title) : [x.Title])
            .Distinct().Take(5).Select(x => Trim(x, 180));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        var row = await db.OnboardingStates.SingleAsync(x => x.UserId == owner, ct);
        if (row.Revision != revision) throw new PlannerException("Thiết lập vừa được cập nhật.", 409);
        if (page.Step == 2)
        {
            var first = proposal.Document.ScheduleItems[0];
            if (string.IsNullOrWhiteSpace(answers.Project)) answers.Project = Trim(first.Title, 140);
            if (string.IsNullOrWhiteSpace(answers.Category))
            {
                answers.Category = Trim(first.Category, 80);
                answers.CategoryKind = AiDocuments.Kind(first.Type);
            }
            if (string.IsNullOrWhiteSpace(answers.AdditionalProjects))
                answers.AdditionalProjects = string.Join("\n", proposal.Document.ScheduleItems.Skip(1).Take(2).Select(x => Trim(x.Title, 140)));
        }
        else
        {
            answers.Milestone = Trim(proposal.Document.Title, 180);
            answers.Tasks = string.Join("\n", names);
        }
        row.AnswersJson = JsonSerializer.Serialize(answers, AiDocuments.Json);
        row.Revision++;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task SavePreferencesAsync(string owner, SetupAnswers answers, CancellationToken ct)
    {
        ValidateHours(answers);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("planner:" + owner, ct);
        await SetPreferencesAsync(owner, answers, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private async Task CompleteAsync(string owner, SetupAnswers answers, DateOnly today, string zone, CancellationToken ct)
    {
        var deadline = answers.Deadline!.Value;
        var start = deadline < today ? deadline : today;
        var category = await db.Categories.SingleOrDefaultAsync(x => x.UserId == owner && x.Name == answers.Category, ct);
        if (category is null) db.Categories.Add(category = new Category { UserId = owner, Name = answers.Category!, Kind = answers.CategoryKind });
        var goalNames = Gather(answers.Goal, answers.AdditionalGoals);
        var goals = goalNames.Select(title => new Goal { UserId = owner, Title = title, Description = answers.Outcome ?? "",
            StartsOn = start.ToDateTime(TimeOnly.MinValue), DueOn = deadline.ToDateTime(TimeOnly.MinValue),
            Metric = GoalMetric.Milestones, Period = GoalPeriod.Custom, Target = 1 }).ToArray();
        db.Goals.AddRange(goals);
        await db.SaveChangesAsync(ct);
        var primary = new PersonalProject { UserId = owner, Category = category, Name = answers.Project!, Start = start, Due = deadline,
            Level = answers.Level ?? "", Outcome = answers.Outcome ?? "", Priority = answers.Priority,
            Goals = goals.Select(goal => new GoalProject { UserId = owner, GoalId = goal.Id }).ToList(),
            Budget = new TimeBudget { Minimum = answers.Daily, Desired = answers.Daily, Maximum = Math.Max(answers.Daily, answers.WeeklyHours * 60 / 7),
                Weekly = answers.WeeklyHours * 60, Days = WeekDays.EveryDay, CarryOver = true, Priority = answers.Priority } };
        db.Projects.Add(primary);
        foreach (var name in Gather(null, answers.AdditionalProjects).Where(x => !x.Equals(primary.Name, StringComparison.OrdinalIgnoreCase)))
            db.Projects.Add(new PersonalProject { UserId = owner, Category = category, Name = name, Start = start, Due = deadline,
                Priority = answers.Priority, Goals = [new GoalProject { UserId = owner, GoalId = goals[0].Id }] });
        await db.SaveChangesAsync(ct);
        if (!string.IsNullOrWhiteSpace(answers.Routine))
        {
            var routine = new WeeklyRoutine { UserId = owner, Category = category, ProjectId = primary.Id,
                Title = answers.Routine, Begins = answers.Begins!.Value, Ends = answers.Ends!.Value,
                Days = PlanningWeek.Combine(answers.Days), EffectiveFrom = today, Locked = true };
            await routines.AssertRoutineFitsAsync(routine, zone, ct);
            db.WeeklyRoutines.Add(routine);
        }
        if (!string.IsNullOrWhiteSpace(answers.Milestone))
        {
            var milestone = new ProjectMilestone { ProjectId = primary.Id, Title = answers.Milestone, Due = deadline };
            db.ProjectMilestones.Add(milestone);
            await db.SaveChangesAsync(ct);
            int? previous = null;
            foreach (var title in Gather(null, answers.Tasks, 10, 180))
            {
                var task = new ProjectTask { ProjectId = primary.Id, MilestoneId = milestone.Id, PrerequisiteId = previous,
                    Title = title, Minutes = Math.Max(15, Math.Min(90, answers.Daily)), Due = deadline };
                db.ProjectTasks.Add(task);
                await db.SaveChangesAsync(ct);
                previous = task.Id;
            }
        }
        await SetPreferencesAsync(owner, answers, ct);
    }

    private async Task SetPreferencesAsync(string owner, SetupAnswers input, CancellationToken ct)
    {
        var preferences = await db.PersonalPreferences.SingleOrDefaultAsync(x => x.UserId == owner, ct);
        if (preferences is null) db.PersonalPreferences.Add(preferences = new PersonalPreferences { UserId = owner });
        (preferences.Wake, preferences.Sleep, preferences.DailyMinutes, preferences.WeeklyMinutes) =
            (input.Wake, input.Sleep, input.Daily, input.WeeklyHours * 60);
    }

    private static void Merge(SetupAnswers answers, SetupAnswers input, int step, DateOnly today)
    {
        switch (step)
        {
            case 1:
                if (string.IsNullOrWhiteSpace(input.Goal) || input.Deadline is not DateOnly deadline ||
                    !PlanningWeek.ValidDate(deadline) || deadline < today || !Enum.IsDefined(input.Priority))
                    throw new PlannerException("Nhập mục tiêu và hạn hoàn thành hợp lệ.", field: "Deadline");
                answers.Goal = Trim(input.Goal, 140);
                answers.AdditionalGoals = string.Join("\n", Gather(null, input.AdditionalGoals));
                answers.Deadline = deadline;
                answers.Level = Trim(input.Level, 140);
                answers.Outcome = Trim(input.Outcome, 600);
                answers.Priority = input.Priority;
                break;
            case 2:
                if (string.IsNullOrWhiteSpace(input.Project) || string.IsNullOrWhiteSpace(input.Category) || !Enum.IsDefined(input.CategoryKind))
                    throw new PlannerException("Nhập tên dự án và danh mục.", field: "Category");
                answers.Project = Trim(input.Project, 140);
                answers.AdditionalProjects = string.Join("\n", Gather(null, input.AdditionalProjects));
                answers.Category = Trim(input.Category, 80);
                answers.CategoryKind = input.CategoryKind;
                break;
            case 3:
                ValidateHours(input);
                (answers.Wake, answers.Sleep, answers.Daily, answers.WeeklyHours) = (input.Wake, input.Sleep, input.Daily, input.WeeklyHours);
                break;
            case 4:
                answers.Routine = Trim(input.Routine, 180);
                var days = PlanningWeek.Combine(input.Days);
                if (answers.Routine.Length > 0 && (!input.Begins.HasValue || !input.Ends.HasValue || input.Begins == input.Ends ||
                    days == WeekDays.None || (days & ~WeekDays.EveryDay) != 0))
                    throw new PlannerException("Lịch cố định cần đủ thứ và khung giờ.", field: "Ends");
                (answers.Begins, answers.Ends, answers.Days) = (input.Begins, input.Ends, input.Days);
                break;
            case 5:
                answers.Milestone = Trim(input.Milestone, 180);
                answers.Tasks = string.Join("\n", Gather(null, input.Tasks, 10, 180));
                if (answers.Tasks.Length > 0 && answers.Milestone.Length == 0)
                    throw new PlannerException("Đặt tên cột mốc cho các nhiệm vụ đã nhập.", field: "Milestone");
                break;
        }
    }

    private static void ValidateHours(SetupAnswers input)
    {
        if (input.Daily is < 0 or > 1440 || input.WeeklyHours is < 0 or > 168 ||
            input.Wake >= input.Sleep || input.Wake.HasValue && input.Sleep.HasValue && (input.Sleep.Value - input.Wake.Value).TotalMinutes < input.Daily)
            throw new PlannerException("Kiểm tra quỹ phút/ngày, giờ/tuần và khung giờ thức.", field: "Sleep");
    }

    private static SetupAnswers Decode(OnboardingState state) => JsonSerializer.Deserialize<SetupAnswers>(state.AnswersJson, AiDocuments.Json) ?? new();
    private static string[] Gather(string? first, string? lines, int max = 4, int size = 140) =>
        (lines ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Prepend(first ?? "").Where(x => x.Length > 0).Select(x => Trim(x, size)).Distinct(StringComparer.OrdinalIgnoreCase).Take(max).ToArray();
    private static string Trim(string? value, int length)
    {
        var text = value?.Trim() ?? "";
        return text[..Math.Min(text.Length, length)];
    }
}
