using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.AIProviders;
using PersonalPlanner.Web.ViewModels;

namespace PersonalPlanner.Web.Controllers;

[AllowAnonymous]
public sealed class HomeController : Controller
{
    [HttpGet("/")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Index(DateOnly? date) =>
        User.Identity?.IsAuthenticated == true
            ? RedirectToAction("Index", "Dashboard", new { date = date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) })
            : View();

    [HttpGet("/lich-minh-hoa")]
    public IActionResult Demo(string? nhom)
    {
        var sample = SampleSchedule.Build(SampleSchedule.Day, PlannerTime.DefaultZone);
        var group = nhom is "hoc-tap" or "sinh-hoat" ? nhom : null;
        var items = group switch
        {
            "hoc-tap" => sample.ScheduleItems.Where(item => item.Type == "Study").ToArray(),
            "sinh-hoat" => sample.ScheduleItems.Where(item => item.Type != "Study").ToArray(),
            _ => sample.ScheduleItems
        };
        return View(new HomeDemoPage(items, group));
    }

    [HttpGet("/tinh-nang")]
    public IActionResult Features() => View();
}
