using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;
using static PersonalPlanner.Tests.IntegrationTests.WebFlows;

namespace PersonalPlanner.Tests.IntegrationTests;

public sealed class LoginHistoryFlows(PlannerFactory factory) : IClassFixture<PlannerFactory>
{
    [Fact]
    public async Task Login_records_device_and_country_for_web_and_api_and_limits_history_to_its_owner()
    {
        using var api = factory.Client();
        using var browser = factory.Client(true);
        using var otherBrowser = factory.Client(true);
        var member = User();
        var other = User();
        Assert.Equal(HttpStatusCode.Created, (await api.PostAsJsonAsync("/api/auth/register", member)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await api.PostAsJsonAsync("/api/auth/register", other)).StatusCode);
        browser.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0) Chrome/140.0 Edg/140.0");
        await CookieLogin(browser, member.Username, member.Password);
        await CookieLogin(otherBrowser, other.Username, other.Password);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
        var owner = await db.Users.Where(x => x.UserName == member.Username).Select(x => x.Id).SingleAsync();
        var web = Assert.Single(await db.AuditEvents.AsNoTracking().Where(x => x.UserId == owner).ToListAsync());
        Assert.Equal("Windows · Edge", web.LoginDevice);
        db.AuditEvents.Add(new AuditEvent { UserId = owner, EventType = "Login", CreatedAt = DateTime.UtcNow.AddDays(-2) });
        await db.SaveChangesAsync();

        const string iphone = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) Version/18.0 Mobile/15E148 Safari/604.1";
        var data = JsonSerializer.SerializeToUtf8Bytes(new LoginInput { Identifier = member.Username, Password = member.Password });
        using var payload = new MemoryStream(data);
        var response = await factory.Server.SendAsync(context =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse("8.8.8.8");
            context.Request.Scheme = "https";
            context.Request.Method = "POST";
            context.Request.Path = "/api/auth/login";
            context.Request.ContentType = "application/json";
            context.Request.ContentLength = data.Length;
            context.Request.Body = payload;
            context.Request.Headers.UserAgent = iphone;
            context.Request.Headers["X-Forwarded-For"] = "127.0.0.1";
        });
        Assert.Equal(200, response.Response.StatusCode);
        var phone = await db.AuditEvents.AsNoTracking().SingleAsync(x => x.UserId == owner && x.LoginDevice == "iPhone · Safari");
        Assert.Equal("United States", phone.LoginLocation);

        var profile = WebUtility.HtmlDecode(await browser.GetStringAsync("/profile"));
        Assert.Contains("Windows · Edge", profile);
        Assert.Contains("iPhone · Safari", profile);
        Assert.Contains("United States", profile);
        Assert.Contains("Chưa ghi nhận thiết bị", profile);
        var otherProfile = WebUtility.HtmlDecode(await otherBrowser.GetStringAsync("/profile"));
        Assert.DoesNotContain("iPhone · Safari", otherProfile);
        Assert.DoesNotContain("United States", otherProfile);
    }
}
