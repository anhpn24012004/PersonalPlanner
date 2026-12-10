using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalPlanner.Infrastructure.Data;
using static PersonalPlanner.Tests.IntegrationTests.WebFlows;

namespace PersonalPlanner.Tests.IntegrationTests;

public sealed class InlineValidationFlows(PlannerFactory factory) : IClassFixture<PlannerFactory>
{
    [Fact]
    public async Task Routine_create_accepts_blank_create_id_and_redisplays_weekday_and_time_errors()
    {
        using var api = factory.Client();
        using var browser = factory.Client(true);
        var member = User();
        await RegisterAndAuth(api, member);
        await CookieLogin(browser, member.Username, member.Password);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
        var owner = await db.Users.Where(x => x.UserName == member.Username).Select(x => x.Id).SingleAsync();
        var category = await db.Categories.Where(x => x.UserId == owner).Select(x => x.Id).FirstAsync();
        const string date = "2026-12-14";
        var path = $"/routines?date={date}";
        var formHtml = await browser.GetStringAsync(path);
        Assert.Matches("<input[^>]*name=\"id\"[^>]*value=\"0\"", formHtml);
        var csrf = await Csrf(browser, path);
        var fields = new Dictionary<string, string>
        {
            ["id"] = "", ["date"] = date, ["EffectiveFrom"] = date, ["Title"] = "Louis Routine",
            ["CategoryId"] = category.ToString(), ["Begins"] = "08:00", ["Ends"] = "09:00", ["Locked"] = "true"
        };
        using var missingDays = await Post(browser, "/routines/save", csrf, fields);
        Assert.Equal(HttpStatusCode.OK, missingDays.StatusCode);
        var failedHtml = WebUtility.HtmlDecode(await missingDays.Content.ReadAsStringAsync());
        Assert.Matches("(?s)<span[^>]*id=\"routine-days-error\"[^>]*>Chọn ít nhất một thứ trong tuần\\.</span>", failedHtml);
        Assert.Contains("value=\"Louis Routine\"", failedHtml);
        Assert.False(await db.WeeklyRoutines.AnyAsync(x => x.UserId == owner));

        fields["Days"] = "Monday";
        fields["Ends"] = "08:00";
        using var sameTime = await Post(browser, "/routines/save", csrf, fields);
        AssertField(await sameTime.Content.ReadAsStringAsync(), "Ends", "Giờ kết thúc phải khác giờ bắt đầu.");

        fields["Ends"] = "09:00";
        using var saved = await Post(browser, "/routines/save", csrf, fields);
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Contains(date, saved.Headers.Location!.OriginalString);
        var savedHtml = WebUtility.HtmlDecode(await browser.GetStringAsync(saved.Headers.Location));
        Assert.Contains("Đã lưu lịch cố định.", savedHtml);
        Assert.Contains("08:00 – 09:00", savedHtml);
        Assert.Single(await db.WeeklyRoutines.Where(x => x.UserId == owner).ToListAsync());
    }

    [Fact]
    public async Task Field_errors_stay_under_the_matching_control_after_direct_render_and_redirect()
    {
        using var api = factory.Client();
        using var browser = factory.Client(true);
        var member = User();
        await RegisterAndAuth(api, member);
        await CookieLogin(browser, member.Username, member.Password);
        var csrf = await Csrf(browser, "/profile");

        using var zone = await Post(browser, "/profile", csrf, new()
        {
            ["Input.FullName"] = member.FullName, ["Input.TimeZone"] = "Zone/Invalid"
        });
        AssertField(await zone.Content.ReadAsStringAsync(), "Input.TimeZone", "Múi giờ IANA không hợp lệ.");

        using var mismatched = await Post(browser, "/profile/password", csrf, new()
        {
            ["Current"] = member.Password, ["New"] = "NewPass123", ["Confirm"] = "Different123"
        });
        Assert.Equal(HttpStatusCode.Redirect, mismatched.StatusCode);
        var mismatchPage = await browser.GetStringAsync(mismatched.Headers.Location);
        AssertField(mismatchPage, "Confirm", "Mật khẩu xác nhận chưa khớp.");
        Assert.DoesNotContain("NewPass123", mismatchPage);
        Assert.DoesNotContain("data-inline-validation", await browser.GetStringAsync("/profile"));

        using var wrongPassword = await Post(browser, "/profile/password", csrf, new()
        {
            ["Current"] = "WrongPassword123", ["New"] = "NewPass123", ["Confirm"] = "NewPass123"
        });
        AssertField(await browser.GetStringAsync(wrongPassword.Headers.Location), "Current", "Mật khẩu hiện tại không đúng.");

        using var template = await Post(browser, "/schedule/template", csrf, new() { ["date"] = "2026-12-07", ["name"] = " " });
        AssertField(await browser.GetStringAsync(template.Headers.Location), "name", "Tên mẫu cần từ 1 đến 100 ký tự.");

        using var advanced = await Post(browser, "/ai/generate-json", csrf, new()
        {
            ["Input.Prompt"] = "Lên lịch theo giờ làm việc", ["Input.Date"] = "2026-12-07",
            ["Input.Wake"] = "18:00", ["Input.Sleep"] = "07:00"
        });
        Assert.Equal(HttpStatusCode.BadRequest, advanced.StatusCode);
        var problem = await advanced.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.True(problem.GetProperty("errors").TryGetProperty("Input.Sleep", out _));
    }

    private static void AssertField(string html, string name, string? message = null)
    {
        var match = Regex.Match(html, $"<input[^>]*name=\"{Regex.Escape(name)}\"[^>]*>\\s*<span[^>]*data-inline-validation[^>]*>(.*?)</span>",
            RegexOptions.Singleline);
        Assert.True(match.Success, "Expected inline validation directly after " + name);
        if (message != null) Assert.Contains(message, WebUtility.HtmlDecode(match.Groups[1].Value));
    }

    private static Task<HttpResponseMessage> Post(HttpClient browser, string path, string token, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = token;
        return browser.PostAsync(path, new FormUrlEncodedContent(fields));
    }
}
