using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Infrastructure.Authentication;
using PersonalPlanner.Infrastructure.Identity;
using PersonalPlanner.Web.Extensions;

namespace PersonalPlanner.Web.ApiControllers;

[ApiController, Route("api/auth")]
public sealed class AuthApiController(Accounts accounts, JwtSessions sessions, CurrentUser current, LoginClient loginClient) : ControllerBase
{
    [HttpPost("register"), EnableRateLimiting("login")]
    public async Task<IActionResult> Register(RegisterInput input, CancellationToken ct)
    {
        var result = await accounts.RegisterAsync(input, ct);
        if (result.Succeeded) return StatusCode(201);
        var errors = result.Errors.GroupBy(x => x.Code).ToDictionary(x => x.Key, x => x.Select(y => y.Description).ToArray());
        return BadRequest(new ValidationProblemDetails(errors) { Status = 400, Title = "Đăng ký chưa thành công." });
    }

    [HttpPost("login"), EnableRateLimiting("login")]
    public async Task<TokenPair> Login(LoginInput input, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var user = await accounts.AuthenticateAsync(input) ?? throw JwtSessions.Denied();
        return await sessions.IssueAsync(user, input.RememberMe, loginClient.Describe(HttpContext), ct);
    }

    [HttpPost("refresh"), EnableRateLimiting("login")]
    public Task<TokenPair> Refresh(RefreshInput input, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return sessions.RotateAsync(input.RefreshToken, ct);
    }

    [Authorize(Policy = "Api"), HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        if (JwtSessions.Family(User) is Guid family) await sessions.RevokeFamilyAsync(current.Id, family, ct);
        return NoContent();
    }

    [Authorize(Policy = "Api"), HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll(CancellationToken ct)
    {
        await sessions.RevokeAllAsync(await current.GetAsync(), ct);
        return NoContent();
    }

    [Authorize(Policy = "Api"), HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var user = await current.GetAsync();
        return Ok(new { user.Id, user.FullName, Username = user.UserName, user.Email, user.TimeZone });
    }
}
