using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.Controllers;

[Authorize, AutoValidateAntiforgeryToken, Route("focus")]
public sealed class FocusController(CurrentUser me, Productivity productivity, PlannerSchedules schedules) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var zone = await me.ZoneAsync();
        var range = PlannerTime.Day(PlannerTime.Today(zone), zone);
        ViewBag.Zone = zone;
        ViewBag.Items = await schedules.RangeAsync(me.Id, range.Start, range.End, ct);
        return View(await productivity.HistoryAsync(me.Id, ct));
    }

    [HttpGet("current")]
    public async Task<IActionResult> Current(CancellationToken ct) => Ok(await productivity.RunningAsync(me.Id, ct));

    [HttpPost("start")]
    public async Task<IActionResult> Start(FocusInput input, CancellationToken ct) =>
        ModelState.IsValid ? Ok(await productivity.StartAsync(me.Id, input, ct)) : ValidationProblem(ModelState);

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
