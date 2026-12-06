using System.Text.Json;
using PersonalPlanner.Application.Models;

namespace PersonalPlanner.Infrastructure.AIProviders;

public static class ScheduleAiContent
{
    public static string ReadSchema()
    {
        using var stream = typeof(ScheduleAiContent).Assembly.GetManifestResourceStream("PersonalPlanner.ScheduleSchema")
            ?? throw new InvalidOperationException("Missing schedule schema.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    internal static string SerializeInput(AiProviderRequest request) => JsonSerializer.Serialize(new
    {
        request.Input,
        request.TimeZone,
        request.Context,
        Slot = request.Anchor is null ? null : new
        {
            request.Anchor.Title, request.Anchor.Category, request.Anchor.Type,
            request.Anchor.StartAt, request.Anchor.EndAt, request.Anchor.DurationMinutes
        }
    }, AiDocuments.Json);
}
