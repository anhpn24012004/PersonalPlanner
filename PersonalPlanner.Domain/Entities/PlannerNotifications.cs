namespace PersonalPlanner.Domain.Entities;

public sealed class PlannerNotification
{
    public long Id { get; set; }
    public string UserId { get; set; } = "";
    public string EventKey { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Title { get; set; } = "";
    public string Link { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime? ReadAt { get; set; }
    public DateTime? DeletedAt { get; set; }
    public DateTime? PushCompletedAt { get; set; }
    public DateTime? NextPushAt { get; set; }
    public int PushAttempts { get; set; }
}

public sealed class PlannerPushDelivery
{
    public long NotificationId { get; set; }
    public int SubscriptionId { get; set; }
}

public sealed class NotificationPreference
{
    public string UserId { get; set; } = "";
    public int LeadMinutes { get; set; } = 15;
    public TimeOnly? QuietFrom { get; set; }
    public TimeOnly? QuietUntil { get; set; }
    public TimeOnly Morning { get; set; } = new(7, 30);
    public TimeOnly Evening { get; set; } = new(21, 0);
    public bool Digest { get; set; }
}

public sealed class PlannerPushSubscription
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public string Endpoint { get; set; } = "";
    public string EndpointHash { get; set; } = "";
    public string PublicKey { get; set; } = "";
    public string AuthSecret { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}
