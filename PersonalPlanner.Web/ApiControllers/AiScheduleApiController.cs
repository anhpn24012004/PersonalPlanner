using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.ApiControllers;

public sealed record ConfirmInput(string Mode);
[ApiController, Authorize(Policy = "Api"), Route("api/ai"), RequestSizeLimit(300_000)]
public sealed class AiScheduleApiController(CurrentUser me, AiSchedules ai) : ControllerBase
{
    [HttpPost("schedules/generate"), EnableRateLimiting("ai")]
    public async Task<DraftPreview> Generate(GenerateInput input, CancellationToken ct) =>
        await ai.GenerateAsync(me.Id, await me.ZoneAsync(), input, ct);

    [HttpPost("schedules/validate")]
    public IActionResult Validate(JsonElement json)
    {
        var doc = AiDocuments.Parse(json.GetRawText());
        return Ok(new { doc.Date, Count = doc.ScheduleItems.Length, Conflicts = AiDocuments.Overlaps(doc) });
    }

    [HttpPost("schedules/import")]
    public Task<DraftPreview> Import(JsonElement json, CancellationToken ct) => ai.ImportAsync(me.Id, json.GetRawText(), ct);

    [HttpGet("schedules/drafts/{id:guid}")]
    public Task<DraftPreview> Draft(Guid id, CancellationToken ct) => ai.PreviewAsync(me.Id, id, ct);

    [HttpPut("schedules/drafts/{id:guid}")]
    public Task<DraftPreview> Update(Guid id, JsonElement json, CancellationToken ct) => ai.UpdateAsync(me.Id, id, json.GetRawText(), ct);

    [HttpPost("schedules/drafts/{id:guid}/confirm")]
    public Task<Confirmation> Confirm(Guid id, ConfirmInput data, CancellationToken ct) => ai.ConfirmAsync(me.Id, id, data.Mode, ct);

    [HttpDelete("schedules/drafts/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await ai.DeleteDraftAsync(me.Id, id, ct);
        return NoContent();
    }

    [HttpGet("history")]
    public async Task<IActionResult> History(int page, CancellationToken ct) => Ok((await ai.HistoryAsync(me.Id, page, ct))
        .Select(x => new { x.Id, x.Prompt, x.Day, x.Provider, x.Model, x.Status, x.InputTokens, x.OutputTokens, x.Error,
            x.CreatedAt, x.CompletedAt, x.DraftId }));

    [HttpDelete("history/{id:long}")]
    public async Task<IActionResult> DeleteHistory(long id, CancellationToken ct) =>
        await ai.DeleteHistoryAsync(me.Id, id, ct) == 0 ? NotFound() : NoContent();
}
