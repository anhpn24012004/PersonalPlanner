using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;
using PersonalPlanner.Infrastructure.Services;
using Xunit;
using static PersonalPlanner.Tests.IntegrationTests.WebFlows;

namespace PersonalPlanner.Tests.IntegrationTests;

public sealed class V3Flows(PlannerFactory factory) : IClassFixture<PlannerFactory>
{
    private const string Zone = "Asia/Ho_Chi_Minh";
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public async Task Setup_resumes_only_for_new_members_and_creates_goals_projects_and_routines()
    {
        using var api = factory.Client();
        using var browser = factory.Client(true);
        var member = User();
        await RegisterAndAuth(api, member);
        await CookieLogin(browser, member.Username, member.Password);
        Assert.Contains("Thiết lập cá nhân", WebUtility.HtmlDecode(await browser.GetStringAsync("/setup")));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
            var owner = await Owner(db, member.Username);
            var service = scope.ServiceProvider.GetRequiredService<Onboarding>();
            var page = await service.ReadAsync(owner, Ct);
            await service.ChangeAsync(owner, Zone, page.Revision, "next",
                new SetupAnswers { Goal = "Đọc tài liệu tiếng Anh", Deadline = PlannerTime.Today(Zone).AddDays(30) }, Ct);
        }
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
            var owner = await Owner(db, member.Username);
            var service = scope.ServiceProvider.GetRequiredService<Onboarding>();
            var page = await service.ReadAsync(owner, Ct);
            Assert.Equal(2, page.Step);
            Assert.Equal("Đọc tài liệu tiếng Anh", page.Answers.Goal);
            foreach (var input in new[]
            {
                new SetupAnswers { Project = "Đọc hằng tuần", Category = "Ngoại ngữ", CategoryKind = CategoryKind.Study },
                new SetupAnswers { Daily = 40, WeeklyHours = 4, Wake = new(7, 0), Sleep = new(22, 0) },
                new SetupAnswers { Routine = "Đọc sách", Begins = new(19, 0), Ends = new(20, 0), Days = [WeekDays.Monday] },
                new SetupAnswers { Milestone = "Đọc chương một", Tasks = "Ôn từ vựng" }
            })
            {
                await service.ChangeAsync(owner, Zone, page.Revision, "next", input, Ct);
                page = await service.ReadAsync(owner, Ct);
            }
            Assert.Equal(6, page.Step);
            Assert.False(await db.Projects.AnyAsync(x => x.UserId == owner));
            await service.ChangeAsync(owner, Zone, page.Revision, "confirm", new(), Ct);
            Assert.True((await service.ReadAsync(owner, Ct)).Completed);
            Assert.Single(await db.GoalProjects.Where(x => x.UserId == owner).ToListAsync());
            Assert.Single(await db.WeeklyRoutines.Where(x => x.UserId == owner).ToListAsync());
            Assert.Single(await db.ProjectTasks.Where(x => db.Projects.Any(p => p.Id == x.ProjectId && p.UserId == owner)).ToListAsync());
        }
        Assert.Equal("/setup/preferences", (await browser.GetAsync("/setup")).Headers.Location?.OriginalString);
        foreach (var path in new[] { "/dashboard", "/projects", "/projects/budgets", "/routines", "/backlog", "/notifications/center", "/notifications" })
            Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync(path)).StatusCode);

        using var admin = factory.Client(true);
        await CookieLogin(admin, "testadmin", factory.AdminPassword);
        Assert.Contains("Bắt đầu thiết lập", WebUtility.HtmlDecode(await admin.GetStringAsync("/dashboard")));
    }

    [Fact]
    public async Task Budget_date_overrides_weekday_and_goal_counts_a_linked_schedule_once()
    {
        using var api = factory.Client();
        var member = User();
        var other = User();
        await RegisterAndAuth(api, member);
        using var otherApi = factory.Client();
        await RegisterAndAuth(otherApi, other);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
        var owner = await Owner(db, member.Username);
        var outsider = await Owner(db, other.Username);
        var category = await db.Categories.FirstAsync(x => x.UserId == owner);
        var monday = new DateOnly(2026, 12, 7);
        var goal = new Goal { UserId = owner, Title = "Hoàn thành đồ án", Target = 100,
            StartsOn = monday.ToDateTime(TimeOnly.MinValue), DueOn = monday.AddDays(6).ToDateTime(TimeOnly.MinValue) };
        db.Goals.Add(goal);
        await db.SaveChangesAsync();
        var projects = scope.ServiceProvider.GetRequiredService<Projects>();
        var project = await projects.SaveAsync(owner, 0, new() { Name = "Đồ án", CategoryId = category.Id, Start = monday,
            Due = monday.AddDays(6), GoalIds = [goal.Id] }, Ct);
        await Assert.ThrowsAsync<PlannerException>(() => projects.ReadAsync(outsider, project, Ct));

        var budgets = scope.ServiceProvider.GetRequiredService<TimeBudgets>();
        await budgets.SaveAsync(owner, project, new() { Minimum = 30, Desired = 45, Maximum = 60, Weekly = 180,
            Days = [WeekDays.Monday, WeekDays.Tuesday], CarryOver = true }, Ct);
        await budgets.OverrideAsync(owner, project, null, (int)DayOfWeek.Monday, 40, 50, 65, false, Ct);
        await budgets.OverrideAsync(owner, project, monday, null, 55, 70, 90, false, Ct);
        var starts = PlannerTime.ToUtc(monday.ToDateTime(new(10, 0)), Zone);
        var item = new ScheduleItem { UserId = owner, CategoryId = category.Id, ProjectId = project, StartsAt = starts,
            EndsAt = starts.AddMinutes(65), Title = "Viết đặc tả", ActualMinutes = 35, ManualActualMinutes = 35, FocusMinutes = 25 };
        db.ScheduleItems.Add(item);
        await db.SaveChangesAsync();
        db.GoalScheduleItems.Add(new() { GoalId = goal.Id, ScheduleItemId = item.Id });
        await db.SaveChangesAsync();

        var week = Assert.Single(await budgets.WeekAsync(owner, monday, Zone, Ct));
        Assert.Equal(55, week.Days[0].Minimum);
        Assert.Equal(45, week.Days[1].Desired);
        Assert.Equal(0, week.Days[2].Maximum);
        Assert.Equal(65, week.Planned);
        Assert.Equal(35, week.Actual);
        Assert.Equal(145, week.Remaining);
        Assert.Empty(await budgets.WeekAsync(outsider, monday, Zone, Ct));
        Assert.Equal(35, (await scope.ServiceProvider.GetRequiredService<Productivity>().Goals(owner)
            .AsNoTracking().SingleAsync(x => x.Id == goal.Id)).Actual);
    }

    [Fact]
    public async Task Overnight_routine_blocks_ai_replace_and_occurrence_cancel_stays_private()
    {
        using var api = factory.Client();
        var member = User();
        await RegisterAndAuth(api, member);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
        var owner = await Owner(db, member.Username);
        var category = await db.Categories.FirstAsync(x => x.UserId == owner);
        var routines = scope.ServiceProvider.GetRequiredService<WeeklyRoutines>();
        var monday = new DateOnly(2026, 12, 7);
        await routines.SaveAsync(owner, Zone, 0, new() { Title = "Ca trực", CategoryId = category.Id, Days = [WeekDays.Monday],
            Begins = new(23, 0), Ends = new(2, 0), EffectiveFrom = monday, Locked = true }, null, Ct);
        var secondDay = monday.AddDays(1);
        var range = PlannerTime.Day(secondDay, Zone);
        var occurrence = Assert.Single(await routines.RangeAsync(owner, Zone, range.Start, range.End, Ct));
        Assert.Equal(180, (occurrence.End - occurrence.Start).TotalMinutes);
        var ai = scope.ServiceProvider.GetRequiredService<AiSchedules>();
        var doc = new AiDocument("1.0", secondDay, Zone, "Kế hoạch", "", [],
            [new("Đọc tài liệu", "Học thêm", "Study", "2026-12-08T01:00:00+07:00", "2026-12-08T01:30:00+07:00",
                30, "Medium", "", [], [], [], [], "")]);
        var draft = await ai.ImportAsync(owner, JsonSerializer.Serialize(doc, AiDocuments.Json), Ct);
        Assert.Equal(409, (await Assert.ThrowsAsync<PlannerException>(() => ai.ConfirmAsync(owner, draft.Id, "replace", Ct))).Status);
        await routines.ChangeOccurrenceAsync(owner, Zone, occurrence.Id, monday, null, null, true, Ct);
        Assert.Empty(await routines.RangeAsync(owner, Zone, range.Start, range.End, Ct));
        Assert.Equal(1, (await ai.ConfirmAsync(owner, draft.Id, "merge", Ct)).SavedCount);
    }

    [Fact]
    public async Task Schedule_and_fixed_routine_reject_overlap_in_both_creation_orders()
    {
        await using var overlapFactory = new PlannerFactory();
        using var api = overlapFactory.Client();
        var member = User();
        await RegisterAndAuth(api, member);
        using var scope = overlapFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
        var owner = await Owner(db, member.Username);
        var category = await db.Categories.FirstAsync(x => x.UserId == owner);
        var schedules = scope.ServiceProvider.GetRequiredService<PlannerSchedules>();
        var routines = scope.ServiceProvider.GetRequiredService<WeeklyRoutines>();
        var day = new DateOnly(2026, 12, 10);
        DateTime At(DateOnly date, int hour) => date.ToDateTime(new TimeOnly(hour, 0));
        ScheduleInput Item(DateOnly date, int start, int end) => new()
        {
            Title = "Học IELTS", CategoryId = category.Id, Start = At(date, start), End = At(date, end), AcceptConflict = true
        };
        var existing = await schedules.SaveAsync(owner, Zone, 0, Item(day.AddDays(7), 17, 19), Ct);
        RoutineInput Routine(DateOnly start) => new()
        {
            Title = "Thể dục", CategoryId = category.Id, Days = [WeekDays.Thursday], Begins = new(17, 0),
            Ends = new(19, 0), EffectiveFrom = start, Locked = false
        };
        var rejected = await Assert.ThrowsAsync<PlannerException>(() => routines.SaveAsync(owner, Zone, 0, Routine(day), null, Ct));
        Assert.Equal("Begins", rejected.Field);
        Assert.Contains("Học IELTS", rejected.Message);
        await schedules.DeleteAsync(owner, existing, Ct);
        await routines.SaveAsync(owner, Zone, 0, Routine(day), null, Ct);
        var routine = Assert.Single(await routines.ListAsync(owner, Ct));
        var overlap = await Assert.ThrowsAsync<PlannerException>(() => schedules.SaveAsync(owner, Zone, 0, Item(day, 17, 19), Ct));
        Assert.Equal(422, overlap.Status);
        Assert.Contains("Thể dục", overlap.Message);

        var adjacent = await schedules.SaveAsync(owner, Zone, 0, Item(day, 19, 20), Ct);
        await Assert.ThrowsAsync<PlannerException>(() => schedules.MoveAsync(owner, Zone, adjacent,
            PlannerTime.ToUtc(At(day, 17), Zone), PlannerTime.ToUtc(At(day, 18), Zone), true, Ct));
        await Assert.ThrowsAsync<PlannerException>(() => routines.ChangeOccurrenceAsync(owner, Zone, routine.Id, day,
            At(day, 19), At(day, 20), false, Ct));
        var previous = await schedules.SaveAsync(owner, Zone, 0, Item(day.AddDays(-1), 17, 18), Ct);
        await Assert.ThrowsAsync<PlannerException>(() => schedules.CopyAsync(owner, Zone, previous, day.AddDays(-1), day, true, Ct));
        var repeating = Item(day.AddDays(-7), 17, 18);
        repeating.Repeat = RepeatInterval.Weekly;
        repeating.RepeatUntil = At(day, 0);
        await Assert.ThrowsAsync<PlannerException>(() => schedules.SaveAsync(owner, Zone, 0, repeating, Ct));
        var ai = scope.ServiceProvider.GetRequiredService<AiSchedules>();
        var doc = new AiDocument("1.0", day, Zone, "Kế hoạch", "", [],
            [new("IELTS", "Học thêm", "Study", "2026-12-10T17:00:00+07:00", "2026-12-10T18:00:00+07:00",
                60, "Medium", "", [], [], [], [], "")]);
        var draft = await ai.ImportAsync(owner, JsonSerializer.Serialize(doc, AiDocuments.Json), Ct);
        Assert.NotEmpty(draft.Conflicts);
        await Assert.ThrowsAsync<PlannerException>(() => ai.ConfirmAsync(owner, draft.Id, "replace", Ct));
        Assert.Equal(2, await schedules.Query(owner).CountAsync());
    }

    [Fact]
    public async Task Carry_over_is_idempotent_and_preserves_the_original_actual_time()
    {
        using var api = factory.Client();
        var member = User();
        await RegisterAndAuth(api, member);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
        var owner = await Owner(db, member.Username);
        var category = await db.Categories.FirstAsync(x => x.UserId == owner);
        var now = DateTime.UtcNow;
        var row = new ScheduleItem { UserId = owner, CategoryId = category.Id, Title = "Ôn bài", StartsAt = now.AddHours(-4),
            EndsAt = now.AddHours(-3), ActualMinutes = 25 };
        db.ScheduleItems.Add(row);
        await db.SaveChangesAsync();
        var backlog = scope.ServiceProvider.GetRequiredService<Backlog>();
        var today = PlannerTime.Today(Zone);
        var plan = await backlog.PreviewAsync(owner, Zone, row.Id, today, "next", Ct);
        Assert.Equal(35, plan.Planned);
        await backlog.ApplyAsync(owner, Zone, row.Id, today, "next", Ct);
        await Assert.ThrowsAsync<PlannerException>(() => backlog.ApplyAsync(owner, Zone, row.Id, today, "next", Ct));
        Assert.Equal(TaskState.Deferred, row.State);
        var carried = await db.ScheduleItems.SingleAsync(x => x.CarryOverFromId == row.Id);
        Assert.Equal(35, carried.PlannedMinutes);
        Assert.Equal(0, carried.ActualMinutes);
        Assert.Equal(25, row.ActualMinutes);
    }

    [Fact]
    public async Task Reminders_are_persisted_once_and_cannot_be_changed_by_another_account()
    {
        using var api = factory.Client();
        var member = User();
        await RegisterAndAuth(api, member);
        using var outsiderApi = factory.Client();
        var other = User();
        await RegisterAndAuth(outsiderApi, other);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
        var owner = await Owner(db, member.Username);
        var category = await db.Categories.FirstAsync(x => x.UserId == owner);
        var now = DateTime.UtcNow;
        var item = new ScheduleItem { UserId = owner, CategoryId = category.Id, Title = "Nội dung riêng",
            StartsAt = now.AddMinutes(8), EndsAt = now.AddHours(1) };
        db.ScheduleItems.Add(item);
        await db.SaveChangesAsync();
        var service = scope.ServiceProvider.GetRequiredService<PlannerNotices>();
        await service.CollectAsync(owner, Zone, now, Ct);
        Assert.False(await service.CollectAsync(owner, Zone, now, Ct));
        var notice = Assert.Single(await service.Feed(owner).ToListAsync());
        Assert.Contains("Nội dung riêng", notice.Title);

        item.StartsAt = now.AddMinutes(30);
        item.EndsAt = now.AddHours(2);
        await db.SaveChangesAsync();
        Assert.False(await service.CollectAsync(owner, Zone, now, Ct));
        Assert.True(await service.CollectAsync(owner, Zone, now.AddMinutes(16), Ct));
        Assert.Equal(2, await service.Feed(owner).CountAsync());
        var quiet = new NotificationPreference { QuietFrom = new(22, 0), QuietUntil = new(7, 0) };
        var night = new DateTime(2026, 12, 7, 16, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc), PlannerNotices.QuietEnd(night, quiet, Zone));

        using var outsider = factory.Client(true);
        await CookieLogin(outsider, other.Username, other.Password);
        var csrf = await Csrf(outsider, "/notifications/center");
        using var read = new HttpRequestMessage(HttpMethod.Post, $"/notifications/read/{notice.Id}");
        read.Headers.Add("X-CSRF-TOKEN", csrf);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.SendAsync(read)).StatusCode);
        var feed = await outsider.GetFromJsonAsync<JsonElement>("/notifications");
        Assert.Equal(0, feed.GetProperty("count").GetInt32());
    }

    private static Task<string> Owner(PlannerDb db, string name) => db.Users.Where(x => x.UserName == name).Select(x => x.Id).SingleAsync();

    [Fact]
    public async Task Roadmap_saves_milestones_and_daily_suggestions_save_tasks_for_the_selected_day()
    {
        await using var roadmapFactory = new PlannerFactory();
        using var api = roadmapFactory.Client();
        using var browser = roadmapFactory.Client(true);
        var member = User();
        await RegisterAndAuth(api, member);
        await CookieLogin(browser, member.Username, member.Password);
        using var scope = roadmapFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
        var owner = await Owner(db, member.Username);
        var category = await db.Categories.FirstAsync(x => x.UserId == owner && x.Kind == CategoryKind.Study);
        var day = new DateOnly(2026, 12, 7);
        var project = await scope.ServiceProvider.GetRequiredService<Projects>().SaveAsync(owner, 0, new()
            { Name = "Test Reading", CategoryId = category.Id, Start = day, Due = day.AddDays(7) }, Ct);
        var document = new AiDocument("1.0", day, Zone, "Lộ trình", "", [],
            [new("Luyện kỹ thuật Skimming", category.Name, "Study", "2026-12-07T08:00:00+07:00", "2026-12-07T09:00:00+07:00",
                60, "Medium", "", [], [new("Làm thử hai đoạn Reading", 60, "", "", null, null, [], [])], [], [], "")]);
        var draft = new AiDraft { UserId = owner, RoadmapProjectId = project, Day = day, Source = "Mock",
            Json = JsonSerializer.Serialize(document, AiDocuments.Json) };
        db.AiDrafts.Add(draft);
        await db.SaveChangesAsync();
        var csrf = await Csrf(browser, $"/projects/{project}");

        async Task<HttpResponseMessage> Confirm(Guid key)
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
                { ["__RequestVerificationToken"] = csrf, ["draft"] = key.ToString() });
            return await browser.PostAsync($"/projects/{project}/roadmap/confirm", form);
        }

        using var saved = await Confirm(draft.Id);
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.EndsWith("#project-roadmap", saved.Headers.Location!.OriginalString);
        var html = WebUtility.HtmlDecode(await browser.GetStringAsync(saved.Headers.Location));
        Assert.Contains("Đã thêm 1 cột mốc vào lộ trình.", html);
        Assert.Contains("Luyện kỹ thuật Skimming", html);
        Assert.DoesNotContain("Làm thử hai đoạn Reading", html);
        using var repeated = await Confirm(draft.Id);
        var repeatedHtml = WebUtility.HtmlDecode(await browser.GetStringAsync(repeated.Headers.Location));
        Assert.Contains("Lộ trình này đã được thêm vào dự án.", repeatedHtml);
        var milestone = Assert.Single(await db.ProjectMilestones.Where(x => x.ProjectId == project).ToListAsync());
        Assert.Empty(await db.ProjectTasks.Where(x => x.ProjectId == project).ToListAsync());

        var taskDay = day.AddDays(2);
        await scope.ServiceProvider.GetRequiredService<TimeBudgets>().SaveAsync(owner, project,
            new() { Minimum = 10, Desired = 20, Maximum = 20, Weekly = 100, Days = [WeekDays.EveryDay] }, Ct);
        var matchingMilestone = new ProjectMilestone { ProjectId = project, Title = "Cột mốc đúng ngày", Due = taskDay };
        db.ProjectMilestones.AddRange(matchingMilestone,
            new ProjectMilestone { ProjectId = project, Title = "Cột mốc sau đó", Due = taskDay.AddDays(1) });
        db.ProjectTasks.Add(new ProjectTask { ProjectId = project, Title = "Nhiệm vụ đã lưu trước đây", Due = day.AddDays(6), Minutes = 30 });
        await db.SaveChangesAsync();

        using var request = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = csrf, ["day"] = taskDay.ToString("yyyy-MM-dd"), ["minutes"] = "45"
        });
        using var preview = await browser.PostAsync($"/projects/{project}/daily-tasks", request);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var previewHtml = WebUtility.HtmlDecode(await preview.Content.ReadAsStringAsync());
        Assert.Contains("20 / 20 phút", previewHtml);
        Assert.Contains(matchingMilestone.Title, previewHtml);
        Assert.DoesNotContain(milestone.Title, previewHtml);
        var taskDraft = await db.AiDrafts.AsNoTracking().SingleAsync(x => x.RoadmapProjectId == project && x.ProjectDayMinutes != null);
        Assert.Equal(20, taskDraft.ProjectDayMinutes);
        Assert.Equal(matchingMilestone.Id, taskDraft.ProjectDayMilestoneId);
        var pending = Assert.Single(await db.ProjectTasks.AsNoTracking().Where(x => x.ProjectId == project).ToListAsync());
        Assert.Equal("Nhiệm vụ đã lưu trước đây", pending.Title);
        using var wrongRoute = await Confirm(taskDraft.Id);
        Assert.Equal(HttpStatusCode.NotFound, wrongRoute.StatusCode);

        var oldDraft = new AiDraft { UserId = owner, RoadmapProjectId = project, Day = taskDay,
            Source = "Mock", Json = taskDraft.Json, ProjectDayMinutes = 20, ProjectDayMilestoneId = milestone.Id };
        db.AiDrafts.Add(oldDraft);
        await db.SaveChangesAsync();
        using var outdated = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = csrf, ["draft"] = oldDraft.Id.ToString(), ["day"] = taskDay.ToString("yyyy-MM-dd")
        });
        using var rejected = await browser.PostAsync($"/projects/{project}/daily-tasks/confirm", outdated);
        Assert.Contains("day=2026-12-09", rejected.Headers.Location!.OriginalString);
        Assert.Contains("Cột mốc của ngày này đã thay đổi", WebUtility.HtmlDecode(await browser.GetStringAsync(rejected.Headers.Location)));
        Assert.False(await db.ProjectTasks.AnyAsync(x => x.ProjectId == project && x.Due == taskDay));

        using var apply = new FormUrlEncodedContent(new Dictionary<string, string>
            { ["__RequestVerificationToken"] = csrf, ["draft"] = taskDraft.Id.ToString() });
        using var published = await browser.PostAsync($"/projects/{project}/daily-tasks/confirm", apply);
        Assert.Equal(HttpStatusCode.Redirect, published.StatusCode);
        Assert.Contains("day=2026-12-09", published.Headers.Location!.OriginalString);
        var tasksHtml = WebUtility.HtmlDecode(await browser.GetStringAsync(published.Headers.Location));
        Assert.Contains("Đã thêm 1 nhiệm vụ cho ngày 09/12/2026.", tasksHtml);
        Assert.Contains("Thực hành một bài ngắn", tasksHtml);
        Assert.DoesNotContain("Nhiệm vụ đã lưu trước đây", tasksHtml.Split("id=\"task-form\"")[0]);
        var stored = await db.ProjectTasks.AsNoTracking().SingleAsync(x => x.ProjectId == project && x.Due == taskDay);
        Assert.Equal(20, stored.Minutes);
        Assert.Equal(matchingMilestone.Id, stored.MilestoneId);
        var schedule = await browser.GetStringAsync($"/schedule/edit?project={project}&task={stored.Id}");
        Assert.Contains("value=\"2026-12-09T08:00", schedule);
        Assert.False(await db.ScheduleItems.AnyAsync(x => x.ProjectId == project));
    }

    [Fact]
    public async Task SignalR_reports_a_new_notice_on_the_authenticated_socket()
    {
        using var api = factory.Client();
        using var browser = factory.Client(true);
        var member = User();
        await RegisterAndAuth(api, member);
        var csrf = await Csrf(browser, "/account/login");
        using var login = await browser.PostAsync("/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Identifier"] = member.Username, ["Password"] = member.Password, ["__RequestVerificationToken"] = csrf
        }));
        var cookie = login.Headers.GetValues("Set-Cookie").Single(x => x.StartsWith("__Host-Planner=")).Split(';')[0];
        var socketClient = factory.Server.CreateWebSocketClient();
        socketClient.ConfigureRequest = request => request.Headers.Cookie = cookie;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        using var socket = await socketClient.ConnectAsync(new Uri("wss://localhost/notifications/live"), timeout.Token);
        await socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes("""{"protocol":"json","version":1}""" + (char)30)),
            WebSocketMessageType.Text, true, timeout.Token);
        var buffer = new ArraySegment<byte>(new byte[2048]);
        var handshake = await socket.ReceiveAsync(buffer, timeout.Token);
        Assert.Equal("{}", Encoding.UTF8.GetString(buffer.Array!, 0, handshake.Count).TrimEnd((char)30));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
        var owner = await Owner(db, member.Username);
        var category = await db.Categories.FirstAsync(x => x.UserId == owner);
        var now = DateTime.UtcNow;
        db.ScheduleItems.Add(new() { UserId = owner, CategoryId = category.Id, Title = "Nhắc qua SignalR",
            StartsAt = now.AddMinutes(6), EndsAt = now.AddHours(1) });
        await db.SaveChangesAsync(timeout.Token);
        var response = await browser.GetFromJsonAsync<JsonElement>("/notifications", timeout.Token);
        Assert.Equal(1, response.GetProperty("count").GetInt32());
        var notice = await socket.ReceiveAsync(buffer, timeout.Token);
        Assert.Contains("\"target\":\"Notification\"", Encoding.UTF8.GetString(buffer.Array!, 0, notice.Count));
    }

    [Fact]
    public async Task Idempotent_v3_script_upgrades_a_v2_database_and_keeps_existing_rows()
    {
        const string v2 = "20261207024505_PlanningAssistant";
        using var scope = factory.Services.CreateScope();
        var template = scope.ServiceProvider.GetRequiredService<PlannerDb>();
        var testDatabase = new SqlConnectionStringBuilder(template.Database.GetConnectionString())
            { InitialCatalog = "PersonalPlannerUpgradeTest_" + Guid.NewGuid().ToString("N") };
        await using var db = new PlannerDb(new DbContextOptionsBuilder<PlannerDb>().UseSqlServer(testDatabase.ConnectionString).Options);
        var migrator = db.GetService<IMigrator>();
        try
        {
            await migrator.MigrateAsync(v2);
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO [AspNetUsers] ([Id], [UserName], [FullName], [TimeZone], [Disabled], [DarkMode],
                  [NotificationsEnabled], [EmailConfirmed], [PhoneNumberConfirmed], [TwoFactorEnabled], [LockoutEnabled], [AccessFailedCount])
                VALUES (N'v2-member', N'existing', N'Existing user', 'Asia/Ho_Chi_Minh', 0, 0, 1, 0, 0, 0, 0, 0);
                INSERT INTO [Categories] ([UserId],[Description],[Level],[Objective],[Name],[Color],[Icon],[Kind])
                VALUES (N'v2-member',N'',N'',N'',N'Existing category',N'#4385E0',N'S',0);
                DECLARE @category int = SCOPE_IDENTITY();
                INSERT INTO [ScheduleItems] ([UserId],[CreatedAt],[UpdatedAt],[CategoryId],[Title],[Description],[Notes],[Details],
                  [StartsAt],[EndsAt],[ActualMinutes],[State],[Priority],[Repeat],[IsDeleted])
                VALUES (N'v2-member',SYSUTCDATETIME(),SYSUTCDATETIME(),@category,N'Existing task',N'',N'',N'',
                  '2026-12-07T09:00:00','2026-12-07T10:00:00',42,0,0,0,0);
                """, Ct);
            await migrator.MigrateAsync("20261207093653_PushDeliveryRecords");
            await db.Database.ExecuteSqlRawAsync("""
                DECLARE @category int = (SELECT [Id] FROM [Categories] WHERE [UserId] = N'v2-member');
                INSERT INTO [Projects] ([UserId], [CategoryId], [Name], [Description], [Level], [Outcome], [Start], [Due], [Priority], [Status])
                VALUES (N'v2-member', @category, N'Existing project', N'', N'', N'', '2026-12-07', '2026-12-14', 0, 0);
                DECLARE @project int = SCOPE_IDENTITY();
                INSERT INTO [ProjectMilestones] ([ProjectId], [PersonalProjectId], [Title], [Due], [Completed])
                VALUES (0, @project, N'Manual milestone', '2026-12-14', 0), (@project, NULL, N'AI milestone', '2026-12-14', 0);
                DECLARE @manual int = (SELECT [Id] FROM [ProjectMilestones] WHERE [PersonalProjectId] = @project);
                INSERT INTO [ProjectTasks] ([ProjectId], [PersonalProjectId], [MilestoneId], [Title], [Outcome], [Minutes], [Due], [Priority], [Completed])
                VALUES (0, @project, @manual, N'First manual task', N'', 30, '2026-12-14', 0, 0);
                DECLARE @first int = SCOPE_IDENTITY();
                INSERT INTO [ProjectTasks] ([ProjectId], [PersonalProjectId], [MilestoneId], [PrerequisiteId], [Title], [Outcome], [Minutes],
                    [Due], [Priority], [Completed])
                VALUES (0, @project, @manual, @first, N'Second manual task', N'', 30, '2026-12-14', 0, 0);
                """, Ct);
            await migrator.MigrateAsync("20261207103233_LoginSessionMetadata");
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO [ScheduleItems] ([UserId],[CreatedAt],[UpdatedAt],[CategoryId],[Title],[Description],[Notes],[Details],
                    [StartsAt],[EndsAt],[ActualMinutes],[State],[Priority],[Repeat],[IsDeleted],[ProjectId],[ProjectTaskId])
                SELECT s.UserId,SYSUTCDATETIME(),SYSUTCDATETIME(),s.CategoryId,N'Linked task',N'',N'',N'',
                    '2026-12-07T10:00:00','2026-12-07T10:35:00',17,0,0,0,0,t.ProjectId,t.Id
                FROM [ScheduleItems] s CROSS JOIN [ProjectTasks] t
                WHERE s.Title = N'Existing task' AND t.Title = N'First manual task';
                """, Ct);
            var script = migrator.GenerateScript(v2, null, MigrationsSqlGenerationOptions.Idempotent);
            await using var connection = new SqlConnection(testDatabase.ConnectionString);
            await connection.OpenAsync(Ct);
            for (var i = 0; i < 2; i++)
            {
                var batches = System.Text.RegularExpressions.Regex.Split(script, @"(?im)^GO[ \t]*\r?$");
                foreach (var batch in batches.Where(x => !string.IsNullOrWhiteSpace(x)))
                {
                    await using var command = new SqlCommand(batch, connection);
                    await command.ExecuteNonQueryAsync(Ct);
                }
            }
            var item = await db.ScheduleItems.AsNoTracking().SingleAsync(x => x.Title == "Existing task");
            Assert.Equal("Existing task", item.Title);
            Assert.Equal(42, item.ActualMinutes);
            Assert.Null(item.ProjectId);
            Assert.Empty(await db.OnboardingStates.ToListAsync());
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            var project = await db.Projects.Include(x => x.Milestones).Include(x => x.Tasks).AsSplitQuery().SingleAsync();
            Assert.Equal(2, project.Milestones.Count);
            Assert.Equal(2, project.Tasks.Count);
            var first = project.Tasks.Single(x => x.Title == "First manual task");
            var second = project.Tasks.Single(x => x.Title == "Second manual task");
            Assert.Equal(first.Id, second.PrerequisiteId);
            Assert.Equal(project.Milestones.Single(x => x.Title == "Manual milestone").Id, second.MilestoneId);
            var assignment = await db.ScheduleTasks.AsNoTracking().Include(x => x.Schedule).SingleAsync();
            Assert.Equal(first.Id, assignment.ProjectTaskId);
            Assert.Equal(35, assignment.PlannedMinutes);
            Assert.Equal(17, assignment.Schedule.ActualMinutes);
        }
        finally { await db.Database.EnsureDeletedAsync(Ct); }
    }
}
