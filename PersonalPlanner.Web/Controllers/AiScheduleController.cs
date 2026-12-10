using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.AIProviders;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;
using PersonalPlanner.Web.ViewModels;

namespace PersonalPlanner.Web.Controllers;

[Authorize, AutoValidateAntiforgeryToken, Route("ai")]
public sealed class AiScheduleController(CurrentUser me, AiSchedules ai, IAiProvider provider) : Controller
{
    [HttpGet("")]
    public IActionResult Index(int page, string? prompt, DateOnly? date)
    {
        if (page > 0 || prompt is not null) return RedirectToAction(nameof(Advanced), new { page, prompt, date });
        ViewBag.PreferredDate = date?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        ViewBag.IsMock = provider.Name == "Mock";
        return View("Assistant");
    }

    [HttpGet("advanced")]
    public async Task<IActionResult> Advanced(int page, string? prompt, DateOnly? date, CancellationToken ct) =>
        View("Index", await PageAsync(new GenerateInput { Date = date ?? PlannerTime.Today(await me.ZoneAsync()), Prompt = prompt ?? "" }, page, ct));

    [HttpPost("project-plan")]
    public async Task<IActionResult> ProjectPlan(DateOnly? date, int? task, bool rankWithAi, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || date is null) throw new PlannerException("Chọn ngày cần lập lịch.", field: "date");
            var draft = await ai.PlanProjectsAsync(me.Id, await me.ZoneAsync(), date.Value, ct, task: task, rankWithAi: rankWithAi);
            return RedirectToAction(nameof(Draft), new { id = draft.Id });
        }
        catch (PlannerException ex)
        {
            ModelState.AddModelError("date", ex.Message);
            this.KeepFormErrors("project-plan");
            return RedirectToAction(nameof(Index), new { date });
        }
    }

    [HttpPost("generate"), EnableRateLimiting("ai")]
    public async Task<IActionResult> Generate([Bind(Prefix = "Input")] GenerateInput input, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try { return RedirectToAction(nameof(Draft), new { id = (await ai.GenerateAsync(me.Id, await me.ZoneAsync(), input, ct)).Id }); }
            catch (PlannerException ex) { ModelState.AddError(ex, "Input."); Response.StatusCode = ex.Status; }
        }
        return View("Index", await PageAsync(input, 1, ct));
    }

    [HttpPost("generate-json"), EnableRateLimiting("ai")]
    public async Task<IActionResult> GenerateJson([Bind(Prefix = "Input")] GenerateInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var result = await ai.GenerateAsync(me.Id, await me.ZoneAsync(), input, ct);
            return Ok(new { url = Url.Action(nameof(Draft), new { id = result.Id }) });
        }
        catch (PlannerException ex) when (ex.Field != null)
        {
            ModelState.AddError(ex, "Input.");
            return ValidationProblem(modelStateDictionary: ModelState, statusCode: ex.Status);
        }
    }

    [HttpGet("import")]
    public IActionResult Import() => View();

    [HttpPost("import"), RequestSizeLimit(300_000), RequestFormLimits(ValueLengthLimit = 260_000, MultipartBodyLengthLimit = 300_000)]
    public async Task<IActionResult> Import(string? json, IFormFile? file, CancellationToken ct)
    {
        try
        {
            if (file is not null)
            {
                if (file.Length is <= 0 or > AiDocuments.MaxBytes ||
                    !Path.GetExtension(file.FileName).Equals(".json", StringComparison.OrdinalIgnoreCase))
                    throw new PlannerException("Chọn tệp .json tối đa 250 KB.");
                using var reader = new StreamReader(file.OpenReadStream());
                json = await reader.ReadToEndAsync(ct);
            }
            var draft = await ai.ImportAsync(me.Id, json ?? "", ct);
            return RedirectToAction(nameof(Draft), new { id = draft.Id });
        }
        catch (PlannerException ex) { ModelState.AddModelError(file == null ? "json" : "file", ex.Message); return View(model: json); }
    }

    [HttpPost("sample")]
    public async Task<IActionResult> Sample(CancellationToken ct) =>
        RedirectToAction(nameof(Draft), new { id = (await ai.SampleAsync(me.Id, await me.ZoneAsync(), ct)).Id });

    [HttpGet("draft/{id:guid}")]
    public async Task<IActionResult> Draft(Guid id, CancellationToken ct) => View(await ai.PreviewAsync(me.Id, id, ct));

    [HttpPost("draft/{id:guid}"), RequestSizeLimit(300_000), RequestFormLimits(ValueLengthLimit = 260_000)]
    public async Task<IActionResult> Update(Guid id, string json, CancellationToken ct)
    {
        try { await ai.UpdateAsync(me.Id, id, json, ct); return RedirectToAction(nameof(Draft), new { id }); }
        catch (PlannerException ex) when (ex.Status != 404)
        {
            ModelState.AddModelError("json", ex.Message);
            ViewBag.Json = json;
            return View("Draft", await ai.PreviewAsync(me.Id, id, ct));
        }
    }

    [HttpPost("draft/{id:guid}/confirm")]
    public async Task<IActionResult> Confirm(Guid id, string mode, CancellationToken ct)
    {
        try
        {
            var result = await ai.ConfirmAsync(me.Id, id, mode, ct);
            TempData["Notice"] = result.AlreadyConfirmed ? "Bản nháp đã được xác nhận trước đó." : $"Đã lưu {result.SavedCount} công việc.";
            return RedirectToAction("Index", "Schedule", new { date = result.Day });
        }
        catch (PlannerException ex) when (ex.Status != 404)
        {
            ModelState.AddModelError("mode", ex.Message);
            this.KeepFormErrors("confirm-draft");
            return RedirectToAction(nameof(Draft), new { id });
        }
    }

    [HttpPost("draft/{id:guid}/delete")]
    public async Task<IActionResult> DeleteDraft(Guid id, CancellationToken ct)
    {
        await ai.DeleteDraftAsync(me.Id, id, ct);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("draft/{id:guid}/regenerate"), EnableRateLimiting("ai")]
    public async Task<IActionResult> Regenerate(Guid id, int? index, CancellationToken ct)
    {
        try
        {
            var result = await ai.RegenerateAsync(me.Id, id, index, ct);
            TempData["Notice"] = "Đã tạo bản nháp mới từ lịch này.";
            return RedirectToAction(nameof(Draft), new { id = result.Id });
        }
        catch (PlannerException ex) when (ex.Status != 404)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Draft), new { id });
        }
    }

    [HttpGet("draft/{id:guid}/export")]
    public async Task<IActionResult> Export(Guid id, CancellationToken ct) => File(
        JsonSerializer.SerializeToUtf8Bytes((await ai.PreviewAsync(me.Id, id, ct)).Document, AiDocuments.Json),
        "application/json", "lich-nhap.json");

    [HttpPost("history/{id:long}/delete")]
    public async Task<IActionResult> DeleteHistory(long id, CancellationToken ct)
    {
        if (await ai.DeleteHistoryAsync(me.Id, id, ct) == 0) return NotFound();
        return RedirectToAction(nameof(Advanced));
    }

    [HttpGet("schema")]
    public ContentResult Schema() => Content(ScheduleAiContent.ReadSchema(), "application/schema+json");

    private async Task<AiPage> PageAsync(GenerateInput input, int page, CancellationToken ct) =>
        new(input, await ai.HistoryAsync(me.Id, page, ct), provider.Name, Math.Max(page, 1),
            await ai.QuotaAsync(me.Id, await me.ZoneAsync(), ct), await ai.RecentDraftsAsync(me.Id, ct));
}
