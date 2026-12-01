namespace WanderSignal.Core.Providers;

/// <summary>What happened to one provider call, from the caller's point of view.</summary>
public enum ProviderCallStatus
{
    /// <summary>Data returned (Items may still be empty if the provider returned an empty list).</summary>
    Success = 0,

    /// <summary>The provider answered "no results" (HTTP 200 with an error message). Usually still billed.
    /// This is a GAP, not proof that nothing exists (POC: Moab hotels).</summary>
    NoResults = 1,

    /// <summary>The call was not made: provider disabled, global kill switch, or a spending/request cap reached.</summary>
    Blocked = 2,

    /// <summary>The call was not made: the provider rate-limited us recently (HTTP 429) or keeps failing.</summary>
    CircuitOpen = 3,

    /// <summary>The call failed (HTTP error, timeout, network) or the response could not be read.</summary>
    Failed = 4,
}

/// <summary>
/// Normalized result returned by every provider adapter.
/// ObservedAtUtc is when the provider produced the data. For a cache hit that is the ORIGINAL fetch time,
/// so callers can tell how old the data is.
/// </summary>
public sealed record ProviderResult<T>(
    ProviderCallStatus Status,
    IReadOnlyList<T> Items,
    long? ApiRequestLogId,
    DateTime ObservedAtUtc,
    bool FromCache,
    string? Message)
{
    public bool IsSuccess => Status == ProviderCallStatus.Success;
}
