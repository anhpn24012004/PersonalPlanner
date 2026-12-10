
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.AIProviders;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Policy = "ManageSystem"), AutoValidateAntiforgeryToken, Route("admin/ai")]
public sealed class AiSettingsController(AiRoutingSettings settings, AiProviderRouter router, AiRuntime runtime,
    IOptions<AiOptions> configuration, IHttpClientFactory clients) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var policy = await settings.ReadAsync(ct);
        var names = policy.Routes.Select(x => x.Provider).Concat(AiProviderRouter.Known).Distinct();
        ViewBag.RuntimeMode = configuration.Value.Provider;
        ViewBag.Rows = names.Select(name =>
        {
            var endpoint = configuration.Value.Endpoint(name);
            var rule = policy.Routes.SingleOrDefault(x => x.Provider == name) ?? new(name, endpoint.Model, false);
            return new AiSettingRow(rule, !string.IsNullOrWhiteSpace(endpoint.ApiKey),
                AiProviderRouter.IsPaid(name, endpoint, rule.Model), runtime.Read(name));
        }).ToArray();
        return View(policy);
    }

    [HttpPost("")]
    public async Task<IActionResult> Save(string[] names, string?[] models, int[] order, string[] enabled, bool allowPaid,
        int totalSeconds, int tokenLimit, int paidAttemptsPerDay, CancellationToken ct)
    {
        if (names.Length != 4 || models.Length != 4 || order.Length != 4 || !order.Order().SequenceEqual(new[] { 1, 2, 3, 4 }))
            ModelState.AddModelError("routing", "Mỗi nhà cung cấp cần một thứ hạng riêng từ 1 đến 4.");
        if (ModelState.IsValid)
        {
            try
            {
                await settings.SaveAsync(new(names.Select((name, i) => (Rule: new AiRouteRule(name,
                    models[i]?.Trim() ?? "", enabled.Contains(name)), Position: order[i]))
                    .OrderBy(x => x.Position).Select(x => x.Rule).ToArray(),
                    allowPaid, totalSeconds, tokenLimit, paidAttemptsPerDay), ct);
                TempData["Notice"] = "Đã lưu cấu hình AI.";
            }
            catch (PlannerException ex) { ModelState.AddError(ex); }
        }
        if (!ModelState.IsValid) this.KeepFormErrors("ai-routing");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("test"), EnableRateLimiting("ai")]
    public async Task<IActionResult> Test(string name, string mode, CancellationToken ct)
    {
        if (!AiProviderRouter.Known.Contains(name) || mode is not ("connection" or "structured")) return BadRequest();
        try
        {
            if (mode == "connection")
            {
                var endpoint = configuration.Value.Endpoint(name);
                var key = endpoint.ApiKey?.Trim();
                if (string.IsNullOrEmpty(key)) throw new PlannerException("Thiếu API key.");
                using var client = clients.CreateClient(name);
                var path = name switch { "Groq" => "openai/v1/models", "Gemini" => "v1beta/models", "OpenRouter" => "api/v1/key", _ => "v1/models" };
                using var message = new HttpRequestMessage(HttpMethod.Get, path);
                if (name == "Gemini") message.Headers.Add("x-goog-api-key", key);
                else message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (!response.IsSuccessStatusCode) throw new PlannerException($"Nhà cung cấp trả mã HTTP {(int)response.StatusCode}.");
                TempData["Notice"] = $"Kết nối {name} thành công.";
            }
            else
            {
                const string zone = "Asia/Ho_Chi_Minh";
                var day = PlannerTime.Today(zone).AddDays(1);
                var input = new GenerateInput { Date = day, Prompt = "Tạo đúng một mục nghỉ ngơi 15 phút từ 10:00, không có tài liệu hoặc chủ đề." };
                await router.RouteAsync(new(input, zone, ""), await settings.ReadAsync(ct), name, ct);
                TempData["Notice"] = $"{name} đã trả lịch hợp lệ theo schema.";
            }
        }
        catch (Exception ex) when (ex is PlannerException or HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            TempData["Error"] = ex is PlannerException ? ex.Message : "Kết nối thất bại hoặc đã hết thời gian chờ.";
        }
        return RedirectToAction(nameof(Index));
    }
}

public sealed record AiSettingRow(AiRouteRule Rule, bool Configured, bool Paid, AiProviderHealth Health);
