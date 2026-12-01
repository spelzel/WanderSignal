using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WanderSignal.Core.Pipeline;
using WanderSignal.Core.Providers;

namespace WanderSignal.Providers.Pipeline;

/// <summary>A provider-neutral description of one HTTP call. Contains NO API key.</summary>
public sealed record ProviderRequest(
    string ProviderCode,
    string Operation,                                        // e.g. "flight_calendar"
    HttpMethod Method,
    string Path,                                             // relative to the provider's BaseUrl
    IReadOnlyList<KeyValuePair<string, string>> Query,
    object? JsonBody = null);

/// <summary>What the gateway returns. Body is already masked. ObservedAtUtc = when the data was fetched.</summary>
public sealed record ProviderResponse(
    ProviderCallStatus Status,
    ApiCallOutcome Outcome,
    int? HttpStatus,
    string? Body,
    long? ApiRequestLogId,
    DateTime ObservedAtUtc,
    bool FromCache,
    string? Message)
{
    /// <summary>Parses the body as JSON, or returns null when it is empty or not JSON.</summary>
    public JsonNode? ParseJson()
    {
        if (string.IsNullOrWhiteSpace(Body)) return null;
        try { return JsonNode.Parse(Body); } catch (JsonException) { return null; }
    }
}

/// <summary>
/// The single path for every external provider call. In order:
///   1. kill switch / provider enabled
///   2. de-duplication cache (a hit costs nothing and makes no external call)
///   3. circuit breaker (recent 429 in any process, or repeated failures)
///   4. budget guard (provider and global monthly $ caps, daily/monthly request caps)
///   5. pacing (minimum gap between calls)
///   6. send, with retries + exponential backoff + jitter for transient errors only (5xx, 408, timeout, network)
///   7. mask secrets, log every attempt with its estimated cost, store in cache
/// Blocked calls and cache hits are logged too (cost 0), so ApiRequestLog shows everything.
/// </summary>
public sealed class ProviderGateway(
    HttpClient http,
    ProviderOptionsCatalog catalog,
    IOptions<BudgetOptions> budgetOptions,
    IApiKeySource keys,
    SecretMasker masker,
    IApiProviderStore providerStore,
    IApiRequestLogStore logStore,
    IResponseCacheStore cacheStore,
    ProviderCircuitBreaker breaker,
    ProviderPacer pacer,
    TimeProvider time,
    ILogger<ProviderGateway> logger)
{
    private const string UserAgent = "WanderSignal/0.1 (personal use)";

    public async Task<ProviderResponse> SendAsync(ProviderRequest request, CancellationToken ct = default)
    {
        var options = catalog.Get(request.ProviderCode);
        var budget = budgetOptions.Value;
        var provider = request.ProviderCode;

        // The URL and body WITHOUT the key: used for the cache key and the log. The key is added only
        // to the outgoing HttpRequestMessage, so it can never reach the database.
        string publicUrl = BuildUrl(options.BaseUrl, request.Path, request.Query);
        string? bodyJson = request.JsonBody is null ? null : JsonSerializer.Serialize(request.JsonBody);
        string requestKey = ComputeRequestKey(request, publicUrl, bodyJson);
        string summary = Truncate(masker.Mask($"{request.Method} {publicUrl}" + (bodyJson is null ? "" : " " + bodyJson)), 1000);

        // 1. Kill switch and enabled flag.
        if (budget.KillSwitchAllProviders || !options.Enabled)
        {
            var why = budget.KillSwitchAllProviders ? "Global kill switch is on (Budget:KillSwitchAllProviders)."
                                                    : $"Provider '{provider}' is disabled in configuration.";
            return await BlockedAsync(request, requestKey, summary, ApiCallOutcome.BlockedDisabled, ProviderCallStatus.Blocked, why, ct);
        }
        if (options.Auth != ProviderAuthStyle.None &&
            (options.ApiKeyEnvironmentVariable is not { Length: > 0 } keyVar || keys.Get(keyVar) is null))
        {
            var why = $"API key not found: set environment variable '{options.ApiKeyEnvironmentVariable}' (tools\\Set-WanderSignalKeys.ps1).";
            return await BlockedAsync(request, requestKey, summary, ApiCallOutcome.BlockedDisabled, ProviderCallStatus.Blocked, why, ct);
        }

        var info = await providerStore.GetAsync(provider, ct)
                   ?? throw new InvalidOperationException($"Provider '{provider}' is missing from the ApiProvider table.");

        // 2. De-duplication cache.
        var now = Now();
        if (options.CacheMinutes > 0)
        {
            var cached = await cacheStore.TryGetAsync(provider, requestKey, now, ct);
            if (cached is not null)
            {
                long logId = await LogAsync(request, requestKey, summary, 1, ApiCallOutcome.CacheHit,
                    cached.HttpStatus, 0, cached.ResponseBody.Length, 0m, false, null, now, ct);
                var status = HasNoResultsError(cached.ResponseBody, out var noResultsMsg)
                    ? ProviderCallStatus.NoResults : ProviderCallStatus.Success;
                return new ProviderResponse(status, ApiCallOutcome.CacheHit, cached.HttpStatus, cached.ResponseBody,
                    logId, cached.CreatedAtUtc, FromCache: true, noResultsMsg);
            }
        }

        // 3. Circuit breaker: in-process state, then the shared log (a 429 seen by another process).
        var usage = await logStore.GetUsageAsync(provider, now, ct);
        var openReason = breaker.GetOpenReason(provider);
        if (openReason is null && usage.LastRateLimitedAtUtc is { } last429 &&
            now < last429.AddMinutes(options.RateLimitCooldownMinutes))
        {
            openReason = $"Provider returned HTTP 429 at {last429:yyyy-MM-dd HH:mm} UTC; " +
                         $"paused for {options.RateLimitCooldownMinutes} minutes.";
        }
        if (openReason is not null)
            return await BlockedAsync(request, requestKey, summary, ApiCallOutcome.BlockedCircuit, ProviderCallStatus.CircuitOpen, openReason, ct);

        // 4. Budget guard.
        var budgetBlock = CheckBudget(provider, options, budget, info.CostPerRequestUsd, usage);
        if (budgetBlock is not null)
            return await BlockedAsync(request, requestKey, summary, ApiCallOutcome.BlockedBudget, ProviderCallStatus.Blocked, budgetBlock, ct);
        WarnIfNearCap(provider, options, budget, usage);

        // 5 + 6. Pacing, then send with retries for transient errors only.
        var minGap = TimeSpan.FromSeconds(Math.Max(0, options.MinSecondsBetweenCalls));
        using (await pacer.WaitTurnAsync(provider, minGap, ct))
        {
            int maxAttempts = 1 + Math.Max(0, options.MaxRetries);
            for (int attempt = 1; ; attempt++)
            {
                var a = await SendOnceAsync(request, options, publicUrl, bodyJson, ct);
                bool billable = a.HttpStatus is >= 200 and < 300;   // "no results" bodies are billed too (POC)
                decimal cost = billable ? info.CostPerRequestUsd : 0m;
                string? maskedBody = a.Body is null ? null : masker.Mask(a.Body);
                string? maskedError = a.Error is null ? null : Truncate(masker.Mask(a.Error), 1000);

                var outcome = Classify(a, maskedBody, out var noResultsMessage);
                long logId = await LogAsync(request, requestKey, summary, attempt, outcome, a.HttpStatus,
                    a.DurationMs, maskedBody?.Length, cost, billable,
                    maskedError ?? (outcome is ApiCallOutcome.HttpError ? Truncate(maskedBody, 500) : noResultsMessage),
                    a.StartedAtUtc, ct);

                if (outcome is ApiCallOutcome.Success or ApiCallOutcome.NoResults)
                {
                    breaker.RecordSuccess(provider);
                    if (options.CacheMinutes > 0)
                    {
                        await cacheStore.SaveAsync(new CachedResponse(provider, requestKey, a.HttpStatus!.Value,
                            maskedBody ?? "", logId, a.StartedAtUtc, a.StartedAtUtc.AddMinutes(options.CacheMinutes)), ct);
                    }
                    var status = outcome == ApiCallOutcome.Success ? ProviderCallStatus.Success : ProviderCallStatus.NoResults;
                    return new ProviderResponse(status, outcome, a.HttpStatus, maskedBody, logId, a.StartedAtUtc, false, noResultsMessage);
                }

                if (outcome == ApiCallOutcome.RateLimited)
                {
                    breaker.RecordRateLimited(provider, options);
                    logger.LogWarning("{Provider} returned HTTP 429; provider paused for {Minutes} minutes.",
                        provider, options.RateLimitCooldownMinutes);
                    return Failed(outcome, a.HttpStatus, maskedBody, logId, "Rate limited (HTTP 429). Not retried.");
                }

                bool transient = outcome is ApiCallOutcome.Timeout or ApiCallOutcome.NetworkError
                                 || a.HttpStatus is >= 500 or 408;
                if (!transient || attempt >= maxAttempts)
                {
                    if (transient) breaker.RecordFailure(provider, options);
                    return Failed(outcome, a.HttpStatus, maskedBody, logId,
                        maskedError ?? $"HTTP {a.HttpStatus}" + (transient ? $" after {attempt} attempt(s)." : " (not retried)."));
                }

                // Exponential backoff with jitter: base × 2^(attempt-1) + random(0..base), never shorter than the pacing gap.
                double baseSec = Math.Max(0, options.RetryBaseDelaySeconds);
                var delay = TimeSpan.FromSeconds(baseSec * Math.Pow(2, attempt - 1) + Random.Shared.NextDouble() * baseSec);
                if (delay < minGap) delay = minGap;
                logger.LogInformation("{Provider} {Operation}: transient failure ({Outcome}); retry {Next} of {Max} in {Delay:0.0}s.",
                    provider, request.Operation, outcome, attempt, maxAttempts - 1, delay.TotalSeconds);
                if (delay > TimeSpan.Zero) await Task.Delay(delay, time, ct);
            }
        }
    }

    // ---------------------------------------------------------------- helpers

    private sealed record Attempt(int? HttpStatus, string? Body, string? Error, bool TimedOut, int DurationMs, DateTime StartedAtUtc);

    private async Task<Attempt> SendOnceAsync(ProviderRequest request, ProviderOptions options,
        string publicUrl, string? bodyJson, CancellationToken ct)
    {
        var started = Now();
        var sw = Stopwatch.StartNew();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, options.TimeoutSeconds)));
        try
        {
            using var msg = new HttpRequestMessage(request.Method, AddKey(publicUrl, options));
            msg.Headers.UserAgent.ParseAdd(UserAgent);
            AddKeyHeader(msg, options);
            if (bodyJson is not null)
                msg.Content = new StringContent(bodyJson, Encoding.UTF8, "application/json");

            using var resp = await http.SendAsync(msg, timeout.Token);
            string text = await resp.Content.ReadAsStringAsync(timeout.Token);
            return new Attempt((int)resp.StatusCode, text, null, false, (int)sw.ElapsedMilliseconds, started);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new Attempt(null, null, $"Timed out after {options.TimeoutSeconds}s.", true, (int)sw.ElapsedMilliseconds, started);
        }
        catch (HttpRequestException ex)
        {
            return new Attempt(null, null, $"{ex.GetType().Name}: {ex.Message}", false, (int)sw.ElapsedMilliseconds, started);
        }
    }

    private static ApiCallOutcome Classify(Attempt a, string? body, out string? noResultsMessage)
    {
        noResultsMessage = null;
        if (a.TimedOut) return ApiCallOutcome.Timeout;
        if (a.HttpStatus is null) return ApiCallOutcome.NetworkError;
        if (a.HttpStatus == (int)HttpStatusCode.TooManyRequests) return ApiCallOutcome.RateLimited;
        if (a.HttpStatus is >= 200 and < 300)
            return HasNoResultsError(body, out noResultsMessage) ? ApiCallOutcome.NoResults : ApiCallOutcome.Success;
        return ApiCallOutcome.HttpError;
    }

    /// <summary>
    /// SearchApi and SerpApi answer "no results" with HTTP 200 and a top-level "error" string,
    /// e.g. {"error":"Google Hotels didn't return any results."} (seen in POC P3 and P6).
    /// </summary>
    internal static bool HasNoResultsError(string? body, out string? message)
    {
        message = null;
        if (string.IsNullOrWhiteSpace(body) || body.TrimStart()[0] != '{') return false;
        try
        {
            if (JsonNode.Parse(body) is JsonObject obj && obj["error"] is JsonValue v && v.TryGetValue(out string? s))
            {
                message = Truncate(s, 500);
                return true;
            }
        }
        catch (JsonException) { }
        return false;
    }

    private static string? CheckBudget(string provider, ProviderOptions o, BudgetOptions b, decimal cost, ProviderUsage u)
    {
        if (o.MonthlyCapUsd is { } cap && u.ProviderSpendThisMonthUsd + cost > cap)
            return $"{provider}: monthly cap ${cap:0.00} reached (spent ${u.ProviderSpendThisMonthUsd:0.000} this month).";
        if (b.HardStopAtCap && u.AllProvidersSpendThisMonthUsd + cost > b.MonthlyCapUsd)
            return $"Global monthly cap ${b.MonthlyCapUsd:0.00} reached (spent ${u.AllProvidersSpendThisMonthUsd:0.000} this month).";
        if (o.MaxRequestsPerDay is { } perDay && u.BillableRequestsToday >= perDay)
            return $"{provider}: daily request cap {perDay} reached.";
        if (o.MaxRequestsPerMonth is { } perMonth && u.BillableRequestsThisMonth >= perMonth)
            return $"{provider}: monthly request cap {perMonth} reached.";
        return null;
    }

    private void WarnIfNearCap(string provider, ProviderOptions o, BudgetOptions b, ProviderUsage u)
    {
        decimal ratio = b.AlertAtPercent / 100m;
        if (o.MonthlyCapUsd.HasValue && o.MonthlyCapUsd.Value > 0 && u.ProviderSpendThisMonthUsd >= o.MonthlyCapUsd.Value * ratio)
            logger.LogWarning("{Provider} has used {Spent:0.000} of its {Cap:0.00} USD monthly cap.",
                provider, u.ProviderSpendThisMonthUsd, o.MonthlyCapUsd.Value);
        if (b.MonthlyCapUsd > 0 && u.AllProvidersSpendThisMonthUsd >= b.MonthlyCapUsd * ratio)
            logger.LogWarning("Total provider spend {Spent:0.000} USD has passed {Pct}% of the {Cap:0.00} USD global cap.",
                u.AllProvidersSpendThisMonthUsd, b.AlertAtPercent, b.MonthlyCapUsd);
        if (o.MaxRequestsPerMonth.HasValue && o.MaxRequestsPerMonth.Value > 0 &&
            u.BillableRequestsThisMonth >= o.MaxRequestsPerMonth.Value * ratio)
            logger.LogWarning("{Provider} has used {Used} of {Max} requests this month.",
                provider, u.BillableRequestsThisMonth, o.MaxRequestsPerMonth.Value);
    }

    private async Task<ProviderResponse> BlockedAsync(ProviderRequest request, string requestKey, string summary,
        ApiCallOutcome outcome, ProviderCallStatus status, string reason, CancellationToken ct)
    {
        logger.LogWarning("{Provider} {Operation} not called: {Reason}", request.ProviderCode, request.Operation, reason);
        long logId = await LogAsync(request, requestKey, summary, 0, outcome, null, null, null, 0m, false, reason, Now(), ct);
        return new ProviderResponse(status, outcome, null, null, logId, Now(), false, reason);
    }

    private ProviderResponse Failed(ApiCallOutcome outcome, int? httpStatus, string? body, long logId, string message) =>
        new(ProviderCallStatus.Failed, outcome, httpStatus, body, logId, Now(), false, message);

    private Task<long> LogAsync(ProviderRequest r, string requestKey, string summary, int attempt, ApiCallOutcome outcome,
        int? httpStatus, int? durationMs, int? bytes, decimal cost, bool billable, string? error, DateTime startedUtc,
        CancellationToken ct) =>
        logStore.InsertAsync(new ApiRequestLogEntry(r.ProviderCode, r.Operation, requestKey, summary, attempt, outcome,
            httpStatus, durationMs, bytes, cost, billable, error, startedUtc), ct);

    private DateTime Now() => time.GetUtcNow().UtcDateTime;

    internal static string BuildUrl(string baseUrl, string path, IReadOnlyList<KeyValuePair<string, string>> query)
    {
        var url = baseUrl.TrimEnd('/') + "/" + path.TrimStart('/');
        if (query.Count == 0) return url;
        return url + "?" + string.Join("&", query.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
    }

    /// <summary>SHA-256 of provider, operation, method, URL (without key) and body: identical requests share a key.</summary>
    internal static string ComputeRequestKey(ProviderRequest r, string publicUrl, string? bodyJson)
    {
        var text = $"{r.ProviderCode}|{r.Operation}|{r.Method.Method}|{publicUrl}|{bodyJson}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private string AddKey(string publicUrl, ProviderOptions o)
    {
        if (o.Auth != ProviderAuthStyle.QueryApiKey) return publicUrl;
        var key = RequireKey(o);
        var sep = publicUrl.Contains('?') ? "&" : "?";
        return $"{publicUrl}{sep}{Uri.EscapeDataString(o.AuthParameterName ?? "api_key")}={Uri.EscapeDataString(key)}";
    }

    private void AddKeyHeader(HttpRequestMessage msg, ProviderOptions o)
    {
        if (o.Auth == ProviderAuthStyle.HeaderApiKey)
            msg.Headers.TryAddWithoutValidation(o.AuthParameterName ?? "X-Api-Key", RequireKey(o));
        else if (o.Auth == ProviderAuthStyle.BearerToken)
            msg.Headers.TryAddWithoutValidation("Authorization", "Bearer " + RequireKey(o));
    }

    private string RequireKey(ProviderOptions o) =>
        (o.ApiKeyEnvironmentVariable is { Length: > 0 } name ? keys.Get(name) : null)
        ?? throw new InvalidOperationException(
            $"API key not found. Set environment variable '{o.ApiKeyEnvironmentVariable}' (tools\\Set-WanderSignalKeys.ps1).");

    private static string Truncate(string? s, int n) => s is null ? "" : s.Length <= n ? s : s[..n] + "...";
}
