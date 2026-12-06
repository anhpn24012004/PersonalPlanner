using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.Authentication;
using PersonalPlanner.Infrastructure.Services;

namespace PersonalPlanner.Tests.IntegrationTests;

public sealed class ProductivityFlows(PlannerFactory factory) : IClassFixture<PlannerFactory>
{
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
    }

    private static async Task<HttpResponseMessage> Upload(HttpClient client, int id, string token, string name, string text)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/study/attachments/{id}");
        request.Headers.Add("X-CSRF-TOKEN", token);
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(text, Encoding.UTF8), "file", name);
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
