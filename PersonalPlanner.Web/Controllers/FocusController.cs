using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;
using PersonalPlanner.Web.ViewModels;

namespace PersonalPlanner.Web.Controllers;

[Authorize, AutoValidateAntiforgeryToken, Route("focus")]
public sealed class FocusController(CurrentUser me, Productivity productivity) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewBag.Availability = await productivity.FocusOptionsAsync(me.Id, ct);
        return View(await HistoryModelAsync(ct));
    }

    [HttpGet("history"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> History(CancellationToken ct) =>
        PartialView("_FocusHistory", await HistoryModelAsync(ct));

    private async Task<FocusHistoryView> HistoryModelAsync(CancellationToken ct) =>
        new(await productivity.HistoryAsync(me.Id, ct), await me.ZoneAsync());

    [HttpGet("available"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<FocusOptions> Available(CancellationToken ct) => productivity.FocusOptionsAsync(me.Id, ct);

    [HttpGet("current"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Current(CancellationToken ct) => Ok(await productivity.RunningAsync(me.Id, ct));

    [HttpPost("start")]
    public async Task<IActionResult> Start(FocusInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try { return Ok(await productivity.StartAsync(me.Id, input, ct)); }
        catch (PlannerException ex) when (ex.Field != null)
        {
            ModelState.AddError(ex);
            return ValidationProblem(ModelState);
        }
    }

    [HttpPost("{id:int}/{actionName:regex(^(pause|resume|stop|reset)$)}")]
    public Task<FocusSnapshot> Change(int id, string actionName, CancellationToken ct) =>
        productivity.FocusActionAsync(me.Id, id, actionName, ct);
}

[ApiController, Authorize(Policy = "Api"), Route("api/focus")]
public sealed class FocusApiController(CurrentUser me, Productivity productivity) : ControllerBase
{
    [HttpPost("start")]
    public Task<FocusSnapshot> Start(FocusInput input, CancellationToken ct) => productivity.StartAsync(me.Id, input, ct);
    [HttpPost("{id:int}/{actionName:regex(^(pause|resume|stop|reset)$)}")]
    public Task<FocusSnapshot> Change(int id, string actionName, CancellationToken ct) => productivity.FocusActionAsync(me.Id, id, actionName, ct);
    [HttpGet("history")]
    public Task<IReadOnlyList<FocusSnapshot>> History(CancellationToken ct) => productivity.HistoryAsync(me.Id, ct);
}
