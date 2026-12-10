using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Application.Services;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Web.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Policy = "ManageSystem"), AutoValidateAntiforgeryToken, Route("admin/categories")]
public sealed class PresetsController(PlannerDb db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(int id, CancellationToken ct)
    {
        var rows = await db.CategoryPresets.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct);
        var row = rows.FirstOrDefault(x => x.Id == id);
        if (id != 0 && row is null) return NotFound();
        return Page(id, rows, row is null ? new CategoryInput() :
            new CategoryInput { Name = row.Name, Color = row.Color, Icon = row.Icon, Kind = row.Kind });
    }

    [HttpPost("")]
    public async Task<IActionResult> Save(int id, CategoryInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("preset-categories", ct);
        var rows = await db.CategoryPresets.OrderBy(x => x.Name).ToListAsync(ct);
        var row = id == 0 ? new CategoryPreset() : rows.SingleOrDefault(x => x.Id == id);
        if (row is null) return NotFound();
        var name = input.Name.Trim();
        if (name.Length == 0) ModelState.AddModelError(nameof(input.Name), "Nhập tên danh mục.");
        else if (rows.Any(x => x.Id != id && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            ModelState.AddModelError(nameof(input.Name), "Tên đã được dùng.");
        if (!ScheduleService.ValidColor(input.Color)) ModelState.AddModelError(nameof(input.Color), "Nhập mã màu hợp lệ.");
        if (!ModelState.IsValid) return Page(id, rows, input);
        row.Name = name;
        row.Color = input.Color;
        row.Icon = input.Icon;
        row.Kind = input.Kind;
        if (id == 0) db.Add(row);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        TempData["Notice"] = "Đã cập nhật danh mục mặc định.";
        return RedirectToAction(nameof(Index), new { id = row.Id });
    }

    private IActionResult Page(int id, IReadOnlyList<CategoryPreset> rows, CategoryInput input)
    {
        ViewBag.Presets = rows;
        ViewBag.Id = id;
        return View("Index", input);
    }
}
