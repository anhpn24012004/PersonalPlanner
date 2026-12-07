namespace PersonalPlanner.Domain.Entities;

public enum PlanningStatus { NotStarted, CollectingInformation, ReadyToGenerate, Generating, Preview, Completed, Cancelled }

public sealed class PlanningConversation
{
    public string UserId { get; set; } = "";
    public PlanningStatus Status { get; set; }
    public string? CurrentStep { get; set; }
    public string AnswersJson { get; set; } = "{}";
    public int Revision { get; set; }
    public Guid? DraftId { get; set; }
    public DateTime? GenerationStartedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
