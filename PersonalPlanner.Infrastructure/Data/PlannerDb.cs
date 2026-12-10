using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.Identity;

namespace PersonalPlanner.Infrastructure.Data;

public sealed partial class PlannerDb(DbContextOptions<PlannerDb> options) : IdentityDbContext<PlannerUser>(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<ScheduleItem> ScheduleItems => Set<ScheduleItem>();
    public DbSet<StudySession> StudySessions => Set<StudySession>();
    public DbSet<ChecklistItem> ChecklistItems => Set<ChecklistItem>();
    public DbSet<LearningResource> LearningResources => Set<LearningResource>();
    public DbSet<ScheduleTemplate> ScheduleTemplates => Set<ScheduleTemplate>();
    public DbSet<ScheduleTemplateItem> ScheduleTemplateItems => Set<ScheduleTemplateItem>();
    public DbSet<Goal> Goals => Set<Goal>();
    public DbSet<GoalMilestone> GoalMilestones => Set<GoalMilestone>();
    public DbSet<GoalScheduleItem> GoalScheduleItems => Set<GoalScheduleItem>();
    public DbSet<FocusSession> FocusSessions => Set<FocusSession>();
    public DbSet<DailyReview> DailyReviews => Set<DailyReview>();
    public DbSet<SubjectReview> SubjectReviews => Set<SubjectReview>();
    public DbSet<AiDraft> AiDrafts => Set<AiDraft>();
    public DbSet<PlanningConversation> PlanningConversations => Set<PlanningConversation>();
    public DbSet<AiHistory> AiHistory => Set<AiHistory>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<SystemOptions> SystemOptions => Set<SystemOptions>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<CategoryPreset> CategoryPresets => Set<CategoryPreset>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        ConfigurePersonalPlanning(model);
        model.Entity<PlanningConversation>(b =>
        {
            b.HasKey(x => x.UserId);
            b.Property(x => x.CurrentStep).HasMaxLength(32);
            b.HasOne<PlannerUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<PlannerUser>(b =>
        {
            b.Property(x => x.FullName).HasMaxLength(120);
            b.Property(x => x.TimeZone).HasMaxLength(80);
            b.HasIndex(x => x.NormalizedEmail).IsUnique().HasFilter("[NormalizedEmail] IS NOT NULL");
        });
        foreach (var type in new[] { typeof(Category), typeof(ScheduleItem), typeof(ScheduleTemplate), typeof(Goal),
            typeof(FocusSession), typeof(DailyReview), typeof(AiDraft), typeof(AiHistory), typeof(RefreshToken) })
        {
            model.Entity(type).Property("UserId").HasMaxLength(450).IsRequired();
            model.Entity(type).HasOne(typeof(PlannerUser)).WithMany().HasForeignKey("UserId").OnDelete(DeleteBehavior.NoAction);
        }
        model.Entity<Category>(b =>
        {
            b.HasAlternateKey(x => new { x.UserId, x.Id });
            b.HasIndex(x => new { x.UserId, x.Name }).IsUnique();
            b.Property(x => x.Name).HasMaxLength(80);
            b.Property(x => x.Color).HasMaxLength(7);
            b.Property(x => x.Icon).HasMaxLength(10);
        });
        model.Entity<ScheduleItem>(b =>
        {
            b.HasAlternateKey(x => new { x.UserId, x.Id });
            b.HasIndex(x => new { x.UserId, x.StartsAt });
            b.HasIndex(x => new { x.UserId, x.EndsAt });
            b.HasIndex(x => new { x.SeriesId, x.OccurrenceDate }).IsUnique()
                .HasFilter("[SeriesId] IS NOT NULL AND [OccurrenceDate] IS NOT NULL");
            b.HasIndex(x => new { x.UserId, x.ReminderAt }).HasFilter("[ReminderAt] IS NOT NULL");
            b.HasOne(x => x.Category).WithMany().HasForeignKey(x => new { x.UserId, x.CategoryId })
                .HasPrincipalKey(x => new { x.UserId, x.Id }).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<ScheduleItem>().WithMany().HasForeignKey(x => new { x.UserId, x.SeriesId })
                .HasPrincipalKey(x => new { x.UserId, x.Id }).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.Study).WithOne().HasForeignKey<StudySession>(x => x.ScheduleItemId).OnDelete(DeleteBehavior.Cascade);
            b.Property(x => x.Title).HasMaxLength(200);
            b.Property(x => x.Color).HasMaxLength(7);
            b.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Schedule_Interval", "[StartsAt] < [EndsAt]");
                t.HasCheckConstraint("CK_Schedule_Actual", "[ActualMinutes] >= 0");
            });
        });
        model.Entity<StudySession>().HasKey(x => x.ScheduleItemId);
        model.Entity<StudySession>().ToTable(t =>
            t.HasCheckConstraint("CK_Study_Score", "[Understanding] BETWEEN 0 AND 10"));
        model.Entity<ChecklistItem>(b =>
        {
            b.Property(x => x.Text).HasMaxLength(500);
            b.HasOne<ChecklistItem>().WithMany(x => x.Children).HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.NoAction);
        });
        model.Entity<LearningResource>().Property(x => x.Location).HasMaxLength(2048);
        model.Entity<LearningResource>().Property(x => x.Name).HasMaxLength(200);
        model.Entity<Attachment>(b =>
        {
            b.HasOne<ScheduleItem>().WithMany().HasForeignKey(x => x.ScheduleItemId).OnDelete(DeleteBehavior.Cascade);
            b.Property(x => x.FileName).HasMaxLength(180);
            b.Property(x => x.ContentType).HasMaxLength(80);
            b.ToTable(t => t.HasCheckConstraint("CK_Attachments_Size", "DATALENGTH([Content]) BETWEEN 1 AND 2097152"));
        });
        model.Entity<CategoryPreset>(b =>
        {
            b.HasIndex(x => x.Name).IsUnique();
            b.Property(x => x.Name).HasMaxLength(80);
            b.Property(x => x.Icon).HasMaxLength(10);
            b.Property(x => x.Color).HasMaxLength(7);
            b.HasData(DefaultCategories.Create("").Select((x, i) => new CategoryPreset
            { Id = i + 1, Name = x.Name, Color = x.Color, Icon = x.Icon, Kind = x.Kind }));
        });
        model.Entity<ScheduleTemplate>().Property(x => x.Name).HasMaxLength(100);
        model.Entity<ScheduleTemplate>().HasIndex(x => new { x.UserId, x.Name }).IsUnique();
        model.Entity<Goal>(b =>
        {
            b.HasOne(x => x.Category).WithMany().HasForeignKey(x => new { x.UserId, x.CategoryId })
                .HasPrincipalKey(x => new { x.UserId, x.Id }).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(x => new { x.UserId, x.DueOn });
            b.ToTable(t => t.HasCheckConstraint("CK_Goal_Target", "[Target] > 0 AND [DueOn] >= [StartsOn]"));
        });
        model.Entity<GoalScheduleItem>().HasKey(x => new { x.GoalId, x.ScheduleItemId });
        model.Entity<GoalScheduleItem>().HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ScheduleItemId);
        model.Entity<DailyReview>().HasIndex(x => new { x.UserId, x.Day }).IsUnique();
        model.Entity<DailyReview>().ToTable(t => t.HasCheckConstraint("CK_Review_Scores",
            "[Focus] BETWEEN 0 AND 10 AND [Energy] BETWEEN 0 AND 10 AND [Understanding] BETWEEN 0 AND 10 AND [Satisfaction] BETWEEN 0 AND 10"));
        model.Entity<SubjectReview>().HasKey(x => new { x.DailyReviewId, x.CategoryId });
        model.Entity<SubjectReview>().HasOne(x => x.Category).WithMany().OnDelete(DeleteBehavior.NoAction);
        model.Entity<SubjectReview>().ToTable(t => t.HasCheckConstraint("CK_Subject_Score", "[Score] BETWEEN 0 AND 10"));
        model.Entity<FocusSession>(b =>
        {
            b.HasOne<ScheduleItem>().WithMany().HasForeignKey(x => new { x.UserId, x.ScheduleItemId })
                .HasPrincipalKey(x => new { x.UserId, x.Id }).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(x => new { x.UserId, x.StartedAt });
            b.HasIndex(x => x.UserId).IsUnique().HasFilter("[EndedAt] IS NULL");
            b.Property(x => x.Version).IsRowVersion();
            b.ToTable(t => t.HasCheckConstraint("CK_Focus_Timer", "[ActiveSeconds] >= 0 AND [TargetSeconds] > 0"));
        });
        model.Entity<AiDraft>().Property(x => x.Version).IsRowVersion();
        model.Entity<AiDraft>().HasIndex(x => new { x.UserId, x.CreatedAt });
        model.Entity<AiDraft>().HasIndex(x => new { x.UserId, x.StudyScheduleId, x.CreatedAt })
            .HasFilter("[StudyScheduleId] IS NOT NULL");
        model.Entity<AiHistory>().HasIndex(x => new { x.UserId, x.CreatedAt });
        model.Entity<RefreshToken>(b =>
        {
            b.Property(x => x.TokenHash).HasMaxLength(64).IsUnicode(false);
            b.Property(x => x.JwtId).HasMaxLength(32).IsUnicode(false);
            b.HasIndex(x => x.TokenHash).IsUnique();
            b.HasIndex(x => new { x.UserId, x.TokenFamilyId });
        });
        model.Entity<SystemOptions>().Property(x => x.Id).ValueGeneratedNever();
        model.Entity<AuditEvent>().Property(x => x.EventType).HasMaxLength(80);
        model.Entity<AuditEvent>().Property(x => x.LoginDevice).HasMaxLength(100);
        model.Entity<AuditEvent>().Property(x => x.LoginLocation).HasMaxLength(160);
        model.Entity<AuditEvent>().HasIndex(x => new { x.UserId, x.CreatedAt });
    }

    public Task LockAsync(string key, CancellationToken ct = default) => Database.ExecuteSqlInterpolatedAsync(
        $"""
        DECLARE @result int;
        EXEC @result = sys.sp_getapplock @Resource = {key}, @LockMode = 'Exclusive',
             @LockOwner = 'Transaction', @LockTimeout = 10000;
        IF @result < 0 THROW 51000, 'Could not acquire planner lock.', 1;
        """, ct);
}

public sealed class PlannerDesignFactory : IDesignTimeDbContextFactory<PlannerDb>
{
    public const string LocalConnection = "Server=.;Database=PersonalPlannerWeb;Integrated Security=True;TrustServerCertificate=True";
    public PlannerDb CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<PlannerDb>()
        .UseSqlServer(Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection") ?? LocalConnection).Options);
}
