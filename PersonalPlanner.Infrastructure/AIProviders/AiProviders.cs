using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PersonalPlanner.Application.Models;

namespace PersonalPlanner.Infrastructure.AIProviders;

public sealed class AiOptions
{
    public string Provider { get; set; } = "Mock";
    public string Model { get; set; } = "";
    public string? ApiKey { get; set; }
    public int TimeoutSeconds { get; set; } = 90;
    public int MaxOutputTokens { get; set; } = 12000;
    public int MaxRequestsPerUserPerDay { get; set; } = 10;
    public int HistoryRetentionDays { get; set; } = 90;
    public int TotalTimeoutSeconds { get; set; } = 40;
    public bool AllowPaid { get; set; }
    public string[] RouteOrder { get; set; } = ["Groq", "Gemini", "OpenRouter", "OpenAI"];
    public AiEndpoint Groq { get; set; } = new() { Model = "openai/gpt-oss-20b" };
    public AiEndpoint Gemini { get; set; } = new();
    public AiEndpoint OpenRouter { get; set; } = new();
    public AiEndpoint OpenAI { get; set; } = new() { Paid = true };

    public AiEndpoint Endpoint(string name)
    {
        var endpoint = name switch
        {
            "Groq" => Groq, "Gemini" => Gemini, "OpenRouter" => OpenRouter, "OpenAI" => OpenAI,
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };
        return Provider == name && !string.IsNullOrWhiteSpace(ApiKey)
            ? endpoint with { ApiKey = ApiKey, Model = string.IsNullOrWhiteSpace(Model) ? endpoint.Model : Model }
            : endpoint;
    }
}

public sealed record AiEndpoint
{
    public string? ApiKey { get; set; }
    public string Model { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public bool Paid { get; set; }
}

public sealed class OpenAiProvider(IHttpClientFactory clients, IOptions<AiOptions> settings) : IAiProvider
{
    public string Name => "OpenAI";
    public string Model => string.IsNullOrWhiteSpace(settings.Value.Endpoint(Name).Model) ?
        settings.Value.Model : settings.Value.Endpoint(Name).Model;

    public async Task<AiProviderResult> GenerateAsync(AiProviderRequest request, CancellationToken token)
    {
        var options = settings.Value;
        var endpoint = options.Endpoint(Name);
        var key = request.ModelOverride == null ? endpoint.ApiKey ?? options.ApiKey : endpoint.ApiKey;
        var model = request.ModelOverride ?? Model;
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(model))
            throw new PlannerException("Chưa cấu hình OpenAI API key và model. Có thể nhập JSON thủ công.", 503);
        using var schema = JsonDocument.Parse(ScheduleAiContent.ReadSchema());
        using var message = new HttpRequestMessage(HttpMethod.Post, "v1/responses");
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key.Trim());
        message.Content = JsonContent.Create(new
        {
            model, store = false, instructions = AiDocuments.Instructions,
            input = ScheduleAiContent.SerializeInput(request),
            max_output_tokens = request.TokenLimit ?? options.MaxOutputTokens,
            text = new { format = new { type = "json_schema", name = "planner_schedule", strict = true, schema = schema.RootElement } }
        });
        try
        {
            using var client = clients.CreateClient(Name);
            using var response = await client.SendAsync(message, token);
            if (request.ModelOverride != null) AiHttp.EnsureSuccess(response);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new PlannerException("OpenAI đang giới hạn lượt gọi. Hãy thử lại sau.", 429);
            if (!response.IsSuccessStatusCode)
                throw new PlannerException("OpenAI không xử lý được yêu cầu. Kiểm tra cấu hình và hạn mức.", 502);
            using var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            var root = result.RootElement;
            if (!root.TryGetProperty("status", out var status) || status.GetString() != "completed")
                throw new PlannerException("Kết quả OpenAI chưa hoàn chỉnh. Hãy thử yêu cầu ngắn hơn.", 502);
            foreach (var entry in root.GetProperty("output").EnumerateArray())
            {
                if (!entry.TryGetProperty("content", out var content)) continue;
                foreach (var part in content.EnumerateArray())
                {
                    if (part.GetProperty("type").GetString() == "output_text")
                    {
                        root.TryGetProperty("usage", out var usage);
                        return new(part.GetProperty("text").GetString() ?? "", Number(usage, "input_tokens"),
                            Number(usage, "output_tokens"));
                    }
                }
            }
            throw new PlannerException("OpenAI chưa trả về lịch có thể đọc.", 502);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new PlannerException("OpenAI phản hồi quá thời hạn.", 504);
        }
        catch (HttpRequestException)
        {
            throw new PlannerException("Không kết nối được OpenAI.", request.ModelOverride == null ? 502 : 503);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new PlannerException("Phản hồi OpenAI không đọc được.", 502);
        }
    }

    private static int? Number(JsonElement json, string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var value) && value.TryGetInt32(out var number)
        ? number : null;
}

public sealed class MockAiProvider : IAiProvider
{
    public string Name => "Mock";
    public string Model => "Mô phỏng";
    public Task<AiProviderResult> GenerateAsync(AiProviderRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var doc = SampleSchedule.Build(request.Input.Date!.Value, request.TimeZone) with
        {
            Title = "Lịch mẫu mô phỏng",
            Warnings = ["Chế độ Mock dùng lịch mẫu 9 giờ. Prompt và thời gian tùy chọn không được gửi đến AI."]
        };
        if (request.ProjectDay is { } day)
        {
            var date = request.Input.Date.Value;
            var start = date.ToDateTime(new TimeOnly(9, 0));
            var zone = PlannerTime.Zone(request.TimeZone);
            var from = new DateTimeOffset(start, zone.GetUtcOffset(start));
            var minutes = Math.Min(day.Minutes, 30);
            doc = doc with
            {
                Title = "Nhiệm vụ mẫu trong ngày",
                Summary = "Ví dụ định dạng cho đề xuất theo ngày.",
                Warnings = ["Chế độ Mock dùng nhiệm vụ mẫu."],
                ScheduleItems = [new("Thực hành một bài ngắn", day.Category, day.Kind.ToString(), from.ToString("O"),
                    from.AddMinutes(minutes).ToString("O"), minutes, "Medium", "Áp dụng nội dung gần nhất của dự án.",
                    [], [], ["Ghi lại điều đã làm được."], [], "")]
            };
        }
        else if (request.Anchor is { } anchor)
        {
            var topic = new AiTopic("Thực hành và ôn tập", Math.Min(anchor.DurationMinutes, 15),
                "Ôn lại khái niệm chính rồi thực hành một ví dụ nhỏ.", "Viết tóm tắt một khái niệm bằng lời của bạn.", null, null,
                ["Tự làm một bài tập ngắn."], ["Ghi lại một điều cần ôn."]);
            doc = doc with { ScheduleItems = [anchor with
            {
                Notes = "Nội dung mô phỏng.", Topics = anchor.Type == "Study" ? [topic] : []
            }] };
        }
        return Task.FromResult(new AiProviderResult(JsonSerializer.Serialize(doc, AiDocuments.Json)));
    }
}
