using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.Authentication;
using PersonalPlanner.Infrastructure.Identity;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.Controllers;

[AutoValidateAntiforgeryToken]
[Route("account")]
public sealed class AccountController(Accounts accounts, SignInManager<PlannerUser> signIn,
    UserManager<PlannerUser> users, JwtSessions sessions, AccountMail mail,
    Microsoft.Extensions.Options.IOptions<JwtOptions> options, PersonalPlanner.Infrastructure.Services.Onboarding setup, LoginClient loginClient) : Controller
{
    [AllowAnonymous, HttpGet("login")]
    public IActionResult Login(string? returnUrl) { ViewBag.ReturnUrl = returnUrl; return View(new LoginInput()); }

    [AllowAnonymous, HttpPost("login"), EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginInput input, string? returnUrl, CancellationToken ct)
    {
        ViewBag.ReturnUrl = returnUrl;
        if (!ModelState.IsValid) return View(input);
        var user = await accounts.AuthenticateAsync(input);
        if (user is null)
        {
            ModelState.AddModelError(nameof(input.Password), "Thông tin đăng nhập hoặc phiên không hợp lệ.");
            return View(input);
        }
        var token = await sessions.IssueAsync(user, input.RememberMe, loginClient.Describe(HttpContext), ct);
        var jwt = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(token.AccessToken);
        var sid = jwt.Claims.Single(c => c.Type == "sid").Value;
        await signIn.SignInWithClaimsAsync(user, new Microsoft.AspNetCore.Authentication.AuthenticationProperties
        {
            IsPersistent = input.RememberMe,
            ExpiresUtc = DateTimeOffset.UtcNow.AddHours(input.RememberMe ? options.Value.RememberExpirationDays * 24 : 12),
            AllowRefresh = !input.RememberMe
        }, [new Claim("sid", sid)]);
        if (Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl!);
        var onboarding = await setup.ReadAsync(user.Id, ct);
        return !onboarding.Completed && !onboarding.Deferred &&
            await setup.HasStartedAsync(user.Id, ct)
            ? RedirectToAction("Index", "Onboarding") : RedirectToAction("Index", "Dashboard");
    }

    [AllowAnonymous, HttpGet("register")]
    public IActionResult Register() => View(new RegisterInput());

    [AllowAnonymous, HttpPost("register"), EnableRateLimiting("login")]
    public async Task<IActionResult> Register(RegisterInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(input);
        var result = await accounts.RegisterAsync(input, ct);
        if (!result.Succeeded) { AddErrors(result); return View(input); }
        TempData["Notice"] = "Đã đăng ký. Hãy đăng nhập để bắt đầu.";
        return RedirectToAction(nameof(Login));
    }

    [Authorize, HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var user = await users.GetUserAsync(User);
        if (user is not null && JwtSessions.Family(User) is Guid family)
            await sessions.RevokeFamilyAsync(user.Id, family, ct);
        await signIn.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    [Authorize, HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll(CancellationToken ct)
    {
        var user = await users.GetUserAsync(User);
        if (user is not null) await sessions.RevokeAllAsync(user, ct);
        await signIn.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    [AllowAnonymous, HttpGet("forgot")]
    public IActionResult Forgot() => View(new EmailInput());

    [AllowAnonymous, HttpPost("forgot"), EnableRateLimiting("login")]
    public async Task<IActionResult> Forgot(EmailInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(input);
        if (!mail.Available)
        {
            ModelState.AddModelError("", "Máy chủ chưa cấu hình dịch vụ gửi email.");
            return View(input);
        }
        var user = await users.FindByEmailAsync(input.Email.Trim());
        if (user is { EmailConfirmed: true, Disabled: false, Email: not null })
        {
            var token = Encode(await users.GeneratePasswordResetTokenAsync(user));
            await mail.SendAsync(user.Email, "Đặt lại mật khẩu Personal Planner",
                Url.Action(nameof(Reset), new { id = user.Id, token })!, ct);
        }
        TempData["Notice"] = "Đã tiếp nhận yêu cầu. Liên kết đặt lại mật khẩu chỉ được gửi cho địa chỉ đã xác thực.";
        return RedirectToAction(nameof(Login));
    }

    [AllowAnonymous, HttpGet("reset")]
    public IActionResult Reset(string id, string token) => View(new ResetInput { Id = id, Token = token });

    [AllowAnonymous, HttpPost("reset"), EnableRateLimiting("login")]
    public async Task<IActionResult> Reset(ResetInput input, [FromServices] PersonalPlanner.Infrastructure.Data.PlannerDb db, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(input);
        var decoded = Decode(input.Token);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (input.Id.Length > 450) return BadRequest();
        await db.LockAsync("auth:" + input.Id, ct);
        var user = await users.FindByIdAsync(input.Id);
        if (user is null || decoded is null || user.Disabled) { ModelState.AddModelError("", "Liên kết không hợp lệ."); return View(input); }
        var result = await users.ResetPasswordAsync(user, decoded, input.Password);
        if (!result.Succeeded) { AddErrors(result); return View(input); }
        await sessions.RevokeAllInTransactionAsync(user.Id, ct);
        await tx.CommitAsync(ct);
        TempData["Notice"] = "Đã đổi mật khẩu.";
        return RedirectToAction(nameof(Login));
    }

    [Authorize, HttpPost("verify"), EnableRateLimiting("login")]
    public async Task<IActionResult> Verify(CancellationToken ct)
    {
        var user = await users.GetUserAsync(User);
        if (user?.Email is null) return NotFound();
        if (user.EmailConfirmed) TempData["Notice"] = "Email đã được xác thực.";
        else if (!mail.Available) TempData["Error"] = "Máy chủ chưa cấu hình dịch vụ gửi email.";
        else
        {
            var token = Encode(await users.GenerateEmailConfirmationTokenAsync(user));
            var sent = await mail.SendAsync(user.Email, "Xác thực email Personal Planner",
                Url.Action(nameof(ConfirmEmail), new { id = user.Id, token })!, ct);
            TempData[sent ? "Notice" : "Error"] = sent ? "Đã gửi liên kết xác thực." : "Chưa gửi được email.";
        }
        return RedirectToAction("Index", "Profile");
    }

    [AllowAnonymous, HttpGet("confirm-email")]
    public IActionResult ConfirmEmail(string id, string token) => View(new ResetInput { Id = id, Token = token });

    [AllowAnonymous, HttpPost("confirm-email"), EnableRateLimiting("login")]
    public async Task<IActionResult> ConfirmEmail(string id, string token, bool confirm)
    {
        if (!confirm) return BadRequest();
        var user = id.Length <= 450 ? await users.FindByIdAsync(id) : null;
        var value = Decode(token);
        if (user is null || value is null || !(await users.ConfirmEmailAsync(user, value)).Succeeded)
            TempData["Error"] = "Liên kết xác thực không hợp lệ hoặc hết hạn.";
        else TempData["Notice"] = "Đã xác thực email.";
        return RedirectToAction(nameof(Login));
    }

    [AllowAnonymous, HttpGet("denied")]
    public IActionResult Denied() { Response.StatusCode = 403; return View(); }

    private void AddErrors(IdentityResult result)
    {
        foreach (var error in result.Errors)
        {
            var field = error.Code switch
            {
                "DuplicateEmail" or "InvalidEmail" => nameof(RegisterInput.Email),
                "DuplicateUserName" or "InvalidUserName" => nameof(RegisterInput.Username),
                "FullName" or "AcceptTerms" => error.Code,
                _ when error.Code.StartsWith("Password", StringComparison.Ordinal) => "Password",
                _ => ""
            };
            var text = error.Code switch
            {
                "DuplicateEmail" => "Email đã được sử dụng.", "DuplicateUserName" => "Tên đăng nhập đã được sử dụng.",
                "InvalidUserName" => "Tên đăng nhập không hợp lệ.", "InvalidEmail" => "Email không hợp lệ.",
                _ when error.Code.StartsWith("Password", StringComparison.Ordinal) => "Mật khẩu cần ít nhất 8 ký tự, gồm chữ hoa, chữ thường và số.",
                _ => error.Description
            };
            ModelState.AddModelError(field, text);
        }
    }

    private static string Encode(string value) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(value));
    private static string? Decode(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 4096) return null;
        try { return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(value)); }
        catch (FormatException) { return null; }
    }
}
