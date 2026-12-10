using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Identity;

public sealed class Accounts(PlannerDb db, UserManager<PlannerUser> users, SignInManager<PlannerUser> signIn)
{
    public async Task<IdentityResult> RegisterAsync(RegisterInput input, CancellationToken ct)
    {
        if (!input.AcceptTerms)
            return IdentityResult.Failed(new IdentityError { Code = "AcceptTerms", Description = "Bạn cần đồng ý điều khoản." });
        var name = input.FullName.Trim();
        if (name.Length == 0)
            return IdentityResult.Failed(new IdentityError { Code = "FullName", Description = "Nhập họ tên." });
        var user = new PlannerUser { UserName = input.Username.Trim(), Email = input.Email.Trim(), FullName = name };
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync("register", ct);
        var result = await users.CreateAsync(user, input.Password);
        if (!result.Succeeded) return result;
        result = await users.AddToRoleAsync(user, "User");
        if (!result.Succeeded) return result;
        db.Categories.AddRange(await DefaultCategories.ForUserAsync(db, user.Id, ct));
        db.OnboardingStates.Add(new OnboardingState { UserId = user.Id });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return IdentityResult.Success;
    }

    public async Task<PlannerUser?> AuthenticateAsync(LoginInput input)
    {
        var value = input.Identifier.Trim();
        var user = value.Contains('@') ? await users.FindByEmailAsync(value) : await users.FindByNameAsync(value);
        if (user is null || user.Disabled) return null;
        var result = await signIn.CheckPasswordSignInAsync(user, input.Password, lockoutOnFailure: true);
        return result.Succeeded ? user : null;
    }
}

public static class DefaultCategories
{
    public static async Task<Category[]> ForUserAsync(PlannerDb db, string owner, CancellationToken ct) =>
        await db.CategoryPresets.AsNoTracking().OrderBy(x => x.Id).Select(x => new Category
        {
            UserId = owner, Name = x.Name, Color = x.Color, Icon = x.Icon, Kind = x.Kind
        }).ToArrayAsync(ct);

    public static Category[] Create(string userId) =>
    new[]
    {
        Item("IELTS", "#4385E0", "A", CategoryKind.Study),
        Item("SQL", "#24A68A", "S", CategoryKind.Study),
        Item(".NET", "#9870CE", "N", CategoryKind.Study),
        Item("OOP", "#E6A34B", "O", CategoryKind.Study),
        Item("Sinh hoạt", "#A0A0A0", "•", CategoryKind.Personal),
        Item("Làm việc", "#0EA5E9", "W", CategoryKind.Work),
        Item("Nghỉ ngơi", "#64779F", "○", CategoryKind.Rest),
        Item("Ngủ", "#695EB8", "☾", CategoryKind.Sleep)
    }.Select(item => { item.UserId = userId; return item; }).ToArray();

    private static Category Item(string name, string color, string icon, CategoryKind kind) =>
        new() { Name = name, Color = color, Icon = icon, Kind = kind };
}
