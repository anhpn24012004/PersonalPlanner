using Microsoft.EntityFrameworkCore;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Identity;

namespace PersonalPlanner.Infrastructure.Data;

public sealed partial class PlannerDb
{
    public DbSet<ScheduleTask> ScheduleTasks => Set<ScheduleTask>();
    public DbSet<PersonalProject> Projects => Set<PersonalProject>();
    public DbSet<GoalProject> GoalProjects => Set<GoalProject>();
    public DbSet<ProjectMilestone> ProjectMilestones => Set<ProjectMilestone>();
    public DbSet<ProjectTask> ProjectTasks => Set<ProjectTask>();
    public DbSet<ProjectCheck> ProjectChecks => Set<ProjectCheck>();
    public DbSet<TimeBudgetOverride> TimeBudgetOverrides => Set<TimeBudgetOverride>();
    public DbSet<WeeklyRoutine> WeeklyRoutines => Set<WeeklyRoutine>();
    public DbSet<RoutineException> RoutineExceptions => Set<RoutineException>();
    public DbSet<OnboardingState> OnboardingStates => Set<OnboardingState>();
    public DbSet<PersonalPreferences> PersonalPreferences => Set<PersonalPreferences>();
    public DbSet<PlannerNotification> Notifications => Set<PlannerNotification>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<PlannerPushSubscription> PushSubscriptions => Set<PlannerPushSubscription>();
    public DbSet<PlannerPushDelivery> PushDeliveries => Set<PlannerPushDelivery>();

    private static void ConfigurePersonalPlanning(ModelBuilder model)
    {
        model.Entity<ScheduleTask>(b =>
        {
            b.HasKey(x => new { x.ScheduleItemId, x.ProjectTaskId });
            b.HasOne(x => x.Schedule).WithMany(x => x.Assignments)
                .HasForeignKey(x => new { x.UserId, x.ScheduleItemId }).HasPrincipalKey(x => new { x.UserId, x.Id })
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne<PersonalProject>().WithMany()
                .HasForeignKey(x => new { x.UserId, x.ProjectId }).HasPrincipalKey(x => new { x.UserId, x.Id })
                .OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.Task).WithMany(x => x.Assignments)
                .HasForeignKey(x => new { x.ProjectId, x.ProjectTaskId }).HasPrincipalKey(x => new { x.ProjectId, x.Id })
                .OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(x => new { x.ScheduleItemId, x.SortOrder });
            b.ToTable(t => t.HasCheckConstraint("CK_ScheduleTask_Minutes", "[PlannedMinutes] BETWEEN 1 AND 44640"));
        });
        model.Entity<Goal>().HasAlternateKey(x => new { x.UserId, x.Id });
        model.Entity<PersonalProject>(b =>
        {
            b.HasOne<PlannerUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            b.HasAlternateKey(x => new { x.UserId, x.Id });
            b.HasIndex(x => new { x.UserId, x.Status, x.Due });
            b.HasOne(x => x.Category).WithMany().HasForeignKey(x => new { x.UserId, x.CategoryId })
                .HasPrincipalKey(x => new { x.UserId, x.Id }).OnDelete(DeleteBehavior.NoAction);
            b.Property(x => x.Name).HasMaxLength(140);
            b.Property(x => x.Description).HasMaxLength(1500);
            b.Property(x => x.Level).HasMaxLength(140);
            b.Property(x => x.Outcome).HasMaxLength(600);
            b.HasOne(x => x.Budget).WithOne().HasForeignKey<TimeBudget>(x => x.ProjectId);
            b.HasMany(x => x.Milestones).WithOne().HasForeignKey(x => x.ProjectId);
            b.HasMany(x => x.Tasks).WithOne().HasForeignKey(x => x.ProjectId);
            b.ToTable(t => t.HasCheckConstraint("CK_Project_Dates", "[Due] >= [Start]"));
        });
        model.Entity<GoalProject>(b =>
        {
            b.HasKey(x => new { x.UserId, x.GoalId, x.ProjectId });
            b.HasOne(x => x.Goal).WithMany(x => x.ProjectLinks).HasForeignKey(x => new { x.UserId, x.GoalId })
                .HasPrincipalKey(x => new { x.UserId, x.Id }).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.Project).WithMany(x => x.Goals).HasForeignKey(x => new { x.UserId, x.ProjectId })
                .HasPrincipalKey(x => new { x.UserId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        });
        model.Entity<ProjectMilestone>(b =>
        {
            b.HasAlternateKey(x => new { x.ProjectId, x.Id });
            b.Property(x => x.Title).HasMaxLength(180);
        });
        model.Entity<ProjectTask>(b =>
        {
            b.HasAlternateKey(x => new { x.ProjectId, x.Id });
            b.HasOne<ProjectMilestone>().WithMany().HasForeignKey(x => new { x.ProjectId, x.MilestoneId })
                .HasPrincipalKey(x => new { x.ProjectId, x.Id }).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<ProjectTask>().WithMany().HasForeignKey(x => new { x.ProjectId, x.PrerequisiteId })
                .HasPrincipalKey(x => new { x.ProjectId, x.Id }).OnDelete(DeleteBehavior.NoAction);
            b.Property(x => x.Title).HasMaxLength(180);
            b.Property(x => x.Outcome).HasMaxLength(600);
            b.ToTable(t => t.HasCheckConstraint("CK_ProjectTask_Minutes", "[Minutes] BETWEEN 1 AND 1440"));
        });
        model.Entity<ProjectCheck>().Property(x => x.Text).HasMaxLength(280);
        model.Entity<TimeBudget>(b =>
        {
            b.HasKey(x => x.ProjectId);
            b.ToTable(t => t.HasCheckConstraint("CK_TimeBudget_Minutes",
                "[Minimum] >= 0 AND [Minimum] <= [Desired] AND [Desired] <= [Maximum] AND [Maximum] <= 1440 AND [Weekly] BETWEEN 0 AND 10080 AND [Days] BETWEEN 1 AND 127"));
        });
        model.Entity<TimeBudgetOverride>(b =>
        {
            b.HasOne<TimeBudget>().WithMany(x => x.Overrides).HasForeignKey(x => x.ProjectId);
            b.HasIndex(x => new { x.ProjectId, x.CalendarDate }).IsUnique().HasFilter("[CalendarDate] IS NOT NULL");
            b.HasIndex(x => new { x.ProjectId, x.Weekday }).IsUnique().HasFilter("[Weekday] IS NOT NULL");
            b.ToTable(t => t.HasCheckConstraint("CK_TimeBudgetOverride_Scope",
                "(([CalendarDate] IS NOT NULL AND [Weekday] IS NULL) OR ([CalendarDate] IS NULL AND [Weekday] IS NOT NULL AND [Weekday] BETWEEN 0 AND 6)) AND [Minimum] >= 0 AND [Minimum] <= [Desired] AND [Desired] <= [Maximum] AND [Maximum] <= 1440"));
        });
        model.Entity<WeeklyRoutine>(b =>
        {
            b.HasOne<PlannerUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.Category).WithMany().HasForeignKey(x => new { x.UserId, x.CategoryId })
                .HasPrincipalKey(x => new { x.UserId, x.Id }).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<PersonalProject>().WithMany().HasForeignKey(x => new { x.UserId, x.ProjectId })
                .HasPrincipalKey(x => new { x.UserId, x.Id }).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(x => new { x.UserId, x.EffectiveFrom });
            b.Property(x => x.Title).HasMaxLength(180);
            b.ToTable(t => t.HasCheckConstraint("CK_WeeklyRoutine_Window",
                "[Days] BETWEEN 1 AND 127 AND [Begins] <> [Ends] AND ([EffectiveThrough] IS NULL OR [EffectiveThrough] >= [EffectiveFrom])"));
        });
        model.Entity<RoutineException>().HasKey(x => new { x.WeeklyRoutineId, x.Date });
        model.Entity<ScheduleItem>(b =>
        {
            b.HasIndex(x => new { x.UserId, x.ProjectId, x.StartsAt });
            b.HasOne<PersonalProject>().WithMany(x => x.ScheduledItems).HasForeignKey(x => new { x.UserId, x.ProjectId })
                .HasPrincipalKey(x => new { x.UserId, x.Id }).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<ProjectTask>().WithMany().HasForeignKey(x => new { x.ProjectId, x.ProjectTaskId })
                .HasPrincipalKey(x => new { x.ProjectId, x.Id }).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<ScheduleItem>().WithMany().HasForeignKey(x => new { x.UserId, x.CarryOverFromId })
                .HasPrincipalKey(x => new { x.UserId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        });
        model.Entity<AiDraft>().HasOne<PersonalProject>().WithMany().HasForeignKey(x => new { x.UserId, x.RoadmapProjectId })
            .HasPrincipalKey(x => new { x.UserId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        model.Entity<PersonalPreferences>(b =>
        {
            b.HasKey(x => x.UserId);
            b.HasOne<PlannerUser>().WithOne().HasForeignKey<PersonalPreferences>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<OnboardingState>(b =>
        {
            b.HasKey(x => x.UserId);
            b.HasOne<PlannerUser>().WithOne().HasForeignKey<OnboardingState>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<PlannerNotification>(b =>
        {
            b.HasOne<PlannerUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            b.Property(x => x.EventKey).HasMaxLength(140);
            b.Property(x => x.Kind).HasMaxLength(30);
            b.Property(x => x.Title).HasMaxLength(260);
            b.Property(x => x.Link).HasMaxLength(250);
            b.HasIndex(x => new { x.UserId, x.EventKey }).IsUnique();
            b.HasIndex(x => new { x.UserId, x.CreatedAt });
            b.HasIndex(x => new { x.PushCompletedAt, x.NextPushAt });
        });
        model.Entity<PlannerPushDelivery>(b =>
        {
            b.HasKey(x => new { x.NotificationId, x.SubscriptionId });
            b.HasOne<PlannerNotification>().WithMany().HasForeignKey(x => x.NotificationId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<NotificationPreference>(b =>
        {
            b.HasKey(x => x.UserId);
            b.HasOne<PlannerUser>().WithOne().HasForeignKey<NotificationPreference>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<PlannerPushSubscription>(b =>
        {
            b.HasOne<PlannerUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            b.Property(x => x.Endpoint).HasMaxLength(2048);
            b.Property(x => x.EndpointHash).HasMaxLength(64).IsUnicode(false);
            b.Property(x => x.PublicKey).HasMaxLength(180);
            b.Property(x => x.AuthSecret).HasMaxLength(80);
            b.HasIndex(x => x.EndpointHash).IsUnique();
        });
    }
}
