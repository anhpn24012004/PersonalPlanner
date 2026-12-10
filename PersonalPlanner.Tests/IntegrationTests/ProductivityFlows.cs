using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Authentication;
using PersonalPlanner.Infrastructure.Data;
using PersonalPlanner.Infrastructure.Services;

namespace PersonalPlanner.Tests.IntegrationTests;

public sealed class ProductivityFlows(PlannerFactory factory) : IClassFixture<PlannerFactory>
{
    [Fact]
    public async Task Scheduled_window_status_is_shown_and_filtered_without_starting_the_task()
    {
        await using var scheduleFactory = new PlannerFactory();
        using var api = scheduleFactory.Client();
        using var browser = scheduleFactory.Client(true);
        var member = await Authenticate(api);
        await SignIn(browser, member);
        using var scope = scheduleFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
        var owner = await db.Users.Where(x => x.UserName == member.Username).Select(x => x.Id).SingleAsync();
        var category = await db.Categories.FirstAsync(x => x.UserId == owner);
        var now = DateTime.UtcNow;
        ScheduleItem Task(string title, int from, int to, TaskState state = TaskState.Pending) => new()
        {
            UserId = owner, CategoryId = category.Id, Title = title,
            StartsAt = now.AddMinutes(from), EndsAt = now.AddMinutes(to), State = state
        };
        var due = Task("Ôn từ vựng", -30, 60);
        db.ScheduleItems.AddRange(due, Task("Nghỉ giữa ca", 60, 75), Task("Làm bài cũ", -90, -60),
            Task("Ghi chép đã xong", -120, -100, TaskState.Completed),
            Task("Đang đọc sách", -10, 15, TaskState.Active), Task("Bài đang tạm dừng", -10, 15, TaskState.Paused));
        await db.SaveChangesAsync();
        var html = WebUtility.HtmlDecode(await browser.GetStringAsync("/schedule?allDates=true"));
        Assert.Contains("class=\"status-pill due\">Đến giờ thực hiện", html);
        Assert.Contains("class=\"status-pill overdue\">Quá hạn", html);
        Assert.Contains("class=\"status-pill pending\">Chưa bắt đầu", html);
        Assert.Contains("class=\"status-pill active\">Đang làm", html);
        Assert.Contains("class=\"status-pill paused\">Tạm dừng", html);
        Assert.Contains("class=\"status-pill completed\">Hoàn thành", html);

        var dueOnly = WebUtility.HtmlDecode(await browser.GetStringAsync("/schedule?allDates=true&status=Due"));
        Assert.Contains("Ôn từ vựng", dueOnly);
        Assert.DoesNotContain("Đang đọc sách", dueOnly);
        Assert.DoesNotContain("Nghỉ giữa ca", dueOnly);
        Assert.DoesNotContain("Làm bài cũ", dueOnly);
        var pendingOnly = WebUtility.HtmlDecode(await browser.GetStringAsync("/schedule?allDates=true&status=Pending"));
        Assert.Contains("Nghỉ giữa ca", pendingOnly);
        Assert.DoesNotContain("Ôn từ vựng", pendingOnly);
        Assert.Equal(TaskState.Pending, await db.ScheduleItems.Where(x => x.Id == due.Id).Select(x => x.State).SingleAsync());
    }

    [Fact]
    public async Task Schedule_form_accepts_only_categories_owned_by_the_user()
    {
        using var api = factory.Client();
        using var view = factory.Client(true);
        using var otherApi = factory.Client();
        using var otherView = factory.Client(true);
        await SignIn(view, await Authenticate(api));
        await SignIn(otherView, await Authenticate(otherApi));

        const string day = "2026-12-08";
        var html = WebUtility.HtmlDecode(await view.GetStringAsync("/schedule/edit"));
        var token = await Token(view, "/schedule/edit");
        var dropdownPattern = "<select[^>]+name=\"Input.CategoryId\"[^>]*>([\\s\\S]*?)</select>";
        var dropdown = Regex.Match(html, dropdownPattern);
        Assert.True(dropdown.Success);
        var ownOption = Regex.Match(dropdown.Groups[1].Value, "<option value=\"([0-9]+)\"[^>]*>SQL</option>");
        Assert.True(ownOption.Success);
        var otherHtml = WebUtility.HtmlDecode(await otherView.GetStringAsync("/schedule/edit"));
        var otherOption = Regex.Match(Regex.Match(otherHtml, dropdownPattern).Groups[1].Value,
            "<option value=\"([0-9]+)\"[^>]*>SQL</option>");
        Assert.True(otherOption.Success);
        Assert.NotEqual(otherOption.Groups[1].Value, ownOption.Groups[1].Value);
        var fieldValues = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Input.Title"] = "Soạn đề cương",
            ["Input.Start"] = day + "T08:00",
            ["Input.End"] = day + "T09:00",
            ["Input.CategoryId"] = otherOption.Groups[1].Value
        };
        using (var form = new FormUrlEncodedContent(fieldValues))
        {
            var rejected = await view.PostAsync("/schedule/edit", form);
            Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
            Assert.Contains("Danh mục không hợp lệ.", WebUtility.HtmlDecode(await rejected.Content.ReadAsStringAsync()));
        }

        fieldValues["Input.CategoryId"] = ownOption.Groups[1].Value;
        using (var form = new FormUrlEncodedContent(fieldValues))
            Assert.Equal(HttpStatusCode.Redirect, (await view.PostAsync("/schedule/edit", form)).StatusCode);

        var rows = await api.GetFromJsonAsync<JsonElement>("/api/schedules?date=" + day);
        Assert.Equal(1, rows.GetArrayLength());
        Assert.Equal("SQL", rows[0].GetProperty("category").GetString());
    }

    [Fact]
    public async Task Focus_ownership_and_idempotent_stop_survive_reload()
    {
        using var owner = factory.Client();
        using var stranger = factory.Client();
        await Authenticate(owner);
        await Authenticate(stranger);

        var started = await owner.PostAsJsonAsync("/api/focus/start", new FocusInput("Custom", 3, 0, null));
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var row = (await started.Content.ReadFromJsonAsync<FocusSnapshot>())!;
        Assert.NotNull(row.ResumedAt);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync("/api/focus/start", new FocusInput("Pomodoro", null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync($"/api/focus/{row.Id}/pause", null)).StatusCode);
        var paused = await owner.PostAsync($"/api/focus/{row.Id}/pause", null);
        Assert.Null((await paused.Content.ReadFromJsonAsync<FocusSnapshot>())!.ResumedAt);
        var resumed = await owner.PostAsync($"/api/focus/{row.Id}/resume", null);
        Assert.NotNull((await resumed.Content.ReadFromJsonAsync<FocusSnapshot>())!.ResumedAt);
        var stops = await Task.WhenAll(owner.PostAsync($"/api/focus/{row.Id}/stop", null), owner.PostAsync($"/api/focus/{row.Id}/stop", null));
        Assert.All(stops, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        var history = await owner.GetFromJsonAsync<FocusSnapshot[]>("/api/focus/history");
        Assert.Single(history!);
        Assert.NotNull(history![0].EndedAt);
        Assert.Null(history[0].ScheduleItemId);
        Assert.Null(history[0].ScheduleTitle);
        Assert.Empty((await stranger.GetFromJsonAsync<FocusSnapshot[]>("/api/focus/history"))!);
    }

    [Fact]
    public async Task Focus_selector_and_api_only_allow_current_items_and_credit_ends_with_the_slot()
    {
        using var api = factory.Client();
        using var browser = factory.Client(true);
        var member = await Authenticate(api);
        await SignIn(browser, member);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
        var owner = await db.Users.Where(x => x.UserName == member.Username).Select(x => x.Id).SingleAsync();
        var category = await db.Categories.Where(x => x.UserId == owner).Select(x => x.Id).FirstAsync();
        var now = DateTime.UtcNow;
        ScheduleItem Task(string title, int from, int to, TaskState state = TaskState.Pending) => new()
        {
            UserId = owner, CategoryId = category, Title = title, State = state,
            StartsAt = now.AddMinutes(from), EndsAt = now.AddMinutes(to)
        };
        var current = Task("Ca hiện tại của Focus", -30, 60);
        var past = Task("Ca đã qua của Focus", -90, -30);
        var future = Task("Ca tương lai của Focus", 60, 90);
        var skipped = Task("Ca đã bỏ qua của Focus", -30, 30, TaskState.Skipped);
        var completed = Task("Ca đã hoàn thành của Focus", -30, 30, TaskState.Completed);
        db.ScheduleItems.AddRange(current, past, future, skipped, completed);
        await db.SaveChangesAsync();

        var html = WebUtility.HtmlDecode(await browser.GetStringAsync("/focus"));
        Assert.Contains(current.Title, html);
        Assert.Contains("Phiên độc lập", html);
        Assert.Equal(current.Id, Assert.Single((await browser.GetFromJsonAsync<FocusOptions>("/focus/available"))!.Items).Id);
        foreach (var item in new[] { past, future, skipped, completed })
        {
            Assert.DoesNotContain(item.Title, html);
            using var rejected = await api.PostAsJsonAsync("/api/focus/start", new FocusInput("Pomodoro", null, null, item.Id));
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }
        using var invalid = await browser.PostAsync("/focus/start", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["mode"] = "Pomodoro", ["scheduleItemId"] = future.Id.ToString(), ["__RequestVerificationToken"] = await Token(browser, "/focus")
        }));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var errors = await invalid.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(errors.GetProperty("errors").EnumerateObject().Any(x =>
            x.Name.Equals("scheduleItemId", StringComparison.OrdinalIgnoreCase)), errors.GetRawText());

        using var selected = new MultipartFormDataContent
        {
            { new StringContent("Custom"), "mode" },
            { new StringContent("80"), "minutes" },
            { new StringContent("20"), "breakMinutes" },
            { new StringContent(current.Id.ToString()), "scheduleItemId" },
            { new StringContent(await Token(browser, "/focus")), "__RequestVerificationToken" }
        };
        using var started = await browser.PostAsync("/focus/start", selected);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var session = (await started.Content.ReadFromJsonAsync<FocusSnapshot>())!;
        Assert.Equal(current.Id, session.ScheduleItemId);
        Assert.Equal(current.Title, session.ScheduleTitle);
        Assert.Equal(4800, session.TargetSeconds);
        Assert.Equal(1200, session.BreakSeconds);
        Assert.NotNull(session.ScheduleEndsAt);
        var restored = (await browser.GetFromJsonAsync<FocusSnapshot>("/focus/current"))!;
        Assert.Equal(session.Id, restored.Id);
        Assert.Equal(current.Title, restored.ScheduleTitle);
        Assert.Equal(current.Id, restored.ScheduleItemId);
        var start = await db.FocusSessions.Where(x => x.Id == session.Id).Select(x => x.StartedAt).SingleAsync();
        db.FocusSessions.Add(new FocusSession
        {
            UserId = owner, ScheduleItemId = current.Id, Mode = "Pomodoro", TargetSeconds = 1500, BreakSeconds = 300,
            StartedAt = start.AddMinutes(-10), EndedAt = start.AddMinutes(-8), ActiveSeconds = 95
        });
        await db.SaveChangesAsync();
        await db.ScheduleItems.Where(x => x.Id == current.Id).ExecuteUpdateAsync(x => x.SetProperty(y => y.EndsAt, start.AddMinutes(2)));
        var afterEnd = new Productivity(db, new FixedFocusClock(new DateTimeOffset(start.AddMinutes(15), TimeSpan.Zero)));
        var stopped = await afterEnd.FocusActionAsync(owner, session.Id, "stop", CancellationToken.None);
        Assert.Equal(120, stopped.ActiveSeconds);
        Assert.Equal(current.Title, stopped.ScheduleTitle);
        Assert.Equal(stopped, await afterEnd.FocusActionAsync(owner, session.Id, "stop", CancellationToken.None));
        var totals = await db.ScheduleItems.Where(x => x.Id == current.Id).Select(x => new { x.FocusMinutes, x.ActualMinutes }).SingleAsync();
        Assert.Equal(3, totals.FocusMinutes);
        Assert.Equal(3, totals.ActualMinutes);

        var history = WebUtility.HtmlDecode(await browser.GetStringAsync("/focus/history"));
        Assert.Contains($"data-focus-session=\"{session.Id}\"", history);
        Assert.Contains($"href=\"/schedule/details/{current.Id}\">{current.Title}", history);
        Assert.Contains("2 phút tập trung", history);
        Assert.Contains("Mục tiêu 80 phút", history);
        Assert.Contains("Nghỉ dự kiến 20 phút", history);
        Assert.Contains("Lưu lúc", history);
        var details = WebUtility.HtmlDecode(await browser.GetStringAsync($"/schedule/details/{current.Id}?panel=true"));
        Assert.Contains("3 phút thực tế", details);
        Assert.Contains("Tổng thời gian tập trung · 3 phút 35 giây", details);
        Assert.Contains($"data-focus-session=\"{session.Id}\"", details);
    }

    private sealed class FixedFocusClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task Attachment_is_validated_and_access_is_scoped_to_owner()
    {
        using var api = factory.Client();
        using var otherApi = factory.Client();
        var owner = await Authenticate(api);
        var other = await Authenticate(otherApi);
        using var view = factory.Client(true);
        using var otherView = factory.Client(true);
        await SignIn(view, owner);
        await SignIn(otherView, other);

        var doc = PersonalPlanner.Infrastructure.AIProviders.SampleSchedule.Build(new DateOnly(2026, 12, 7), PlannerTime.DefaultZone);
        var imported = await api.PostAsJsonAsync("/api/ai/schedules/import", doc with { ScheduleItems = [doc.ScheduleItems[3]] });
        Assert.Equal(HttpStatusCode.OK, imported.StatusCode);
        var draft = (await imported.Content.ReadFromJsonAsync<DraftPreview>())!;
        var saved = await api.PostAsJsonAsync($"/api/ai/schedules/drafts/{draft.Id}/confirm", new { mode = "merge" });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var list = await api.GetFromJsonAsync<JsonElement>("/api/schedules?date=2026-12-07");
        var id = list[0].GetProperty("id").GetInt32();
        var token = await Token(view, $"/schedule/details/{id}");
        var uploaded = await Upload(view, id, token, "note.txt", "Kiểm tra tệp.");
        Assert.Equal(HttpStatusCode.Redirect, uploaded.StatusCode);
        var html = await view.GetStringAsync($"/schedule/details/{id}");
        var url = Regex.Match(html, "href=\"(/study/attachments/[0-9]+)\"").Groups[1].Value;
        Assert.NotEmpty(url);
        var valid = await view.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.True(valid.Content.Headers.ContentDisposition?.DispositionType == "attachment");
        Assert.Equal("Kiểm tra tệp.", await valid.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await otherView.GetAsync(url)).StatusCode);
        var invalid = await Upload(view, id, token, "fake.pdf", "<html>test</html>");
        Assert.Equal(HttpStatusCode.Redirect, invalid.StatusCode);
        var after = await view.GetStringAsync($"/schedule/details/{id}");
        Assert.Single(Regex.Matches(after, "href=\"/study/attachments/[0-9]+\"").Cast<Match>());
        Assert.Contains("capture=\"environment\"", after);
        Assert.Matches("<input[^>]+multiple[^>]+data-attachment-source=\"gallery\"", after);
        Assert.Matches("<input[^>]+multiple[^>]+data-attachment-source=\"file\"", after);
        var panel = await view.GetStringAsync($"/schedule/details/{id}?panel=true");
        Assert.Matches("<input[^>]+multiple[^>]+data-attachment-source=\"gallery\"", panel);
        Assert.Matches("<input[^>]+multiple[^>]+data-attachment-source=\"file\"", panel);

        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVQIHWP4z8DwHwAFgAI/ScLbtAAAAABJRU5ErkJggg==");
        using var mixed = await UploadBatch(view, id, token, json: true,
            ("anh.png", new ByteArrayContent(png)),
            ("anh-khac.png", new ByteArrayContent(png)),
            ("notes-large.txt", new StringContent(new string('a', 1_300_000))),
            ("outline-large.md", new StringContent(new string('b', 1_300_000))));
        Assert.Equal(HttpStatusCode.NoContent, mixed.StatusCode);
        var details = await view.GetStringAsync($"/schedule/details/{id}");
        Assert.Contains("anh-khac.png", details);
        Assert.Contains("notes-large.txt", details);
        Assert.Contains("outline-large.md", details);
        var imageUrl = WebUtility.HtmlDecode(Regex.Match(details, "href=\"(/study/attachments/[0-9]+[?]view=True)\"",
            RegexOptions.IgnoreCase).Groups[1].Value);
        Assert.NotEmpty(imageUrl);
        using var inlinePhoto = await view.GetAsync(imageUrl);
        Assert.Equal(HttpStatusCode.OK, inlinePhoto.StatusCode);
        Assert.Equal("image/png", inlinePhoto.Content.Headers.ContentType?.MediaType);
        Assert.Null(inlinePhoto.Content.Headers.ContentDisposition);
        Assert.Equal(png, await inlinePhoto.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await otherView.GetAsync(imageUrl)).StatusCode);

        using var fake = await UploadBatch(view, id, token, json: true,
            ("valid-first.txt", new StringContent("Valid text.")),
            ("anh.jpg", new StringContent("Invalid image.")));
        Assert.Equal(HttpStatusCode.BadRequest, fake.StatusCode);
        Assert.DoesNotContain("valid-first.txt", await view.GetStringAsync($"/schedule/details/{id}"));

        using var fill = await UploadBatch(view, id, token, json: false,
            Enumerable.Range(1, 4).Select(i => ($"extra-{i}.txt", (HttpContent)new StringContent("Ghi chú"))).ToArray());
        Assert.Equal(HttpStatusCode.Redirect, fill.StatusCode);
        using var overCapacity = await UploadBatch(view, id, token, json: true,
            ("over-a.txt", new StringContent("A")), ("over-b.txt", new StringContent("B")));
        Assert.Equal(HttpStatusCode.BadRequest, overCapacity.StatusCode);
        Assert.Contains("chỉ còn chỗ cho 1 tệp", (await overCapacity.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString());
        using var lastSlot = await Upload(view, id, token, "last.txt", "Ghi chú cuối");
        Assert.Equal(HttpStatusCode.Redirect, lastSlot.StatusCode);
        var full = await view.GetStringAsync($"/schedule/details/{id}");
        Assert.Contains("last.txt", full);
        Assert.DoesNotContain("over-a.txt", full);
        Assert.DoesNotContain("over-b.txt", full);
        Assert.DoesNotContain("data-attachment-form", full);
    }

    private static Task<HttpResponseMessage> Upload(HttpClient client, int id, string token, string name, string text) =>
        UploadBatch(client, id, token, json: false, (name, new StringContent(text, Encoding.UTF8)));

    private static async Task<HttpResponseMessage> UploadBatch(HttpClient client, int id, string token, bool json,
        params (string Name, HttpContent Content)[] files)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/study/attachments/{id}");
        using var form = new MultipartFormDataContent();
        if (json)
        {
            request.Headers.Add("X-CSRF-TOKEN", token);
            request.Headers.Accept.ParseAdd("application/json");
        }
        else form.Add(new StringContent(token), "__RequestVerificationToken");
        foreach (var file in files) form.Add(file.Content, "file", file.Name);
        request.Content = form;
        return await client.SendAsync(request);
    }

    private static async Task<RegisterInput> Authenticate(HttpClient client)
    {
        var name = "user" + Guid.NewGuid().ToString("N")[..10];
        var data = new RegisterInput { Username = name, FullName = "Học viên", Email = name + "@example.com",
            Password = "StudyPass123", ConfirmPassword = "StudyPass123", AcceptTerms = true };
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/auth/register", data)).StatusCode);
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginInput { Identifier = name, Password = data.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            (await login.Content.ReadFromJsonAsync<TokenPair>())!.AccessToken);
        return data;
    }

    private static async Task SignIn(HttpClient client, RegisterInput user)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["Identifier"] = user.Username,
            ["Password"] = user.Password, ["__RequestVerificationToken"] = await Token(client, "/account/login") });
        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync("/account/login", form)).StatusCode);
    }

    private static async Task<string> Token(HttpClient client, string url) => WebUtility.HtmlDecode(
        Regex.Match(await client.GetStringAsync(url),
            "name=\"(?:__RequestVerificationToken|csrf-token)\"[^>]*(?:value|content)=\"([^\"]+)\"").Groups[1].Value);
}
