using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.IdentityModel.Tokens;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.AIProviders;
using PersonalPlanner.Infrastructure.Authentication;
using PersonalPlanner.Infrastructure.Services;

namespace PersonalPlanner.Tests.IntegrationTests;

public sealed class WebFlows(PlannerFactory factory) : IClassFixture<PlannerFactory>
{
    [Fact]
    public async Task Registers_with_identity_rejects_duplicates_and_invalid_password_and_rotates_sessions()
    {
        using var client = factory.Client();
        var user = User();
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/auth/register", user)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/register",
            new { user.FullName, Username = "extra" + user.Username, user.Email, user.Password, user.ConfirmPassword, user.AcceptTerms })).StatusCode);
        var weak = User("1234");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/register", weak)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login",
            new LoginInput { Identifier = user.Username, Password = "invalid" })).StatusCode);
        var pair = await Login(client, user.Username, user.Password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", pair.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
        var claims = new JwtSecurityTokenHandler().ReadJwtToken(pair.AccessToken).Claims;
        Assert.Contains(claims, x => x.Type == "role" && x.Value == "User");
        Assert.DoesNotContain(claims, x => x.Type == "role" && x.Value == "Admin");
        var segments = pair.AccessToken.Split('.');
        segments[2] = (segments[2][0] == 'a' ? "b" : "a") + segments[2][1..];
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", string.Join(".", segments));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Expired(claims));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        var rotation = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshInput(pair.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, rotation.StatusCode);
        var next = (await rotation.Content.ReadFromJsonAsync<TokenPair>())!;
        Assert.NotEqual(pair.RefreshToken, next.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/refresh", new RefreshInput(pair.RefreshToken))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/refresh", new RefreshInput(next.RefreshToken))).StatusCode);
        var latest = await Login(client, user.Email, user.Password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", latest.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/refresh", new RefreshInput(latest.RefreshToken))).StatusCode);
    }

    [Fact]
    public async Task Schedule_and_draft_owner_boundaries_checklist_and_concurrent_confirm()
    {
        using var a = factory.Client();
        using var b = factory.Client();
        var user = User();
        await RegisterAndAuth(a, user);
        await RegisterAndAuth(b, User());
        var day = SampleSchedule.Day;
        var document = SampleSchedule.Build(day, PlannerTime.DefaultZone);
        var imported = await a.PostAsJsonAsync("/api/ai/schedules/import", document);
        Assert.Equal(HttpStatusCode.OK, imported.StatusCode);
        var draft = (await imported.Content.ReadFromJsonAsync<DraftPreview>())!;
        Assert.Empty(draft.Conflicts);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/ai/schedules/drafts/{draft.Id}")).StatusCode);
        var before = await a.GetFromJsonAsync<JsonElement>($"/api/schedules?date={day:yyyy-MM-dd}");
        Assert.Equal(0, before.GetArrayLength());
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            a.PostAsJsonAsync($"/api/ai/schedules/drafts/{draft.Id}/confirm", new { mode = "merge" })));
        Assert.All(results, x => Assert.Equal(HttpStatusCode.OK, x.StatusCode));
        var confirms = await Task.WhenAll(results.Select(x => x.Content.ReadFromJsonAsync<Confirmation>()));
        Assert.All(confirms, x => Assert.Equal(22, x!.SavedCount));
        Assert.Single(confirms, x => x!.AlreadyConfirmed);

        var rows = await a.GetFromJsonAsync<JsonElement>($"/api/schedules?date={day:yyyy-MM-dd}");
        Assert.Equal(22, rows.GetArrayLength());
        var ca = rows.EnumerateArray().First(x => x.GetProperty("title").GetString()!.StartsWith("IELTS", StringComparison.Ordinal));
        var id = ca.GetProperty("id").GetInt32();
        Assert.Equal(90, ca.GetProperty("plannedMinutes").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/schedules/{id}")).StatusCode);
        var checks = await a.GetFromJsonAsync<JsonElement>($"/api/schedules/{id}/checklists");
        var check = checks[0].GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.NotFound, (await b.PatchAsJsonAsync($"/api/checklists/{check}", new { done = true })).StatusCode);
        var changed = await a.PatchAsJsonAsync($"/api/checklists/{check}", new { done = true });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.True((await changed.Content.ReadFromJsonAsync<CheckResult>())!.Progress > 0);
        var next = await a.GetFromJsonAsync<JsonElement>($"/api/schedules?date={day.AddDays(1):yyyy-MM-dd}");
        Assert.Single(next.EnumerateArray());
        Assert.Equal(480, next[0].GetProperty("plannedMinutes").GetInt32());

        var data = await a.GetFromJsonAsync<JsonElement>($"/api/schedules/{id}");
        var input = data.GetProperty("data").Deserialize<ScheduleInput>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        input.Title = "Chồng lịch";
        Assert.Equal(HttpStatusCode.Conflict, (await a.PostAsJsonAsync("/api/schedules", input)).StatusCode);
        input.End = input.Start!.Value.AddMinutes(-1);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync("/api/schedules", input)).StatusCode);
        input.Start = day.AddDays(2).ToDateTime(new TimeOnly(7, 0));
        input.End = input.Start.Value.AddMinutes(45);
        input.Title = "Ôn tập";
        input.Repeat = RepeatInterval.Daily;
        input.RepeatUntil = input.Start.Value.AddDays(2);
        var fresh = await a.PostAsJsonAsync("/api/schedules", input);
        Assert.Equal(HttpStatusCode.Created, fresh.StatusCode);
        var repeat = await a.GetFromJsonAsync<JsonElement>($"/api/schedules?date={day.AddDays(4):yyyy-MM-dd}");
        Assert.Single(repeat.EnumerateArray());
    }

    [Fact]
    public async Task Mock_ai_enforces_quota_and_cookie_routes_enforce_csrf_and_role()
    {
        var user = User();
        using var api = factory.Client();
        await RegisterAndAuth(api, user);
        var prompt = new GenerateInput { Date = SampleSchedule.Day, Prompt = "Tạo lịch học 9 giờ" };
        var generated = await api.PostAsJsonAsync("/api/ai/schedules/generate", prompt);
        Assert.Equal(HttpStatusCode.OK, generated.StatusCode);
        Assert.Equal("Mock", (await generated.Content.ReadFromJsonAsync<DraftPreview>())!.Source);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await api.PostAsJsonAsync("/api/ai/schedules/generate", prompt)).StatusCode);

        using var mvc = factory.Client(true);
        await CookieLogin(mvc, user.Username, user.Password);
        using var dashboardRedirect = await mvc.GetAsync("/?date=2026-12-07");
        Assert.Equal(HttpStatusCode.Redirect, dashboardRedirect.StatusCode);
        Assert.Equal("/dashboard?date=2026-12-07", dashboardRedirect.Headers.Location!.OriginalString);
        Assert.Contains("data-dashboard", await mvc.GetStringAsync(dashboardRedirect.Headers.Location));
        Assert.Equal(HttpStatusCode.Unauthorized, (await mvc.GetAsync("/api/auth/me")).StatusCode);
        var forbidden = await mvc.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, forbidden.StatusCode);
        Assert.Contains("/account/denied", forbidden.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.BadRequest, (await mvc.PostAsync("/account/logout", null)).StatusCode);
        var token = await Csrf(mvc, "/dashboard");
        using var end = new HttpRequestMessage(HttpMethod.Post, "/account/logout");
        end.Headers.Add("X-CSRF-TOKEN", token);
        Assert.Equal(HttpStatusCode.Redirect, (await mvc.SendAsync(end)).StatusCode);
        var home = await mvc.GetStringAsync("/");
        Assert.Contains("Lên lịch cho", WebUtility.HtmlDecode(home));
        Assert.Contains("href=\"/account/register\"", home);
        Assert.Contains("href=\"/account/login\"", home);
        Assert.DoesNotContain("data-dashboard", home);
        Assert.Equal(HttpStatusCode.Redirect, (await mvc.GetAsync("/dashboard")).StatusCode);

        using var admin = factory.Client(true);
        await CookieLogin(admin, "testadmin", factory.AdminPassword);
        var adminPage = await admin.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, adminPage.StatusCode);
    }

    [Fact]
    public async Task Account_form_errors_return_html_and_api_rate_limit_returns_problem_json()
    {
        await using var browserFactory = new PlannerFactory();
        using var client = browserFactory.Client();
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml");

        for (var attempt = 0; attempt < 20; attempt++)
        {
            using var response = await client.PostAsync("/account/login", null);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        }

        using var limited = await client.PostAsync("/account/login", null);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("text/html", limited.Content.Headers.ContentType?.MediaType);
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Contains("href=\"/account/login\"", await limited.Content.ReadAsStringAsync());

        client.DefaultRequestHeaders.Accept.Clear();
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        using var api = await client.PostAsJsonAsync("/api/auth/login", new LoginInput());
        Assert.Equal(HttpStatusCode.TooManyRequests, api.StatusCode);
        Assert.Equal("application/problem+json", api.Content.Headers.ContentType?.MediaType);
    }

    internal static async Task CookieLogin(HttpClient client, string identifier, string password)
    {
        var token = await Csrf(client, "/account/login");
        var data = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Identifier"] = identifier, ["Password"] = password, ["__RequestVerificationToken"] = token
        });
        var response = await client.PostAsync("/account/login", data);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), x => x.Contains("__Host-Planner=") &&
            x.Contains("secure", StringComparison.OrdinalIgnoreCase) && x.Contains("httponly", StringComparison.OrdinalIgnoreCase));
    }

    internal static async Task<string> Csrf(HttpClient client, string path)
    {
        var html = await client.GetStringAsync(path);
        var match = Regex.Match(html, "name=\"(?:__RequestVerificationToken|csrf-token)\"[^>]*(?:value|content)=\"([^\"]+)\"");
        Assert.True(match.Success);
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private string Expired(IEnumerable<Claim> claims)
    {
        var token = new JwtSecurityToken("PersonalPlanner", "PersonalPlannerApi", claims, DateTime.UtcNow.AddHours(-2),
            DateTime.UtcNow.AddHours(-1), new SigningCredentials(new SymmetricSecurityKey(Convert.FromBase64String(factory.SigningKey)),
                SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    internal static async Task RegisterAndAuth(HttpClient client, RegisterInput user)
    {
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/auth/register", user)).StatusCode);
        var pair = await Login(client, user.Username, user.Password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", pair.AccessToken);
    }

    private static async Task<TokenPair> Login(HttpClient client, string id, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginInput { Identifier = id, Password = password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TokenPair>())!;
    }

    internal static RegisterInput User(string? password = null)
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        password ??= "TestPass123";
        return new RegisterInput { FullName = "Lê Minh", Username = "user" + suffix, Email = suffix + "@example.com",
            Password = password, ConfirmPassword = password, AcceptTerms = true };
    }
}
