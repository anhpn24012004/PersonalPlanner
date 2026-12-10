using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.Authentication;
using PersonalPlanner.Infrastructure.Data;
using PersonalPlanner.Infrastructure.Identity;
using PersonalPlanner.Web.Extensions;
using PersonalPlanner.Web.ViewModels;

namespace PersonalPlanner.Web.Controllers;

[Authorize, AutoValidateAntiforgeryToken, Route("profile")]
public sealed class ProfileController(CurrentUser me, UserManager<PlannerUser> users, SignInManager<PlannerUser> signIn,
    JwtSessions sessions, PlannerDb db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var row = await me.GetAsync();
        return await Page(new ProfileInput { FullName = row.FullName, TimeZone = row.TimeZone, DarkMode = row.DarkMode,
            NotificationsEnabled = row.NotificationsEnabled }, row, ct);
    }

    [HttpPost("")]
    public async Task<IActionResult> Save([Bind(Prefix = "Input")] ProfileInput input, CancellationToken ct)
    {
        var row = await me.GetAsync();
        try
        {
            if (string.IsNullOrWhiteSpace(input.TimeZone) || input.TimeZone != "UTC" && !input.TimeZone.Contains('/'))
                throw new TimeZoneNotFoundException();
            _ = PlannerTime.Zone(input.TimeZone);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
        { ModelState.AddModelError("Input.TimeZone", "Múi giờ IANA không hợp lệ."); }
        if (ModelState.IsValid)
        {
            row.FullName = input.FullName.Trim();
            if (row.FullName.Length == 0) ModelState.AddModelError("Input.FullName", "Nhập họ tên.");
            else
            {
                row.TimeZone = PlannerTime.Zone(input.TimeZone).Id;
                row.DarkMode = input.DarkMode;
                row.NotificationsEnabled = input.NotificationsEnabled;
                var result = await users.UpdateAsync(row);
                if (result.Succeeded) { TempData["Notice"] = "Đã lưu hồ sơ."; return RedirectToAction(nameof(Index)); }
                ModelState.AddModelError("", "Hồ sơ vừa được thay đổi. Hãy thử lại.");
            }
        }
        return await Page(input, row, ct);
    }

    [HttpPost("theme")]
    public async Task<IActionResult> Theme(bool dark)
    {
        var row = await me.GetAsync();
        row.DarkMode = dark;
        if (!(await users.UpdateAsync(row)).Succeeded) return Conflict();
        return NoContent();
    }

    [HttpGet("avatar")]
    public async Task<IActionResult> Avatar()
    {
        var row = await me.GetAsync();
        if (row.Avatar is null) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        return File(row.Avatar, "image/png");
    }

    [HttpPost("avatar"), RequestSizeLimit(1_060_000), RequestFormLimits(MultipartBodyLengthLimit = 1_060_000)]
    public async Task<IActionResult> Upload(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length is < 33 or > 1_048_576 ||
            !Path.GetExtension(file.FileName).Equals(".png", StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError("file", "Chọn ảnh PNG tối đa 1 MB.");
            this.KeepFormErrors("avatar");
            return RedirectToAction(nameof(Index));
        }
        using var stream = new MemoryStream();
        await file.CopyToAsync(stream, ct);
        var bytes = stream.ToArray();
        var width = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16, 4));
        var height = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20, 4));
        if (!bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
            !bytes.AsSpan(12, 4).SequenceEqual("IHDR"u8) || width is 0 or > 4096 || height is 0 or > 4096)
        {
            ModelState.AddModelError("file", "Nội dung ảnh PNG không hợp lệ.");
            this.KeepFormErrors("avatar");
            return RedirectToAction(nameof(Index));
        }
        var row = await me.GetAsync();
        row.Avatar = bytes;
        var updated = await users.UpdateAsync(row);
        TempData[updated.Succeeded ? "Notice" : "Error"] = updated.Succeeded ? "Đã cập nhật ảnh đại diện." : "Chưa cập nhật được ảnh.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("password")]
    public async Task<IActionResult> Password(PasswordInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            this.KeepFormErrors("password");
            return RedirectToAction(nameof(Index));
        }
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("auth:" + me.Id, ct);
        var row = await me.GetAsync();
        var updated = await users.ChangePasswordAsync(row, input.Current, input.New);
        if (!updated.Succeeded)
        {
            foreach (var error in updated.Errors)
            {
                if (error.Code == "PasswordMismatch")
                    ModelState.AddModelError(nameof(input.Current), "Mật khẩu hiện tại không đúng.");
                else if (error.Code.StartsWith("Password", StringComparison.Ordinal))
                    ModelState.AddModelError(nameof(input.New), "Mật khẩu mới cần ít nhất 8 ký tự, có chữ hoa, chữ thường và số.");
                else
                    ModelState.AddModelError("", "Chưa đổi được mật khẩu. Hãy thử lại.");
            }
            this.KeepFormErrors("password");
            return RedirectToAction(nameof(Index));
        }
        await sessions.RevokeAllInTransactionAsync(row.Id, ct);
        await tx.CommitAsync(ct);
        await signIn.SignOutAsync();
        TempData["Notice"] = "Đã đổi mật khẩu và thu hồi các phiên đăng nhập.";
        return RedirectToAction("Login", "Account");
    }

    [HttpPost("delete")]
    public async Task<IActionResult> Delete(string password, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("auth:" + me.Id, ct);
        await db.LockAsync("planner:" + me.Id, ct);
        await db.LockAsync("ai:" + me.Id, ct);
        var row = await me.GetAsync();
        if (await users.IsInRoleAsync(row, "Admin") || string.IsNullOrWhiteSpace(password) || !await users.CheckPasswordAsync(row, password))
        {
            ModelState.AddModelError("password", "Không thể xóa tài khoản. Kiểm tra mật khẩu và quyền.");
            this.KeepFormErrors("delete-account");
            return RedirectToAction(nameof(Index));
        }
        var owner = row.Id;
        await db.FocusSessions.Where(x => x.UserId == owner).ExecuteDeleteAsync(ct);
        await db.Goals.Where(x => x.UserId == owner).ExecuteDeleteAsync(ct);
        await db.DailyReviews.Where(x => x.UserId == owner).ExecuteDeleteAsync(ct);
        await db.ScheduleItems.Where(x => x.UserId == owner).ExecuteUpdateAsync(x => x.SetProperty(y => y.SeriesId, (int?)null), ct);
        var items = db.ScheduleItems.Where(x => x.UserId == owner);
        await db.ChecklistItems.Where(x => items.Select(y => y.Id).Contains(x.ScheduleItemId) && x.ParentId != null).ExecuteDeleteAsync(ct);
        await items.ExecuteDeleteAsync(ct);
        await db.ScheduleTemplates.Where(x => x.UserId == owner).ExecuteDeleteAsync(ct);
        await db.AiHistory.Where(x => x.UserId == owner).ExecuteDeleteAsync(ct);
        await db.AiDrafts.Where(x => x.UserId == owner).ExecuteDeleteAsync(ct);
        await db.WeeklyRoutines.Where(x => x.UserId == owner).ExecuteDeleteAsync(ct);
        await db.Projects.Where(x => x.UserId == owner).ExecuteDeleteAsync(ct);
        await db.Categories.Where(x => x.UserId == owner).ExecuteDeleteAsync(ct);
        await db.RefreshTokens.Where(x => x.UserId == owner).ExecuteDeleteAsync(ct);
        await db.AuditEvents.Where(x => x.UserId == owner).ExecuteDeleteAsync(ct);
        if (!(await users.DeleteAsync(row)).Succeeded) throw new PlannerException("Chưa xóa được tài khoản.", 409);
        await tx.CommitAsync(ct);
        await signIn.SignOutAsync();
        return RedirectToAction("Login", "Account");
    }

    private async Task<IActionResult> Page(ProfileInput input, PlannerUser row, CancellationToken ct)
    {
        ViewBag.SavedZone = row.TimeZone;
        return View("Index", new ProfilePage(input, row.Email ?? "", row.EmailConfirmed, row.Avatar is not null,
            await db.AuditEvents.AsNoTracking().Where(x => x.UserId == row.Id).OrderByDescending(x => x.CreatedAt).Take(20).ToListAsync(ct)));
    }
}
