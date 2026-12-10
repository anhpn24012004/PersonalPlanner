namespace PersonalPlanner.Domain.Entities;

public sealed class RefreshToken
{
    public Guid Id { get; set; }
    public string UserId { get; set; } = "";
    public string TokenHash { get; set; } = "";
    public string JwtId { get; set; } = "";
    public Guid TokenFamilyId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public Guid? ReplacedByTokenId { get; set; }
    public bool Persistent { get; set; }
}

public sealed class AiDraft
{
    public string? TaskAssignmentsJson { get; set; }
    public int? StudyScheduleId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = "";
    public int? RoadmapProjectId { get; set; }
    public int? ProjectDayMinutes { get; set; }
    public int? ProjectDayMilestoneId { get; set; }
    public DateOnly Day { get; set; }
    public string Json { get; set; } = "";
    public string Source { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ConfirmedAt { get; set; }
    public int SavedCount { get; set; }
    public byte[] Version { get; set; } = [];
}

public sealed class AiHistory
{
    public long Id { get; set; }
    public string UserId { get; set; } = "";
    public string Prompt { get; set; } = "";
    public DateOnly Day { get; set; }
    public string Provider { get; set; } = "";
    public string Model { get; set; } = "";
    public string Status { get; set; } = "Pending";
    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }
    public string? Error { get; set; }
    public Guid? DraftId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
    public bool Hidden { get; set; }
}

public sealed class SystemOptions
{
    public int Id { get; set; } = 1;
    public int? DailyAiLimit { get; set; }
    public string? AiRoutingJson { get; set; }
    public DateOnly? PaidAiUsageDay { get; set; }
    public int PaidAiAttempts { get; set; }
}

public sealed class AuditEvent
{
    public long Id { get; set; }
    public string? UserId { get; set; }
    public string EventType { get; set; } = "";
    public string? LoginDevice { get; set; }
    public string? LoginLocation { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
