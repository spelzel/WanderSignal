namespace WanderSignal.Core.Pipeline;

// ---------------------------------------------------------------------------------
// Storage contracts used by the provider pipeline. They live in Core so that the
// Providers project does not depend on SQL; the Data project implements them with Dapper.
// ---------------------------------------------------------------------------------

/// <summary>Outcome of one attempt, stored in ApiRequestLog.Outcome. Names are stored as text.</summary>
public enum ApiCallOutcome
{
    Success,            // 2xx with data
    NoResults,          // 2xx with an "error"/no-results body (still billed)
    HttpError,          // 4xx/5xx other than 429
    RateLimited,        // 429
    Timeout,
    NetworkError,
    CacheHit,           // served from ResponseCache, no external call, cost 0
    BlockedDisabled,    // provider disabled or global kill switch
    BlockedBudget,      // spending or request cap reached
    BlockedCircuit,     // circuit breaker open (recent 429 or repeated failures)
}

/// <summary>Facts about a provider stored in the ApiProvider table (cost estimate, retention rule).</summary>
public sealed record ApiProviderInfo(
    string ProviderCode,
    string DisplayName,
    decimal CostPerRequestUsd,       // ESTIMATE used for cost logging and caps
    string CostBasis,
    int? RetentionDays,              // null = no limit known for personal use
    string RetentionRule,
    string RetentionStatus);         // Verified / Unverified / Provisional

/// <summary>One row for ApiRequestLog. Text fields must already be masked (no API keys).</summary>
public sealed record ApiRequestLogEntry(
    string ProviderCode,
    string Operation,
    string RequestKey,               // SHA-256 hex of the normalized request (no key)
    string RequestSummary,           // masked, human-readable
    int Attempt,
    ApiCallOutcome Outcome,
    int? HttpStatus,
    int? DurationMs,
    int? ResponseBytes,
    decimal EstimatedCostUsd,
    bool IsBillable,
    string? ErrorMessage,
    DateTime StartedAtUtc);

/// <summary>Usage figures the budget guard needs, read in one query.</summary>
public sealed record ProviderUsage(
    decimal ProviderSpendThisMonthUsd,
    decimal AllProvidersSpendThisMonthUsd,
    int BillableRequestsToday,
    int BillableRequestsThisMonth,
    DateTime? LastRateLimitedAtUtc);

/// <summary>A stored response for request de-duplication. Body is already masked.</summary>
public sealed record CachedResponse(
    string ProviderCode,
    string RequestKey,
    int HttpStatus,
    string ResponseBody,
    long? ApiRequestLogId,
    DateTime CreatedAtUtc,
    DateTime ExpiresAtUtc);

public interface IApiProviderStore
{
    Task<ApiProviderInfo?> GetAsync(string providerCode, CancellationToken ct = default);
}

public interface IApiRequestLogStore
{
    /// <summary>Inserts a log row and returns its ApiRequestLogId.</summary>
    Task<long> InsertAsync(ApiRequestLogEntry entry, CancellationToken ct = default);

    /// <summary>Usage for the UTC calendar month and UTC day containing <paramref name="nowUtc"/>.</summary>
    Task<ProviderUsage> GetUsageAsync(string providerCode, DateTime nowUtc, CancellationToken ct = default);
}

public interface IResponseCacheStore
{
    Task<CachedResponse?> TryGetAsync(string providerCode, string requestKey, DateTime nowUtc, CancellationToken ct = default);
    Task SaveAsync(CachedResponse response, CancellationToken ct = default);
}
