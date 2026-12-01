namespace WanderSignal.Core.Pipeline;

/// <summary>Outcome values stored in dbo.AiRequestLog.Outcome (must match the CHECK constraint in 0001).</summary>
public enum AiCallOutcome
{
    Success,
    Refused,
    HttpError,
    RateLimited,
    Timeout,
    NetworkError,
    BlockedBudget,
    BlockedDisabled,
}

/// <summary>One row of dbo.AiRequestLog. Prompts and answers are NOT stored, only counts and cost.</summary>
public sealed record AiRequestLogEntry(
    string Model,
    string Purpose,
    string? PromptVersion,
    AiCallOutcome Outcome,
    int? InputTokens,
    int? OutputTokens,
    int? CacheReadTokens,
    int? CacheWriteTokens,
    decimal EstimatedCostUsd,
    int? DurationMs,
    string? ErrorMessage,
    DateTime StartedAtUtc);

/// <summary>Month-to-date spend (UTC calendar month) used by the AI budget check.</summary>
public sealed record AiUsage(
    decimal AiSpendThisMonthUsd,
    decimal TotalSpendThisMonthUsd);   // AI + all external API providers (the global cap)

public interface IAiRequestLogStore
{
    Task<long> InsertAsync(AiRequestLogEntry entry, CancellationToken ct = default);
    Task<AiUsage> GetUsageAsync(DateTime nowUtc, CancellationToken ct = default);
}
