namespace WanderSignal.Providers.Pipeline;

/// <summary>
/// In-memory circuit breaker per provider (one instance for the whole process).
/// - HTTP 429: the provider is paused for RateLimitCooldownMinutes. The gateway ALSO checks the
///   last 429 in ApiRequestLog, so a 429 seen by the Worker also pauses the Web app.
/// - Repeated failures (5xx/timeouts after retries): paused for CircuitOpenMinutes after
///   FailuresBeforeCircuitOpens failures in a row.
/// </summary>
public sealed class ProviderCircuitBreaker(TimeProvider time)
{
    private sealed class State
    {
        public int ConsecutiveFailures;
        public DateTime? OpenUntilUtc;
        public string? Reason;
    }

    private readonly Dictionary<string, State> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _lock = new();   // "Lock" = .NET 9+ lock object; same as SyncLock on an Object in VB

    /// <summary>Returns a reason when the circuit is open (calls must not be made), otherwise null.</summary>
    public string? GetOpenReason(string provider)
    {
        lock (_lock)
        {
            if (!_states.TryGetValue(provider, out var s) || s.OpenUntilUtc is null) return null;
            if (time.GetUtcNow().UtcDateTime >= s.OpenUntilUtc) { s.OpenUntilUtc = null; return null; }
            return $"{s.Reason} Paused until {s.OpenUntilUtc:yyyy-MM-dd HH:mm} UTC.";
        }
    }

    public void RecordRateLimited(string provider, ProviderOptions o)
    {
        lock (_lock)
        {
            var s = Get(provider);
            s.OpenUntilUtc = time.GetUtcNow().UtcDateTime.AddMinutes(o.RateLimitCooldownMinutes);
            s.Reason = "Provider returned HTTP 429 (rate limited).";
        }
    }

    public void RecordFailure(string provider, ProviderOptions o)
    {
        lock (_lock)
        {
            var s = Get(provider);
            s.ConsecutiveFailures++;
            if (s.ConsecutiveFailures >= o.FailuresBeforeCircuitOpens)
            {
                s.OpenUntilUtc = time.GetUtcNow().UtcDateTime.AddMinutes(o.CircuitOpenMinutes);
                s.Reason = $"{s.ConsecutiveFailures} failed calls in a row.";
                s.ConsecutiveFailures = 0;
            }
        }
    }

    public void RecordSuccess(string provider)
    {
        lock (_lock) { Get(provider).ConsecutiveFailures = 0; }
    }

    private State Get(string provider)
    {
        if (!_states.TryGetValue(provider, out var s)) _states[provider] = s = new State();
        return s;
    }
}

/// <summary>
/// Spaces out calls to each provider (one call at a time per provider, with a minimum gap).
/// One instance per process; Web and Worker each pace their own calls.
/// </summary>
public sealed class ProviderPacer(TimeProvider time)
{
    private readonly Dictionary<string, SemaphoreSlim> _gates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _lastCallUtc = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _lock = new();

    /// <summary>Waits for this provider's turn. Dispose the result when the call has finished.</summary>
    public async Task<IDisposable> WaitTurnAsync(string provider, TimeSpan minGap, CancellationToken ct)
    {
        SemaphoreSlim gate;
        lock (_lock)
        {
            if (!_gates.TryGetValue(provider, out gate!)) _gates[provider] = gate = new SemaphoreSlim(1, 1);
        }
        await gate.WaitAsync(ct);
        try
        {
            DateTime? last;
            lock (_lock) { last = _lastCallUtc.TryGetValue(provider, out var t) ? t : null; }
            if (last is not null)
            {
                var wait = last.Value + minGap - time.GetUtcNow().UtcDateTime;
                if (wait > TimeSpan.Zero) await Task.Delay(wait, time, ct);
            }
            lock (_lock) { _lastCallUtc[provider] = time.GetUtcNow().UtcDateTime; }
            return new Releaser(gate);
        }
        catch
        {
            gate.Release();
            throw;
        }
    }

    private sealed class Releaser(SemaphoreSlim gate) : IDisposable
    {
        private int _released;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0) gate.Release();
        }
    }
}
