using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Authentication;
using PersonalPlanner.Infrastructure.Data;
using PersonalPlanner.Infrastructure.Identity;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Policy = "ManageSystem"), AutoValidateAntiforgeryToken, Route("admin")]
public sealed class OverviewController(PlannerDb db, CurrentUser me, UserManager<PlannerUser> users, JwtSessions tokens) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(int page, string? q, CancellationToken ct)
    {
        var all = db.Users.AsNoTracking();
        var filtered = all;
        if (!string.IsNullOrWhiteSpace(q) && q.Length <= 200)
            filtered = filtered.Where(x => x.FullName.Contains(q) || x.UserName!.Contains(q) || x.Email!.Contains(q));
        ViewBag.UserCount = await all.CountAsync(ct);
        ViewBag.DisabledCount = await all.CountAsync(x => x.Disabled, ct);
        ViewBag.AiCount = await db.AiHistory.CountAsync(ct);
        ViewBag.AiFailed = await db.AiHistory.CountAsync(x => x.Status == "Failed", ct);
        ViewBag.Limit = await db.SystemOptions.Where(x => x.Id == 1).Select(x => x.DailyAiLimit).SingleOrDefaultAsync(ct);
        ViewBag.Query = q;
        ViewBag.Page = Math.Clamp(page, 1, 1000);
        ViewBag.Usage = await db.AiHistory.AsNoTracking().GroupBy(x => new { x.Provider, x.Status })
            .Select(g => new AdminUsage(g.Key.Provider, g.Key.Status, g.Count(), g.Sum(x => x.InputTokens ?? 0),
                g.Sum(x => x.OutputTokens ?? 0))).ToListAsync(ct);
        var adminRole = db.Roles.Where(x => x.NormalizedName == "ADMIN").Select(x => x.Id);
        var rows = await filtered.OrderBy(x => x.UserName).Skip((Math.Clamp(page, 1, 1000) - 1) * 30).Take(30)
            .Select(x => new AdminUser(x.Id, x.FullName, x.UserName!, x.Email!, x.Disabled, x.EmailConfirmed, x.LastLoginAt, x.LockoutEnd,
                db.UserRoles.Any(r => r.UserId == x.Id && adminRole.Contains(r.RoleId))))
            .ToListAsync(ct);
        return View(rows);
    }

    [HttpPost("user/{id}/state")]
    public async Task<IActionResult> State(string id, bool disabled, CancellationToken ct)
    {
        if (id == me.Id) throw new PlannerException("Bạn không thể khóa tài khoản đang dùng.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("auth:" + id, ct);
        var user = await users.FindByIdAsync(id) ?? throw new PlannerException("Không tìm thấy tài khoản.", 404);
        if (await users.IsInRoleAsync(user, "Admin")) throw new PlannerException("Thay đổi quản trị viên cần thực hiện từ cấu hình hệ thống.");
        user.Disabled = disabled;
        if (!disabled)
        {
            user.LockoutEnd = null;
            user.AccessFailedCount = 0;
        }
        if (!(await users.UpdateSecurityStampAsync(user)).Succeeded) throw new PlannerException("Tài khoản đã được cập nhật.", 409);
        await tokens.RevokeAllInTransactionAsync(user.Id, ct);
        db.AuditEvents.Add(new AuditEvent { UserId = me.Id, EventType = disabled ? "AccountDisabled" : "AccountEnabled" });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        TempData["Notice"] = disabled ? "Đã khóa tài khoản." : "Đã mở khóa tài khoản.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("quota")]
    public async Task<IActionResult> Quota(int limit, CancellationToken ct)
    {
        if (limit is < 1 or > 100 || !ModelState.IsValid)
        {
            if (ModelState.IsValid) ModelState.AddModelError("limit", "Giới hạn cần từ 1 đến 100.");
            this.KeepFormErrors("admin-quota");
            return RedirectToAction(nameof(Index));
        }
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("admin-options", ct);
        var row = await db.SystemOptions.SingleOrDefaultAsync(x => x.Id == 1, ct);
        if (row is null) db.SystemOptions.Add(new SystemOptions { DailyAiLimit = limit });
        else row.DailyAiLimit = limit;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        TempData["Notice"] = "Đã cập nhật giới hạn AI.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("user/{id}/role")]
    public async Task<IActionResult> Role(string id, bool promote, string password, CancellationToken ct)
    {
        if (id == me.Id) throw new PlannerException("Không thể thay đổi quyền của tài khoản đang dùng.");
        var actor = await me.GetAsync();
        if (string.IsNullOrWhiteSpace(password) || !await users.CheckPasswordAsync(actor, password))
        {
            ModelState.AddModelError("password", "Mật khẩu xác nhận chưa đúng.");
            this.KeepFormErrors($"admin-role-{id}");
            return RedirectToAction(nameof(Index));
        }
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("admin-roles", ct);
        await db.LockAsync("auth:" + id, ct);
        if (!await users.IsInRoleAsync(actor, "Admin")) return Forbid();
        var target = await users.FindByIdAsync(id) ?? throw new PlannerException("Không tìm thấy tài khoản.", 404);
        if (target.Disabled && promote) throw new PlannerException("Cần mở khóa tài khoản trước khi cấp quyền quản trị.");
        var targetAdmin = await users.IsInRoleAsync(target, "Admin");
        if (targetAdmin != promote)
        {
            var update = promote ? await users.AddToRoleAsync(target, "Admin") : await users.RemoveFromRoleAsync(target, "Admin");
            if (!update.Succeeded || !(await users.UpdateSecurityStampAsync(target)).Succeeded)
                throw new PlannerException("Chưa cập nhật được vai trò.", 409);
            await tokens.RevokeAllInTransactionAsync(target.Id, ct);
            db.AuditEvents.Add(new AuditEvent { UserId = actor.Id, EventType = promote ? "AdminRoleGranted" : "AdminRoleRemoved" });
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        TempData["Notice"] = "Đã cập nhật vai trò.";
        return RedirectToAction(nameof(Index));
    }
}

public sealed record AdminUser(string Id, string FullName, string Username, string Email, bool Disabled, bool Verified,
    DateTime? LastLogin, DateTimeOffset? LockedUntil, bool IsAdmin);
public sealed record AdminUsage(string Provider, string Status, int Count, int InputTokens, int OutputTokens);
