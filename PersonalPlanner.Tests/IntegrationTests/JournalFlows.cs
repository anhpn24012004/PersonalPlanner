using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;
using static PersonalPlanner.Tests.IntegrationTests.WebFlows;

namespace PersonalPlanner.Tests.IntegrationTests;

public sealed class JournalFlows(PlannerFactory factory) : IClassFixture<PlannerFactory>
{
    [Fact]
    public async Task Journal_uses_the_selected_day_and_only_the_signed_in_users_activities_and_notes()
    {
        using var aliceApi = factory.Client();
        using var bobApi = factory.Client();
        using var alice = factory.Client(true);
        using var bob = factory.Client(true);
        var aliceAccount = User();
        var bobAccount = User();
        await RegisterAndAuth(aliceApi, aliceAccount);
        await RegisterAndAuth(bobApi, bobAccount);
        await CookieLogin(alice, aliceAccount.Username, aliceAccount.Password);
        await CookieLogin(bob, bobAccount.Username, bobAccount.Password);

        const string date = "2026-12-09";
        var starts = new DateTime(2026, 12, 9, 2, 0, 0, DateTimeKind.Utc);
        const string privateNote = "Đã chỉnh tông màu cho khách hàng riêng";
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
        var aliceId = await db.Users.Where(x => x.UserName == aliceAccount.Username).Select(x => x.Id).SingleAsync();
        var bobId = await db.Users.Where(x => x.UserName == bobAccount.Username).Select(x => x.Id).SingleAsync();
        var work = new Category { UserId = aliceId, Name = "Thiết kế nội thất", Kind = CategoryKind.Work };
        var study = new Category { UserId = bobId, Name = "Hóa phân tích", Kind = CategoryKind.Study };
        var otherDay = new Category { UserId = aliceId, Name = "Nhạc lý", Kind = CategoryKind.Study };
        db.Categories.AddRange(work, study, otherDay);
        db.ScheduleItems.AddRange(
            new ScheduleItem { UserId = aliceId, Category = work, Title = "Sửa bản vẽ phòng", StartsAt = starts, EndsAt = starts.AddHours(1) },
            new ScheduleItem { UserId = bobId, Category = study, Title = "Đọc về chuẩn độ", StartsAt = starts, EndsAt = starts.AddHours(1) },
            new ScheduleItem { UserId = aliceId, Category = otherDay, Title = "Ôn quãng nhạc", StartsAt = starts.AddDays(1), EndsAt = starts.AddDays(1).AddHours(1) });
        await db.SaveChangesAsync();

        var alicePage = WebUtility.HtmlDecode(await alice.GetStringAsync("/journal?date=" + date));
        var bobPage = WebUtility.HtmlDecode(await bob.GetStringAsync("/journal?date=" + date));
        Assert.Contains($"name=\"Scores[{work.Id}]\"", alicePage);
        Assert.Contains("Sửa bản vẽ phòng", alicePage);
        Assert.DoesNotContain($"name=\"Scores[{otherDay.Id}]\"", alicePage);
        Assert.DoesNotContain("Ôn quãng nhạc", alicePage);
        Assert.DoesNotContain("Hóa phân tích", alicePage);
        Assert.DoesNotContain(">IELTS</label>", alicePage);
        Assert.Contains($"name=\"Scores[{study.Id}]\"", bobPage);
        Assert.Contains("Đọc về chuẩn độ", bobPage);
        Assert.DoesNotContain("Thiết kế nội thất", bobPage);
        var empty = WebUtility.HtmlDecode(await alice.GetStringAsync("/journal?date=2026-12-11"));
        Assert.Contains("Ngày này chưa có môn học hoặc công việc để đánh giá", empty);
        Assert.DoesNotContain("name=\"Scores[", empty);

        var aliceToken = await Csrf(alice, "/journal");
        using var record = await Save(alice, aliceToken, date, work.Id, privateNote);
        Assert.Equal(HttpStatusCode.Redirect, record.StatusCode);
        var exported = await alice.GetStringAsync($"/journal/export?date={date}&format=txt");
        Assert.Contains(privateNote, exported);
        Assert.Contains("Thiết kế nội thất: 8/10", exported);
        Assert.DoesNotContain(privateNote, WebUtility.HtmlDecode(await bob.GetStringAsync("/journal?date=" + date)));
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync("/journal/export?date=" + date)).StatusCode);

        var bobToken = await Csrf(bob, "/journal");
        using var forged = await Save(bob, bobToken, date, work.Id, "Không thể chấm mục riêng của tài khoản khác");
        Assert.Equal(HttpStatusCode.OK, forged.StatusCode);
        Assert.Contains("Mục đánh giá không hợp lệ.", WebUtility.HtmlDecode(await forged.Content.ReadAsStringAsync()));
        Assert.False(await db.DailyReviews.AnyAsync(x => x.UserId == bobId));
    }

    private static async Task<HttpResponseMessage> Save(HttpClient client, string token, string day, int category, string note)
    {
        using var body = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["Day"] = day, ["Learned"] = note, [$"Scores[{category}]"] = "8"
        });
        return await client.PostAsync("/journal", body);
    }
}
