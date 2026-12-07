using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Services;

namespace PersonalPlanner.Web.ViewModels;

public record SchedulePage(DateOnly Day, string Zone, IReadOnlyList<ScheduleItem> Items, IReadOnlyList<Category> Categories,
    string? Search, int? Category, TaskState? Status, Priority? Priority, bool Study, bool AllDates, int Page);
public record EditPage(int Id, ScheduleInput Input, IReadOnlyList<Category> Categories);
public record DetailsPage(ScheduleItem Item, string Zone);
public record DashboardPage(DateOnly Day, string Zone, IReadOnlyList<ScheduleItem> Items,
    IReadOnlyList<Metric> Metrics, IReadOnlyList<Goal> Goals, object Charts, ScheduleItem? Current, ScheduleItem? Next, string Insight);
public record Metric(string Label, string Value, string Icon, string Tone, string Note);
public record AiPage(GenerateInput Input, IReadOnlyList<AiHistory> History, string Provider, int Page,
    AiQuota Quota, IReadOnlyList<DraftListEntry> Drafts);
public record ProfilePage(ProfileInput Input, string Email, bool Verified, bool Avatar, IReadOnlyList<AuditEvent> History);
public record CalendarPage(DateOnly Day, string Zone, string Mode);
public record CodeBlockModel(string Language, string Code);
public sealed record HomeDemoPage(IReadOnlyList<AiItem> Items, string? Group);
