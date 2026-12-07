using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.Controllers;

[ApiController, Authorize, AutoValidateAntiforgeryToken, Route("ai/planning"), RequestSizeLimit(32_768)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PlanningController(CurrentUser me, PlanningAssistant assistant) : ControllerBase
{
    [HttpGet]
    public async Task<PlanningView> State(CancellationToken ct) =>
        await assistant.ReadAsync(me.Id, await me.ZoneAsync(), ct);

    [HttpPost, EnableRateLimiting("planning")]
    public async Task<PlanningView> Change(PlanningCommand command, CancellationToken ct) =>
        await assistant.ChangeAsync(me.Id, await me.ZoneAsync(), command, ct);

    [HttpPost("generate"), EnableRateLimiting("ai")]
    public async Task<PlanningView> Generate([FromQuery] int revision, CancellationToken ct) =>
        await assistant.GenerateAsync(me.Id, await me.ZoneAsync(), revision, ct);
}
