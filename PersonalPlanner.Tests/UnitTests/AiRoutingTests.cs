
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.AIProviders;
using PersonalPlanner.Infrastructure.Services;
using Xunit;

namespace PersonalPlanner.Tests.UnitTests;

public sealed class AiRoutingTests
{
    [Theory]
    [InlineData("""{"taskIds":[5,3]}""", true)]
    [InlineData("""{"taskIds":[8]}""", false)]
    [InlineData("""{"taskIds":[5,5]}""", false)]
    [InlineData("""{"taskIds":["5"]}""", false)]
    public void Ranking_accepts_only_supplied_distinct_ids(string json, bool valid)
    {
        var result = AiTaskPriorities.Validate(json, new HashSet<int> { 3, 5 });
        if (valid) Assert.Equal(new[] { 5, 3 }, result);
        else Assert.Empty(result);
    }

    [Theory]
    [InlineData(200, "Groq", 1)]
    [InlineData(429, "Gemini", 1)]
    [InlineData(503, "Gemini", 2)]
    [InlineData(401, "Gemini", 1)]
    public async Task Groq_structured_output_retries_transient_errors_and_falls_back_to_free(int code, string provider, int calls)
    {
        var request = Request();
        var json = JsonSerializer.Serialize(SampleSchedule.Build(request.Input.Date!.Value, request.TimeZone), AiDocuments.Json);
        var attempts = 0;
        var options = TestOptions();
        var groq = new GroqProvider(new Factory(async message =>
        {
            attempts++;
            Assert.Equal("/openai/v1/chat/completions", message.RequestUri!.AbsolutePath);
            Assert.Equal("Bearer", message.Headers.Authorization?.Scheme);
            using var body = JsonDocument.Parse(await message.Content!.ReadAsStringAsync());
            Assert.True(body.RootElement.GetProperty("response_format").GetProperty("json_schema").GetProperty("strict").GetBoolean());
            var response = new HttpResponseMessage((HttpStatusCode)code) { Content = JsonContent.Create(new
            {
                choices = new[] { new { finish_reason = "stop", message = new { content = json } } },
                usage = new { prompt_tokens = 20, completion_tokens = 100 }
            }) };
            if (code == 429) response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(1));
            return response;
        }), options);
        var backup = new Stub("Gemini", json);
        var paid = new Stub("OpenAI", json);
        var runtime = new AiRuntime(TimeProvider.System);
        var router = new AiProviderRouter(options, null!, runtime, TimeProvider.System, [groq, backup, paid]);
        var result = await router.RouteAsync(request,
            new([new("Groq", "openai/gpt-oss-20b", true), new("Gemini", "free", true), new("OpenAI", "paid", true)], false, 5, 2000, 0),
            null, CancellationToken.None);
        Assert.Equal(provider, result.Provider);
        Assert.Equal(calls, attempts);
        Assert.Equal(calls, runtime.Read("Groq").Calls);
        Assert.Equal(0, paid.Calls);
    }

    [Fact]
    public async Task Router_rejects_invalid_json_and_skips_paid_provider_without_consent()
    {
        var options = TestOptions();
        var paid = new Stub("OpenAI", "{}");
        var failing = new Stub("Groq", "{}");
        var router = new AiProviderRouter(options, null!, new(TimeProvider.System), TimeProvider.System, [failing, paid]);
        await Assert.ThrowsAsync<PlannerException>(() => router.RouteAsync(Request(),
            new([new("Groq", "openai/gpt-oss-20b", true), new("OpenAI", "paid", true)], false, 5, 2000, 0), null, CancellationToken.None));
        Assert.Equal(1, failing.Calls);
        Assert.Equal(0, paid.Calls);
    }

    private static AiProviderRequest Request() => new(new() { Date = SampleSchedule.Day, Prompt = "Lập lịch cho một ngày." }, "Asia/Ho_Chi_Minh", "");
    private static IOptions<AiOptions> TestOptions() => Options.Create(new AiOptions
    {
        Groq = new() { ApiKey = "test" }, Gemini = new() { ApiKey = "test" }, OpenAI = new() { ApiKey = "test" }
    });
    private sealed class Stub(string name, string json) : IAiProvider
    {
        public string Name => name;
        public string Model => "";
        public int Calls { get; private set; }
        public Task<AiProviderResult> GenerateAsync(AiProviderRequest request, CancellationToken token)
        {
            Calls++;
            return Task.FromResult(new AiProviderResult(json));
        }
    }
    private sealed class Factory(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new Handler(send)) { BaseAddress = new Uri("https://example.invalid") };
    }
    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request);
    }
}
