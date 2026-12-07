using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Application.Services;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.AIProviders;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Tests.UnitTests;

public sealed class ScheduleAndAiTests
{
    [Fact]
    public void Sample_has_expected_schedule_and_nine_study_hours()
    {
        var doc = SampleSchedule.Build(SampleSchedule.Day, PlannerTime.DefaultZone);
        AiDocuments.Validate(doc);
        Assert.Empty(AiDocuments.Overlaps(doc));
        Assert.Equal(22, doc.ScheduleItems.Length);
        Assert.Equal(540, doc.ScheduleItems.Where(x => x.Type == "Study").Sum(x => x.DurationMinutes));
        var sleep = doc.ScheduleItems[^1];
        Assert.Equal(480, sleep.DurationMinutes);
        Assert.Equal(new DateOnly(2026, 12, 8), DateOnly.FromDateTime(AiDocuments.ReadTime(sleep.EndAt).Date));
        Assert.Contains(doc.ScheduleItems, x => x.Topics.Any(t => t.CodeLanguage == "SQL"));
        Assert.Contains(doc.ScheduleItems, x => x.Topics.Any(t => t.CodeLanguage == "C#"));
        var restored = AiDocuments.Parse(JsonSerializer.Serialize(doc, AiDocuments.Json));
        Assert.Equal(22, restored.ScheduleItems.Length);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{\"schemaVersion\":\"1.0\",\"extra\":null}")]
    public void Missing_data_and_invalid_structure_are_rejected(string json) =>
        Assert.Throws<PlannerException>(() => AiDocuments.Parse(json));

    [Fact]
    public void Overlap_excludes_touching_intervals_and_detects_collisions()
    {
        var doc = SampleSchedule.Build(SampleSchedule.Day, PlannerTime.DefaultZone);
        Assert.Empty(AiDocuments.Overlaps(doc));
        var rows = doc.ScheduleItems;
        rows[1] = rows[1] with { StartAt = rows[0].StartAt, DurationMinutes = 30 };
        Assert.Single(AiDocuments.Overlaps(doc));
    }

    [Fact]
    public void Schedule_duration_and_overnight_carry_use_half_open_ranges()
    {
        var start = new DateTime(2026, 12, 7, 23, 0, 0);
        var row = new ScheduleItem { Title = "Ngủ", CategoryId = 1, StartsAt = start, EndsAt = start.AddHours(8) };
        ScheduleService.Validate(row);
        Assert.Equal(480, row.PlannedMinutes);
        Assert.Equal(60, row.MinutesWithin(start.Date, start.Date.AddDays(1)));
        Assert.Equal(420, row.MinutesWithin(start.Date.AddDays(1), start.Date.AddDays(2)));
        row.EndsAt = start.AddMinutes(-1);
        Assert.Throws<ArgumentException>(() => ScheduleService.Validate(row));
    }

    [Fact]
    public void Dangerous_data_is_rejected_or_encoded_and_code_remains_text()
    {
        var doc = SampleSchedule.Build(SampleSchedule.Day, PlannerTime.DefaultZone);
        doc.ScheduleItems[0] = doc.ScheduleItems[0] with { Resources = ["javascript:alert(1)"] };
        Assert.Throws<PlannerException>(() => AiDocuments.Validate(doc));
        var rendered = SafeMarkdown.Render("<script>alert(1)</script>\n\n[bad](javascript:alert%281%29)\n\n```sql\nDROP TABLE Students;\n```").ToString();
        Assert.DoesNotContain("<script>", rendered);
        Assert.DoesNotContain("href=\"javascript:", rendered);
        Assert.Contains("DROP TABLE Students;", rendered);
    }

    [Fact]
    public void Provider_resources_can_be_filtered_without_relaxing_import_or_schedule_validation()
    {
        var doc = SampleSchedule.Build(SampleSchedule.Day, PlannerTime.DefaultZone);
        const string validLink = "https://example.com/lesson";
        doc.ScheduleItems[0] = doc.ScheduleItems[0] with
        {
            Resources = ["Đọc sách", validLink, "[Tài liệu](https://example.com)", "javascript:alert(1)", ""]
        };
        var json = JsonSerializer.Serialize(doc, AiDocuments.Json);
        var generated = AiDocuments.ParseGenerated(json);
        Assert.Equal(doc.ScheduleItems.Length, generated.ScheduleItems.Length);
        Assert.Equal(validLink, Assert.Single(generated.ScheduleItems[0].Resources));
        Assert.Contains(generated.Warnings, warning => warning.Contains("HTTP(S)"));
        Assert.Throws<PlannerException>(() => AiDocuments.Parse(json));
        AiDocuments.Validate(generated);

        doc.ScheduleItems[0] = doc.ScheduleItems[0] with { DurationMinutes = 0 };
        Assert.Throws<PlannerException>(() => AiDocuments.ParseGenerated(JsonSerializer.Serialize(doc, AiDocuments.Json)));
    }

    [Fact]
    public async Task OpenAi_without_credentials_returns_unavailable_before_http()
    {
        var provider = new OpenAiProvider(new Factory(_ => throw new InvalidOperationException()), Options.Create(new AiOptions()));
        var error = await Assert.ThrowsAsync<PlannerException>(() => provider.GenerateAsync(Request(), CancellationToken.None));
        Assert.Equal(503, error.Status);
    }

    [Theory]
    [InlineData(429)]
    [InlineData(504)]
    public async Task Provider_translates_rate_limit_and_timeout(int status)
    {
        using var fake = new Factory(_ => status == 429
            ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests))
            : throw new TaskCanceledException());
        var provider = new OpenAiProvider(fake, Options.Create(new AiOptions { ApiKey = "test-only", Model = "test" }));
        var error = await Assert.ThrowsAsync<PlannerException>(() => provider.GenerateAsync(Request(), CancellationToken.None));
        Assert.Equal(status, error.Status);
    }

    [Fact]
    public async Task Gemini_requests_a_schedule_schema_and_reads_the_generated_json()
    {
        var schedule = SampleSchedule.Build(SampleSchedule.Day, PlannerTime.DefaultZone);
        var json = JsonSerializer.Serialize(schedule, AiDocuments.Json);
        using var fake = new Factory(async message =>
        {
            Assert.Equal(HttpMethod.Post, message.Method);
            Assert.Equal("/v1beta/models/gemini-3.5-flash-lite:generateContent", message.RequestUri!.AbsolutePath);
            Assert.Equal("test-only", Assert.Single(message.Headers.GetValues("x-goog-api-key")));
            using var body = JsonDocument.Parse(await message.Content!.ReadAsStringAsync());
            var root = body.RootElement;
            var generation = root.GetProperty("generationConfig");
            Assert.Equal("application/json", generation.GetProperty("responseMimeType").GetString());
            Assert.True(generation.GetProperty("responseJsonSchema").GetProperty("properties").TryGetProperty("scheduleItems", out _));
            Assert.Contains(PlannerTime.DefaultZone, root.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString());
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = System.Net.Http.Json.JsonContent.Create(new
                {
                    candidates = new[] { new
                    {
                        finishReason = "STOP",
                        content = new { parts = new[] { new { text = "Internal reasoning", thought = true }, new { text = json, thought = false } } }
                    } },
                    usageMetadata = new { promptTokenCount = 120, candidatesTokenCount = 250 }
                })
            };
        });
        var provider = new GeminiProvider(fake, Options.Create(new AiOptions { ApiKey = "test-only", Model = "gemini-3.5-flash-lite" }));
        var result = await provider.GenerateAsync(Request(), CancellationToken.None);
        Assert.Equal(schedule.Date, AiDocuments.Parse(result.Json).Date);
        Assert.Equal(120, result.InputTokens);
        Assert.Equal(250, result.OutputTokens);
    }

    [Theory]
    [InlineData(403, 502)]
    [InlineData(429, 429)]
    [InlineData(503, 503)]
    public async Task Gemini_reports_provider_errors_without_returning_the_upstream_body(int providerStatus, int expectedStatus)
    {
        using var fake = new Factory(_ => Task.FromResult(new HttpResponseMessage((HttpStatusCode)providerStatus)
        {
            Content = new StringContent("upstream body")
        }));
        var provider = new GeminiProvider(fake, Options.Create(new AiOptions { ApiKey = "test-only", Model = "gemini-3.5-flash-lite" }));
        var error = await Assert.ThrowsAsync<PlannerException>(() => provider.GenerateAsync(Request(), CancellationToken.None));
        Assert.Equal(expectedStatus, error.Status);
        Assert.DoesNotContain("upstream body", error.Message);
    }

    [Fact]
    public async Task Gemini_rejects_incomplete_results_and_missing_credentials()
    {
        using var fake = new Factory(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"candidates":[{"finishReason":"MAX_TOKENS"}]}""")
        }));
        var truncated = new GeminiProvider(fake, Options.Create(new AiOptions { ApiKey = "test-only", Model = "gemini-3.5-flash-lite" }));
        var error = await Assert.ThrowsAsync<PlannerException>(() => truncated.GenerateAsync(Request(), CancellationToken.None));
        Assert.Equal(502, error.Status);
        Assert.Contains("giới hạn độ dài", error.Message);
        using var noHttp = new Factory(_ => throw new InvalidOperationException("HTTP should not be called."));
        var missing = new GeminiProvider(noHttp, Options.Create(new AiOptions { Model = "gemini-3.5-flash-lite" }));
        error = await Assert.ThrowsAsync<PlannerException>(() => missing.GenerateAsync(Request(), CancellationToken.None));
        Assert.Equal(503, error.Status);
    }

    private static AiProviderRequest Request() => new(new GenerateInput
        { Date = SampleSchedule.Day, Prompt = "Tạo lịch học thử nghiệm" }, PlannerTime.DefaultZone, "");

    private sealed class Factory(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : IHttpClientFactory, IDisposable
    {
        private readonly Handler _handler = new(send);
        public HttpClient CreateClient(string name) => new(_handler, false) { BaseAddress = new Uri("https://localhost/") };
        public void Dispose() => _handler.Dispose();
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request);
    }
}
