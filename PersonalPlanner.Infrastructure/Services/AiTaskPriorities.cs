
using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PersonalPlanner.Application.Models;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Infrastructure.AIProviders;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Infrastructure.Services;

public sealed class AiTaskPriorities(PlannerDb db, IOptions<AiOptions> options, AiRoutingSettings settings, AiRuntime runtime,
    GroqProvider groq, TimeProvider clock)
{
    public async Task<int[]> RankAsync(string owner, DateOnly day, string zone, AiPriorityCandidate[] candidates, CancellationToken ct)
    {
        if (candidates.Length < 2 || options.Value.Provider == "Mock") return [];
        var policy = await settings.ReadAsync(ct);
        var rule = policy.Routes.SingleOrDefault(x => x.Provider == groq.Name);
        var endpoint = options.Value.Endpoint(groq.Name);
        var now = clock.GetUtcNow().UtcDateTime;
        if (rule is not { Enabled: true } || string.IsNullOrEmpty(rule.Model) || string.IsNullOrEmpty(endpoint.ApiKey) ||
            AiProviderRouter.IsPaid(groq.Name, endpoint, rule.Model) || runtime.Read(groq.Name).BlockedUntil > now) return [];
        var today = PlannerTime.Day(PlannerTime.Today(zone), zone);
        const string marker = "Gợi ý ưu tiên nhiệm vụ dự án";
        var history = new AiHistory { UserId = owner, Day = day, Prompt = marker, Provider = groq.Name, Model = rule.Model, CreatedAt = now };
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.LockAsync("ai:" + owner, ct);
            if (await db.AiHistory.AnyAsync(x => x.UserId == owner && x.Day == day && x.Prompt == marker &&
                x.CreatedAt >= now.AddMinutes(-2), ct)) return [];
            var quota = await db.SystemOptions.Where(x => x.Id == 1).Select(x => x.DailyAiLimit).SingleOrDefaultAsync(ct)
                ?? options.Value.MaxRequestsPerUserPerDay;
            if (await db.AiHistory.CountAsync(x => x.UserId == owner && x.CreatedAt >= today.Start && x.CreatedAt < today.End, ct) >= quota)
                return [];
            db.AiHistory.Add(history);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        var elapsed = Stopwatch.GetTimestamp();
        int[] ids = [];
        var status = 422;
        TimeSpan? retryAfter = null;
        try
        {
            var result = await groq.RankAsync(rule.Model, candidates, timeout.Token);
            ids = Validate(result.Json, candidates.Select(x => x.Id).ToHashSet());
            if (ids.Length > 0)
            {
                history.Status = "Completed";
                history.InputTokens = result.InputTokens;
                history.OutputTokens = result.OutputTokens;
                runtime.Record(groq.Name, Stopwatch.GetElapsedTime(elapsed), result, null, null);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { status = 504; }
        catch (HttpRequestException) { status = 503; }
        catch (PlannerException failure) { status = failure.Status; retryAfter = failure.RetryAfter; }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException or KeyNotFoundException
            or IndexOutOfRangeException) { status = 422; }
        finally
        {
            history.CompletedAt = clock.GetUtcNow().UtcDateTime;
            if (history.Status != "Completed")
            {
                history.Status = ct.IsCancellationRequested ? "Canceled" : "Failed";
                history.Error = "PriorityUnavailable";
                if (!ct.IsCancellationRequested)
                    runtime.Record(groq.Name, Stopwatch.GetElapsedTime(elapsed), null, status, retryAfter);
            }
            await db.SaveChangesAsync(CancellationToken.None);
        }
        return ids;
    }

    public static int[] Validate(string json, IReadOnlySet<int> eligible)
    {
        using var result = JsonDocument.Parse(json);
        var root = result.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("taskIds", out var list) ||
            root.EnumerateObject().Count() != 1 || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() > eligible.Count)
            return [];
        var seen = new HashSet<int>();
        var ids = new List<int>();
        foreach (var element in list.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out var id) || !eligible.Contains(id) || !seen.Add(id))
                return [];
            ids.Add(id);
        }
        return ids.ToArray();
    }
}
