using Microsoft.AspNetCore.Identity;
using PersonalPlanner.Application.Models;

namespace PersonalPlanner.Infrastructure.Identity;

public sealed class PlannerUser : IdentityUser
{
    public string FullName { get; set; } = "";
    public string TimeZone { get; set; } = PlannerTime.DefaultZone;
    public bool Disabled { get; set; }
    public bool DarkMode { get; set; }
    public bool NotificationsEnabled { get; set; } = true;
    public byte[]? Avatar { get; set; }
    public DateTime? LastLoginAt { get; set; }
}
