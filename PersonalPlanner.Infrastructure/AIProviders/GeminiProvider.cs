using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PersonalPlanner.Application.Models;

namespace PersonalPlanner.Infrastructure.AIProviders;

public sealed class GeminiProvider(IHttpClientFactory clients, IOptions<AiOptions> settings) : IAiProvider
{
    public string Name => "Gemini";
    public string Model => (string.IsNullOrWhiteSpace(settings.Value.Endpoint(Name).Model) ?
        settings.Value.Model : settings.Value.Endpoint(Name).Model).Trim();

    public async Task<AiProviderResult> GenerateAsync(AiProviderRequest request, CancellationToken token)
    {
        var options = settings.Value;
        var endpoint = options.Endpoint(Name);
        var model = request.ModelOverride ?? Model;
        var key = request.ModelOverride == null ? endpoint.ApiKey ?? options.ApiKey : endpoint.ApiKey;
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(model))
            throw new PlannerException("Chưa cấu hình Gemini API key và model. Có thể nhập JSON thủ công.", 503);
        if (model.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))
            throw new PlannerException("Ai:Model cần là mã model Gemini, ví dụ gemini-3.5-flash-lite.", 503);

        using var schema = JsonDocument.Parse(ScheduleAiContent.ReadSchema());
        using var message = new HttpRequestMessage(HttpMethod.Post, $"v1beta/models/{model}:generateContent");
        message.Headers.Add("x-goog-api-key", key.Trim());
        message.Content = JsonContent.Create(new
        {
            systemInstruction = new { parts = new[] { new { text = AiDocuments.Instructions } } },
            contents = new[] { new { role = "user", parts = new[] { new { text = ScheduleAiContent.SerializeInput(request) } } } },
            generationConfig = new
            {
                maxOutputTokens = request.TokenLimit ?? options.MaxOutputTokens,
                responseMimeType = "application/json",
                responseJsonSchema = schema.RootElement
            }
        });

        try
        {
            using var client = clients.CreateClient(Name);
            using var response = await client.SendAsync(message, token);
            if (request.ModelOverride != null) AiHttp.EnsureSuccess(response);
            else if (!response.IsSuccessStatusCode)
                throw Failure(response.StatusCode);

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            var root = document.RootElement;
            if (!root.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
                throw new PlannerException("Gemini chưa trả về lịch. Hãy thử điều chỉnh yêu cầu.", 502);

            var candidate = candidates[0];
            var reason = candidate.TryGetProperty("finishReason", out var finish) ? finish.GetString() : null;
            if (reason == "MAX_TOKENS")
                throw new PlannerException("Gemini chưa hoàn tất lịch trong giới hạn độ dài. Hãy thử yêu cầu ngắn hơn.", 502);
            if (reason != "STOP")
                throw new PlannerException("Gemini chưa hoàn tất lịch. Hãy thử điều chỉnh yêu cầu.", 502);

            var parts = candidate.GetProperty("content").GetProperty("parts");
            var json = string.Concat(parts.EnumerateArray()
                .Where(part => !part.TryGetProperty("thought", out var thought) || thought.ValueKind != JsonValueKind.True)
                .Select(part => part.TryGetProperty("text", out var text) ? text.GetString() : null));
            if (string.IsNullOrWhiteSpace(json))
                throw new PlannerException("Gemini chưa trả về nội dung lịch có thể đọc.", 502);

            root.TryGetProperty("usageMetadata", out var usage);
            return new(json, ReadTokenCount(usage, "promptTokenCount"), ReadTokenCount(usage, "candidatesTokenCount"));
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new PlannerException("Gemini phản hồi quá thời hạn.", 504);
        }
        catch (HttpRequestException)
        {
            throw new PlannerException("Không kết nối được Gemini.", request.ModelOverride == null ? 502 : 503);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new PlannerException("Phản hồi Gemini không đọc được.", 502);
        }
    }

    private static PlannerException Failure(HttpStatusCode status) => status switch
    {
        HttpStatusCode.TooManyRequests => new("Gemini đang giới hạn lượt gọi. Hãy kiểm tra hạn mức hoặc thử lại sau.", 429),
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
            new("Gemini từ chối truy cập. Hãy kiểm tra API key và quyền Gemini API của dự án Google.", 502),
        HttpStatusCode.NotFound => new("Gemini không tìm thấy model đã chọn. Hãy kiểm tra Ai:Model trong Google AI Studio.", 502),
        HttpStatusCode.BadRequest => new("Gemini từ chối yêu cầu. Hãy kiểm tra API key, tên model và khả năng trả JSON của model.", 502),
        HttpStatusCode.ServiceUnavailable => new("Gemini đang tạm thời quá tải. Hãy thử lại sau.", 503),
        _ => new("Gemini không xử lý được yêu cầu. Hãy thử lại sau.", 502)
    };

    private static int? ReadTokenCount(JsonElement usage, string name) =>
        usage.ValueKind == JsonValueKind.Object && usage.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;
}
