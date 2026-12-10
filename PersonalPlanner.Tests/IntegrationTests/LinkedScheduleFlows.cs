
using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;
using PersonalPlanner.Infrastructure.Services;
using Xunit;
using static PersonalPlanner.Tests.IntegrationTests.WebFlows;

namespace PersonalPlanner.Tests.IntegrationTests;

public sealed class LinkedScheduleFlows(PlannerFactory factory) : IClassFixture<PlannerFactory>
{
    private const string Zone = "Asia/Ho_Chi_Minh";
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public async Task Admin_can_open_provider_settings()
    {
        using var browser = factory.Client(true);
        await CookieLogin(browser, "testadmin", factory.AdminPassword);
        var html = WebUtility.HtmlDecode(await browser.GetStringAsync("/admin/ai"));
        Assert.Contains("Cài đặt AI", html);
        Assert.Contains("OpenRouter", html);
    }

    [Fact]
    public async Task Multiple_sessions_share_project_checks_and_actual_minutes_are_credited_once()
    {
        using var api = factory.Client();
        using var browser = factory.Client(true);
        var user = User();
        await RegisterAndAuth(api, user);
        await CookieLogin(browser, user.Username, user.Password);
        using var scope = factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<PlannerDb>();
        var owner = await db.Users.Where(x => x.UserName == user.Username).Select(x => x.Id).SingleAsync();
        var day = PlannerTime.Today(Zone);
        var category = await db.Categories.FirstAsync(x => x.UserId == owner);
        var project = new PersonalProject { Name = "Bài tập", UserId = owner, CategoryId = category.Id, Start = day, Due = day.AddDays(3) };
        var one = new ProjectTask { Title = "Đọc", Minutes = 60, Due = day, Checklist = [new() { Text = "Đọc mục 1" }, new() { Text = "Thực hành" }] };
        var two = new ProjectTask { Title = "Viết", Minutes = 60, Due = day };
        project.Tasks.AddRange([one, two]);
        var goal = new Goal { Title = "Hoàn thành bài tập", Metric = GoalMetric.CompletedTasks, Target = 2, UserId = owner,
            StartsOn = day.ToDateTime(TimeOnly.MinValue), DueOn = day.AddDays(3).ToDateTime(TimeOnly.MinValue) };
        db.AddRange(project, goal);
        await db.SaveChangesAsync(Ct);
        db.GoalProjects.Add(new() { UserId = owner, GoalId = goal.Id, ProjectId = project.Id });
        var start = PlannerTime.Day(day, Zone).Start;
        var first = new ScheduleItem { UserId = owner, CategoryId = category.Id, ProjectId = project.Id, Title = "Ca 1",
            StartsAt = start, EndsAt = start.AddMinutes(60), ActualMinutes = 31, State = TaskState.Completed };
        var second = new ScheduleItem { UserId = owner, CategoryId = category.Id, ProjectId = project.Id, Title = "Ca 2",
            StartsAt = start.AddHours(2), EndsAt = start.AddHours(3), ActualMinutes = 29 };
        db.AddRange(first, second);
        await db.SaveChangesAsync(Ct);
        var schedules = sp.GetRequiredService<PlannerSchedules>();
        await schedules.AssignAsync(owner, first.Id, one.Id, 30, false, Ct);
        await schedules.AssignAsync(owner, first.Id, two.Id, 30, false, Ct);
        await schedules.AssignAsync(owner, second.Id, one.Id, 60, false, Ct);
        var progress = sp.GetRequiredService<ProgressTracking>();
        await progress.SetCheckAsync(owner, first.Id, one.Checklist[0].Id, true, Ct);
        await progress.SetCheckAsync(owner, first.Id, one.Checklist[0].Id, true, Ct);
        var data = await progress.ProjectAsync(owner, project.Id, Ct);
        Assert.Equal(50, data[one.Id].ContentPercent);
        Assert.Equal(2, data[one.Id].Sessions.Count);
        Assert.Equal(60, data.Values.Sum(x => x.Actual));
        var service = sp.GetRequiredService<Productivity>();
        Assert.Equal(0, (await service.Goals(owner).AsNoTracking().SingleAsync(x => x.Id == goal.Id)).Actual);
        Assert.True((await schedules.FindAsync(owner, second.Id, Ct))!.Assignments.Single().Task.Checklist.Single(x => x.Text == "Đọc mục 1").Done);
        var fullPage = await browser.GetStringAsync($"/schedule/details/{first.Id}");
        var panel = await browser.GetStringAsync($"/schedule/details/{first.Id}?panel=true");
        Assert.Contains("id=\"task-detail-content\"", panel);
        Assert.Contains("name=\"__RequestVerificationToken\"", panel);
        Assert.DoesNotContain("data-task-drawer", panel);
        Assert.True(panel.Length < fullPage.Length);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync($"/projects/{project.Id}")).StatusCode);
        var denied = await browser.GetAsync("/admin/ai");
        Assert.Equal(HttpStatusCode.Found, denied.StatusCode);
        Assert.Contains("denied", denied.Headers.Location!.OriginalString, StringComparison.OrdinalIgnoreCase);
        await Assert.ThrowsAsync<PlannerException>(() => progress.SetCheckAsync("outsider", first.Id, one.Checklist[0].Id, false, Ct));
        await progress.SetCheckAsync(owner, second.Id, one.Checklist[1].Id, true, Ct);
        await sp.GetRequiredService<Projects>().SetCompletionAsync(owner, project.Id, "task", one.Id, true, Ct);
        Assert.Equal(1, (await service.Goals(owner).AsNoTracking().SingleAsync(x => x.Id == goal.Id)).Actual);
        await schedules.DeleteAsync(owner, first.Id, Ct);
        Assert.Equal(2, await db.ProjectTasks.CountAsync(x => x.ProjectId == project.Id));
    }

    [Fact]
    public async Task Project_plan_respects_busy_time_budget_owner_and_confirmation_is_idempotent()
    {
        using var api = factory.Client();
        using var browser = factory.Client(true);
        var user = User();
        await RegisterAndAuth(api, user);
        await CookieLogin(browser, user.Username, user.Password);
        using var scope = factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<PlannerDb>();
        var owner = await db.Users.Where(x => x.UserName == user.Username).Select(x => x.Id).SingleAsync();
        var category = await db.Categories.FirstAsync(x => x.UserId == owner);
        var day = PlannerTime.Today(Zone).AddDays(1);
        var task = new ProjectTask { Title = "Nhiệm vụ hợp lệ", Minutes = 90, Due = day };
        var dependent = new ProjectTask { Title = "Nhiệm vụ phụ thuộc", Minutes = 90, Due = day };
        var tomorrow = new ProjectTask { Title = "Nhiệm vụ của ngày sau", Minutes = 20, Due = day.AddDays(1) };
        var project = new PersonalProject { Name = "Kế hoạch", UserId = owner, CategoryId = category.Id, Start = day,
            Due = day.AddDays(5), Tasks = [task, dependent, tomorrow], Budget = new() { Days = WeekDays.EveryDay, Minimum = 60, Desired = 75, Maximum = 90, Weekly = 200 } };
        var other = new PersonalProject { Name = "Dự án khác", UserId = owner, CategoryId = category.Id, Start = day,
            Due = day.AddDays(5), Tasks = [new() { Title = "Nhiệm vụ dự án khác", Minutes = 20, Due = day }] };
        db.AddRange(project, other);
        await db.SaveChangesAsync(Ct);
        dependent.PrerequisiteId = task.Id;
        await db.SaveChangesAsync(Ct);
        var routines = sp.GetRequiredService<WeeklyRoutines>();
        await routines.SaveAsync(owner, Zone, 0, new() { Title = "Lịch cố định", CategoryId = category.Id,
            Begins = new(8, 30), Ends = new(9, 30), EffectiveFrom = day, Days = [PlanningWeek.Flag(day)], Locked = true }, null, Ct);
        var ai = sp.GetRequiredService<AiSchedules>();
        var path = $"/projects/{project.Id}?day={day:yyyy-MM-dd}";
        var projectHtml = WebUtility.HtmlDecode(await browser.GetStringAsync(path));
        Assert.Contains("Xếp lịch ngày đã chọn", projectHtml);
        Assert.Contains($"formaction=\"/projects/{project.Id}/schedule-day\"", projectHtml);
        Assert.Contains($"formaction=\"/projects/{project.Id}/daily-tasks\"", projectHtml);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(projectHtml, "name=\"day\""));
        var token = await Csrf(browser, path);
        var response = await browser.PostAsync($"/projects/{project.Id}/schedule-day", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["day"] = $"{day:yyyy-MM-dd}", ["__RequestVerificationToken"] = token }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var draftId = Guid.Parse(response.Headers.Location!.OriginalString.Split('/').Last());
        Assert.False(await db.ScheduleTasks.AnyAsync(x => x.UserId == owner));
        var preview = await ai.PreviewAsync(owner, draftId, Ct);
        Assert.Equal("Local", preview.Source);
        Assert.True(preview.Document.ScheduleItems.Length > 1);
        Assert.Equal(90, preview.Document.ScheduleItems.Sum(x => x.DurationMinutes));
        Assert.All(preview.Document.ScheduleItems, x =>
        {
            Assert.Equal(task.Title, x.Title);
            Assert.True(AiDocuments.ReadTime(x.EndAt).TimeOfDay <= new TimeSpan(8, 30, 0) ||
                AiDocuments.ReadTime(x.StartAt).TimeOfDay >= new TimeSpan(9, 30, 0));
        });
        await Assert.ThrowsAsync<PlannerException>(() => ai.ConfirmAsync("outsider", preview.Id, "merge", Ct));
        await Assert.ThrowsAsync<PlannerException>(() => ai.PlanProjectsAsync(owner, Zone, day, Ct, task: int.MaxValue));
        Assert.True((await ai.ConfirmAsync(owner, preview.Id, "merge", Ct)).SavedCount > 1);
        Assert.True((await ai.ConfirmAsync(owner, preview.Id, "merge", Ct)).AlreadyConfirmed);
        Assert.Equal(90, await db.ScheduleTasks.Where(x => x.UserId == owner && x.ProjectTaskId == task.Id).SumAsync(x => x.PlannedMinutes));
    }

    [Fact]
    public async Task Carryover_preserves_the_original_task_and_study_notes_are_cached()
    {
        using var api = factory.Client();
        var user = User();
        await RegisterAndAuth(api, user);
        using var scope = factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<PlannerDb>();
        var owner = await db.Users.Where(x => x.UserName == user.Username).Select(x => x.Id).SingleAsync();
        var category = await db.Categories.FirstAsync(x => x.UserId == owner && x.Kind == CategoryKind.Study);
        var today = PlannerTime.Today(Zone);
        var past = today.AddDays(-1);
        var task = new ProjectTask { Title = "Ôn bài", Minutes = 60, Due = past, Checklist = [new() { Text = "Ôn chương 2" }] };
        var project = new PersonalProject { Name = "Học", UserId = owner, CategoryId = category.Id, Start = past,
            Due = today.AddDays(8), Tasks = [task] };
        db.Projects.Add(project);
        await db.SaveChangesAsync(Ct);
        var starts = PlannerTime.ToUtc(past.ToDateTime(new TimeOnly(12, 0)), Zone);
        var source = new ScheduleItem { Title = task.Title, CategoryId = category.Id, UserId = owner, ProjectId = project.Id,
            StartsAt = starts, EndsAt = starts.AddHours(1), ActualMinutes = 25 };
        source.Allocate(project.Id, task.Id, 60);
        db.ScheduleItems.Add(source);
        await db.SaveChangesAsync(Ct);
        var backlog = sp.GetRequiredService<Backlog>();
        var preview = await backlog.PreviewAsync(owner, Zone, source.Id, today.AddDays(1), "today", Ct);
        Assert.Equal(35, preview.Planned);
        await backlog.ApplyAsync(owner, Zone, source.Id, today.AddDays(1), "today", Ct, preview.Signature);
        await Assert.ThrowsAsync<PlannerException>(() => backlog.ApplyAsync(owner, Zone, source.Id, today.AddDays(1), "today", Ct));
        var carried = await db.ScheduleItems.AsNoTracking().Include(x => x.Assignments).SingleAsync(x => x.CarryOverFromId == source.Id);
        Assert.Equal(task.Id, Assert.Single(carried.Assignments).ProjectTaskId);
        Assert.Equal(35, carried.Assignments[0].PlannedMinutes);
        Assert.Equal(1, await db.ProjectTasks.CountAsync(x => x.ProjectId == project.Id));

        var ai = sp.GetRequiredService<AiSchedules>();
        await ai.PrepareStudyAsync(owner, Zone, carried.Id, Ct);
        await ai.PrepareStudyAsync(owner, Zone, carried.Id, Ct);
        Assert.NotNull(await ai.StudyContentAsync(owner, carried.Id, Ct));
        Assert.Null(await ai.StudyContentAsync("outsider", carried.Id, Ct));
        Assert.Equal(1, await db.AiHistory.CountAsync(x => x.UserId == owner));
    }
}
