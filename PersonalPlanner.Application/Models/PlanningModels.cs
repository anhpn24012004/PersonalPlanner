using System.Text.Json;

namespace PersonalPlanner.Application.Models;

public sealed record PlanningChoice(string Value, string Label);
public sealed record PlanningField(string Key, string Label, string Type, int? Min = null, int? Max = null,
    PlanningChoice[]? Options = null, bool Required = false);
public sealed record PlanningQuestion(string Key, string Group, string Text, PlanningField[] Fields,
    bool Required = false, string? RowsKey = null, string? AddLabel = null, PlanningField[]? RowFields = null);
public sealed record PlanningAnswer(string Step, string Label, string[] Lines);
public sealed record PlanningSuggestion(string Kind, string Label, string Value, string Detail, int? Minutes = null,
    string? Level = null, string? Topic = null, string? Objective = null);
public sealed record PlanningBlock(string Title, TimeOnly Start, TimeOnly End);
public sealed record PlanningIssue(string Step, string Message);
public sealed record PlanningCommand(int Revision, string Action, string? Step = null, JsonElement Values = default);
public sealed record PlanningView(string Status, int Revision, DateOnly Day, DateOnly Today, string Zone, PlanningQuestion? Question,
    int Position, int Total, string? PreviousStep, IReadOnlyList<PlanningAnswer> Answers,
    JsonElement? Values, IReadOnlyList<PlanningSuggestion> Suggestions, IReadOnlyList<PlanningBlock> Busy,
    IReadOnlyList<PlanningIssue> Issues, Guid? DraftId, DateOnly? SavedDay, bool CanReview);
