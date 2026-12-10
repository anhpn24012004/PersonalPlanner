using System.ComponentModel.DataAnnotations;

namespace PersonalPlanner.Application.Models;

public sealed class RegisterInput
{
    [Required(ErrorMessage = "Nhập họ tên."), StringLength(120)] public string FullName { get; set; } = "";
    [Required, StringLength(40, MinimumLength = 3), RegularExpression(@"[A-Za-z0-9_.-]+")] public string Username { get; set; } = "";
    [Required, EmailAddress, StringLength(254)] public string Email { get; set; } = "";
    [Required, StringLength(128, MinimumLength = 8), DataType(DataType.Password)] public string Password { get; set; } = "";
    [Required, Compare(nameof(Password), ErrorMessage = "Mật khẩu xác nhận chưa khớp."), DataType(DataType.Password)] public string ConfirmPassword { get; set; } = "";
    public bool AcceptTerms { get; set; }
}

public sealed class LoginInput
{
    [Required, StringLength(254)] public string Identifier { get; set; } = "";
    [Required, StringLength(128), DataType(DataType.Password)] public string Password { get; set; } = "";
    public bool RememberMe { get; set; }
}
public sealed record RefreshInput([Required, StringLength(64, MinimumLength = 64)] string RefreshToken);
public sealed class EmailInput { [Required, EmailAddress, StringLength(254)] public string Email { get; set; } = ""; }
public sealed class ResetInput
{
    [Required] public string Id { get; set; } = "";
    [Required, StringLength(4096)] public string Token { get; set; } = "";
    [Required, StringLength(128, MinimumLength = 8), DataType(DataType.Password)] public string Password { get; set; } = "";
    [Required, Compare(nameof(Password)), DataType(DataType.Password)] public string ConfirmPassword { get; set; } = "";
}
public sealed class ProfileInput
{
    [Required, StringLength(120)] public string FullName { get; set; } = "";
    [Required, StringLength(80)] public string TimeZone { get; set; } = PlannerTime.DefaultZone;
    public bool DarkMode { get; set; }
    public bool NotificationsEnabled { get; set; }
}
public sealed class PasswordInput
{
    [Required, StringLength(128), DataType(DataType.Password)] public string Current { get; set; } = "";
    [Required, StringLength(128, MinimumLength = 8), DataType(DataType.Password)] public string New { get; set; } = "";
    [Required, Compare(nameof(New), ErrorMessage = "Mật khẩu xác nhận chưa khớp."), DataType(DataType.Password)]
    public string Confirm { get; set; } = "";
}
