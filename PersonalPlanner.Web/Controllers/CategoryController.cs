using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.Services;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.Controllers;

[Authorize, AutoValidateAntiforgeryToken, Route("categories")]
public sealed class CategoryController(CurrentUser me, PlannerSchedules planner) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(int? id, CancellationToken ct)
    {
        var rows = await planner.CategoriesAsync(me.Id, ct);
        var row = rows.SingleOrDefault(x => x.Id == id);
        if (id.HasValue && row is null) return NotFound();
        ViewBag.Categories = rows;
        ViewBag.Id = id ?? 0;
        return View(row is null ? new CategoryInput() : new CategoryInput
        {
            Name = row.Name, Color = row.Color, Icon = row.Icon, Kind = row.Kind,
            Description = row.Description, Level = row.Level, Objective = row.Objective
        });
    }

    [HttpPost("")]
    public async Task<IActionResult> Save(int id, CategoryInput input, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var category = await planner.SaveCategoryAsync(me.Id, id, input, ct);
                TempData["Notice"] = "Đã lưu danh mục.";
                return RedirectToAction(nameof(Index), new { id = category.Id });
            }
            catch (PlannerException ex) when (ex.Status != 404) { ModelState.AddModelError("", ex.Message); }
        }
        ViewBag.Categories = await planner.CategoriesAsync(me.Id, ct);
        ViewBag.Id = id;
        return View("Index", input);
    }
}
