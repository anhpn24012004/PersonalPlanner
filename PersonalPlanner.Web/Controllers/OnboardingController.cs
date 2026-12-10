using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.Data;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.Controllers;

[Authorize, AutoValidateAntiforgeryToken, Route("setup")]
public sealed class OnboardingController(CurrentUser me, Onboarding onboarding, PlannerDb db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var page = await onboarding.ReadAsync(me.Id, ct);
        return page.Completed ? RedirectToAction(nameof(Preferences)) : View(page);
    }

    [HttpPost("")]
    public async Task<IActionResult> Change(int revision, string operation, SetupAnswers input, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await onboarding.ChangeAsync(me.Id, await me.ZoneAsync(), revision, operation, input, ct);
                if (operation is "later" or "confirm") return RedirectToAction("Index", "Dashboard");
            }
            catch (PlannerException ex) { ModelState.AddError(ex); }
        }
        this.KeepFormErrors("setup-step");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("suggest"), EnableRateLimiting("ai")]
    public async Task<IActionResult> Suggest(int revision, CancellationToken ct)
    {
        try { await onboarding.SuggestAsync(me.Id, await me.ZoneAsync(), revision, ct); }
        catch (PlannerException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("preferences")]
    public async Task<IActionResult> Preferences(CancellationToken ct)
    {
        var saved = await db.PersonalPreferences.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == me.Id, ct);
        return View(saved is null ? new SetupAnswers() : new SetupAnswers
            { Wake = saved.Wake, Sleep = saved.Sleep, Daily = saved.DailyMinutes, WeeklyHours = saved.WeeklyMinutes / 60 });
    }

    [HttpPost("preferences")]
    public async Task<IActionResult> Preferences(SetupAnswers input, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try { await onboarding.SavePreferencesAsync(me.Id, input, ct); TempData["Notice"] = "Đã lưu sở thích lập lịch."; }
            catch (PlannerException ex) { ModelState.AddError(ex); }
        }
        return View(input);
    }
}
