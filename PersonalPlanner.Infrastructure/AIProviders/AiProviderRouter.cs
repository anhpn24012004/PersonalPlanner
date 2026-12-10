
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PersonalPlanner.Application.Models;

namespace PersonalPlanner.Infrastructure.AIProviders;

public sealed record AiRouteRule(string Provider, string Model, bool Enabled);
public sealed record AiRoutePolicy(AiRouteRule[] Routes, bool AllowPaid, int TotalSeconds, int TokenLimit, int PaidAttemptsPerDay);
public sealed record AiProviderHealth(long Calls, long Successes, long InputTokens, long OutputTokens,
    double AverageMilliseconds, DateTimeOffset? LastUsed, int? LastError, DateTimeOffset BlockedUntil);

public sealed class AiRuntime(TimeProvider clock)
{
    private readonly ConcurrentDictionary<string, State> states = new(StringComparer.Ordinal);
    public AiProviderHealth Read(string name) => states.GetOrAdd(name, _ => new State()).Read();
    public void Record(string name, TimeSpan elapsed, AiProviderResult? result, int? status, TimeSpan? cooldown)
        => states.GetOrAdd(name, _ => new State()).Record(elapsed, result, status, cooldown, clock.GetUtcNow());
    private sealed class State
    {
        private readonly object gate = new();
        private long calls, successes, input, output;
        private double milliseconds;
        private int failures;
        private int? error;
        private DateTimeOffset? lastUsed;
        private DateTimeOffset blocked;
        public AiProviderHealth Read()
        {
            lock (gate) return new(calls, successes, input, output, calls == 0 ? 0 : milliseconds / calls, lastUsed, error, blocked);
        }
        public void Record(TimeSpan elapsed, AiProviderResult? result, int? status, TimeSpan? cooldown, DateTimeOffset now)
        {
            lock (gate)
            {
                calls++;
                lastUsed = now;
                milliseconds += elapsed.TotalMilliseconds;
                error = status;
                if (result is not null)
                {
                    successes++;
                    input += result.InputTokens ?? 0;
                    output += result.OutputTokens ?? 0;
                    failures = 0;
                    blocked = default;
                    return;
                }
                failures++;
                if (cooldown is { } interval && interval > TimeSpan.Zero)
                    blocked = now.Add(interval);
                else if (failures >= 3) blocked = now.AddSeconds(30);
            }
        }
    }
}

public sealed class AiProviderRouter(IOptions<AiOptions> settings, AiRoutingSettings policies, AiRuntime runtime,
    TimeProvider clock, IReadOnlyList<IAiProvider> providers) : IAiProvider
{
    public string Name => "Router";
    public string Model => "Configured";
    public static readonly string[] Known = ["Groq", "Gemini", "OpenRouter", "OpenAI"];

    public static bool IsPaid(string name, AiEndpoint endpoint, string model) => endpoint.Paid || name == "OpenAI"
        || name == "OpenRouter" && model != "openrouter/free" && !model.EndsWith(":free", StringComparison.Ordinal);

    public async Task<AiProviderResult> GenerateAsync(AiProviderRequest request, CancellationToken token)
    {
        var policy = await policies.ReadAsync(token);
        return await RouteAsync(request, policy, null, token);
    }

    public async Task<AiProviderResult> RouteAsync(AiProviderRequest request, AiRoutePolicy policy, string? only, CancellationToken token)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
        budget.CancelAfter(TimeSpan.FromSeconds(policy.TotalSeconds));
        var started = Stopwatch.GetTimestamp();
        foreach (var rule in policy.Routes)
        {
            if (!rule.Enabled || only != null && rule.Provider != only) continue;
            var endpoint = settings.Value.Endpoint(rule.Provider);
            var provider = providers.SingleOrDefault(x => x.Name == rule.Provider);
            if (provider is null || string.IsNullOrWhiteSpace(endpoint.ApiKey) || string.IsNullOrWhiteSpace(rule.Model)
                || runtime.Read(rule.Provider).BlockedUntil > clock.GetUtcNow()) continue;
            var paid = IsPaid(rule.Provider, endpoint, rule.Model);
            if (paid && !policy.AllowPaid) continue;

            for (var attempt = 0; attempt < 2 && !budget.IsCancellationRequested; attempt++)
            {
                var remaining = TimeSpan.FromSeconds(policy.TotalSeconds) - Stopwatch.GetElapsedTime(started);
                if (remaining <= TimeSpan.Zero) break;
                if (paid)
                {
                    try { if (!await policies.ReservePaidAsync(policy.PaidAttemptsPerDay, budget.Token)) break; }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { break; }
                }
                using var individual = CancellationTokenSource.CreateLinkedTokenSource(budget.Token);
                individual.CancelAfter(TimeSpan.FromSeconds(Math.Min(remaining.TotalSeconds, Math.Min(15, settings.Value.TimeoutSeconds))));
                var sent = Stopwatch.GetTimestamp();
                int status;
                TimeSpan? retry = null;
                try
                {
                    var result = await provider.GenerateAsync(request with { ModelOverride = rule.Model, TokenLimit = policy.TokenLimit }, individual.Token);
                    var doc = AiDocuments.ParseGenerated(result.Json);
                    if (doc.Date != request.Input.Date || doc.TimeZone != request.TimeZone)
                        throw new PlannerException("Phản hồi AI sai ngày hoặc múi giờ.", 422);
                    runtime.Record(rule.Provider, Stopwatch.GetElapsedTime(sent), result, null, null);
                    return result with { Provider = rule.Provider, Model = rule.Model };
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { status = 504; }
                catch (HttpRequestException) { status = 503; }
                catch (PlannerException failure) { status = failure.Status; retry = failure.RetryAfter; }
                catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException
                    or IndexOutOfRangeException or FormatException) { status = 422; }

                runtime.Record(rule.Provider, Stopwatch.GetElapsedTime(sent), null, status, retry);
                if (attempt != 0 || status is not (429 or 503 or 504) || budget.IsCancellationRequested) break;
                var backoff = TimeSpan.FromMilliseconds(350 * Math.Pow(2, attempt) + Random.Shared.Next(50, 250));
                if (retry is { } delay && delay > backoff) backoff = delay;
                if (Stopwatch.GetElapsedTime(started) + backoff + TimeSpan.FromSeconds(1) >= TimeSpan.FromSeconds(policy.TotalSeconds)) break;
                try { await Task.Delay(backoff, budget.Token); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { break; }
            }
        }
        token.ThrowIfCancellationRequested();
        throw new PlannerException("Không có nhà cung cấp AI khả dụng. Bạn có thể xếp lịch từ nhiệm vụ dự án hoặc nhập JSON.",
            budget.IsCancellationRequested ? 504 : 503);
    }
}
