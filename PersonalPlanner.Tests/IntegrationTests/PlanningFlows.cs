using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.AIProviders;
using PersonalPlanner.Infrastructure.Services;
using static PersonalPlanner.Tests.IntegrationTests.WebFlows;

namespace PersonalPlanner.Tests.IntegrationTests;

public sealed class PlanningFlows(PlannerFactory factory) : IClassFixture<PlannerFactory>
{
    [Fact]
    public async Task Existing_draft_can_be_confirmed_using_the_owners_category_kind()
    {
        var user = User();
        using var api = factory.Client();
        await RegisterAndAuth(api, user);
        using var mvc = factory.Client(true);
        await CookieLogin(mvc, user.Username, user.Password);
        var token = await Csrf(mvc, "/categories");
        const string category = "Ăn uống thử nghiệm";
        var day = SampleSchedule.Day;
        var sample = SampleSchedule.Build(day, PlannerTime.DefaultZone);
        var meals = sample.ScheduleItems.Where(item => item.Title is "Ăn sáng" or "Ăn trưa").ToArray();
        var document = sample with { ScheduleItems =
            [meals[0] with { Category = category, Type = "Personal" }, meals[1] with { Category = category, Type = "Rest" }] };
        using var import = await api.PostAsJsonAsync("/api/ai/schedules/import", document);
        Assert.True(import.IsSuccessStatusCode, await import.Content.ReadAsStringAsync());
        var draft = (await import.Content.ReadFromJsonAsync<DraftPreview>())!;

        using var create = new HttpRequestMessage(HttpMethod.Post, "/categories")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Name"] = category, ["Kind"] = "Personal", ["Color"] = "#4385E0", ["Icon"] = "A"
            })
        };
        create.Headers.Add("X-CSRF-TOKEN", token);
        using var categoryResult = await mvc.SendAsync(create);
        Assert.Equal(HttpStatusCode.Redirect, categoryResult.StatusCode);
        var categoryUrl = new Uri(mvc.BaseAddress!, categoryResult.Headers.Location!);
        var categoryId = int.Parse(categoryUrl.Query.Split('=')[^1]);

        var draftUrl = $"/ai/draft/{draft.Id}";
        var preview = await mvc.GetStringAsync(draftUrl);
        Assert.Contains(category + "» dùng loại của danh mục", WebUtility.HtmlDecode(preview));
        using var confirm = new HttpRequestMessage(HttpMethod.Post, draftUrl + "/confirm")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["mode"] = "merge" })
        };
        confirm.Headers.Add("X-CSRF-TOKEN", token);
        using var result = await mvc.SendAsync(confirm);
        Assert.Equal(HttpStatusCode.Redirect, result.StatusCode);
        Assert.StartsWith("/schedule", result.Headers.Location!.OriginalString);
        var rows = await api.GetFromJsonAsync<JsonElement>($"/api/schedules?date={day:yyyy-MM-dd}&category={categoryId}");
        Assert.Equal(2, rows.GetArrayLength());
        var saved = (await api.GetFromJsonAsync<AiDocument>($"/api/schedules/export?date={day:yyyy-MM-dd}"))!;
        Assert.All(saved.ScheduleItems, item =>
        {
            Assert.Equal(category, item.Category);
            Assert.Equal("Personal", item.Type);
        });
    }

    [Fact]
    public async Task Planning_assistant_resumes_and_checks_answers_before_saving_a_private_draft()
    {
        var user = User();
        var otherUser = User();
        using var api = factory.Client();
        await RegisterAndAuth(api, user);
        await RegisterAndAuth(api, otherUser);
        using var mvc = factory.Client(true);
        using var stranger = factory.Client(true);
        await CookieLogin(mvc, user.Username, user.Password);
        await CookieLogin(stranger, otherUser.Username, otherUser.Password);
        var token = await Csrf(mvc, "/ai");
        Assert.Contains("data-ai-generate", await mvc.GetStringAsync("/ai/advanced"));
        Assert.Equal(HttpStatusCode.OK, (await mvc.GetAsync("/ai/import")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await mvc.PostAsJsonAsync("/ai/planning", new { revision = 0, action = "restart" })).StatusCode);

        var view = await Read();
        Assert.Equal("NotStarted", view.Status);
        view = await Change("answer", "date", new { day = SampleSchedule.Day });
        Assert.Equal("hours", view.Question!.Key);
        Assert.Equal(view.Revision, (await Read()).Revision);
        Assert.Equal("NotStarted", (await stranger.GetFromJsonAsync<PlanningView>("/ai/planning"))!.Status);

        using (var stale = await Post("/ai/planning", new { revision = 0, action = "restart" }))
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        view = await Change("answer", "hours", new { wake = "07:00", sleep = "22:00" });
        view = await Change("answer", "fixed", new { blocks = new[] { new { title = "Test hẹn", start = "12:00", end = "11:00" } } });
        view = await Change("answer", "activities", new { selected = new[] { "personal" } });
        Assert.Equal(9, view.Total);
        view = await Change("review");
        Assert.Contains(view.Issues, issue => issue.Step == "fixed");
        using (var invalid = await Post($"/ai/planning/generate?revision={view.Revision}"))
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        view = await Change("go", "fixed");
        view = await Change("skip", "fixed");
        view = await Change("review");
        Assert.Empty(view.Issues);
        using (var result = await Post($"/ai/planning/generate?revision={view.Revision}"))
        {
            Assert.True(result.IsSuccessStatusCode, await result.Content.ReadAsStringAsync());
            view = (await result.Content.ReadFromJsonAsync<PlanningView>())!;
        }
        Assert.Equal("Preview", view.Status);
        Assert.NotNull(view.DraftId);
        Assert.Equal(view.DraftId, (await Read()).DraftId);
        var draftUrl = $"/ai/draft/{view.DraftId}";
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(draftUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await mvc.GetAsync(draftUrl)).StatusCode);

        using var confirm = new HttpRequestMessage(HttpMethod.Post, $"{draftUrl}/confirm")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["mode"] = "merge" })
        };
        confirm.Headers.Add("X-CSRF-TOKEN", token);
        Assert.Equal(HttpStatusCode.Redirect, (await mvc.SendAsync(confirm)).StatusCode);
        view = await Read();
        Assert.Equal("Completed", view.Status);
        Assert.Equal(SampleSchedule.Day, view.SavedDay);
        view = await Change("restart");
        view = await Change("answer", "date", new { day = SampleSchedule.Day.AddDays(1) });
        view = await Change("reuse");
        Assert.Equal("ReadyToGenerate", view.Status);
        Assert.Contains(view.Answers, answer => answer.Step == "study" && answer.Lines.Any(line => line.Contains("IELTS")));
        view = await Change("cancel");
        Assert.Equal("Cancelled", (await Read()).Status);

        async Task<PlanningView> Read() => (await mvc.GetFromJsonAsync<PlanningView>("/ai/planning"))!;
        async Task<PlanningView> Change(string action, string? step = null, object? values = null)
        {
            using var response = await Post("/ai/planning", new { revision = view.Revision, action, step, values });
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<PlanningView>())!;
        }

        async Task<HttpResponseMessage> Post(string path, object? body = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path);
            if (body is not null) request.Content = JsonContent.Create(body);
            request.Headers.Add("X-CSRF-TOKEN", token);
            return await mvc.SendAsync(request);
        }
    }
}
