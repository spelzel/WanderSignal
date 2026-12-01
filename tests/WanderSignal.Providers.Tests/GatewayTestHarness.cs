using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using WanderSignal.Core.Pipeline;
using WanderSignal.Providers.Pipeline;

namespace WanderSignal.Providers.Tests;

/// <summary>
/// Builds a ProviderGateway with fake HTTP and in-memory stores, so tests make NO network calls
/// and need no database.
/// </summary>
internal sealed class GatewayTestHarness
{
    public const string Provider = "testapi";
    public const string Key = "TEST-SECRET-KEY-12345";

    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2030, 1, 15, 12, 0, 0, TimeSpan.Zero));
    public FakeHttpHandler Http { get; } = new();
    public InMemoryLogStore Log { get; } = new();
    public InMemoryCacheStore Cache { get; } = new();
    public ProviderOptions Options { get; } = new()
    {
        Enabled = true,
        BaseUrl = "https://test.invalid/api/",
        Auth = ProviderAuthStyle.QueryApiKey,
        AuthParameterName = "api_key",
        ApiKeyEnvironmentVariable = "WS_TEST_KEY",
        MinSecondsBetweenCalls = 0,
        RetryBaseDelaySeconds = 0,
        MaxRetries = 2,
        TimeoutSeconds = 5,
        RateLimitCooldownMinutes = 30,
        FailuresBeforeCircuitOpens = 3,
        CircuitOpenMinutes = 10,
    };
    public BudgetOptions Budget { get; } = new() { MonthlyCapUsd = 50m, HardStopAtCap = true };
    public decimal CostPerRequest { get; set; } = 0.004m;
    public string? KeyValue { get; set; } = Key;

    private ProviderCircuitBreaker? _breaker;
    private ProviderPacer? _pacer;

    public ProviderGateway Build()
    {
        var catalog = new ProviderOptionsCatalog(new Dictionary<string, ProviderOptions> { [Provider] = Options });
        var keys = new FakeKeys(this);
        _breaker ??= new ProviderCircuitBreaker(Time);   // shared across Build() calls, like the real singleton
        _pacer ??= new ProviderPacer(Time);
        return new ProviderGateway(
            new HttpClient(Http),
            catalog,
            Microsoft.Extensions.Options.Options.Create(Budget),
            keys,
            new SecretMasker(catalog, keys),
            new FakeProviderStore(this),
            Log,
            Cache,
            _breaker,
            _pacer,
            Time,
            NullLogger<ProviderGateway>.Instance);
    }

    public static ProviderRequest Request(string q = "x") =>
        new(Provider, "test_op", HttpMethod.Get, "search", [new("q", q)]);

    private sealed class FakeKeys(GatewayTestHarness h) : IApiKeySource
    {
        public string? Get(string variableName) => variableName == "WS_TEST_KEY" ? h.KeyValue : null;
    }

    private sealed class FakeProviderStore(GatewayTestHarness h) : IApiProviderStore
    {
        public Task<ApiProviderInfo?> GetAsync(string providerCode, CancellationToken ct = default) =>
            Task.FromResult<ApiProviderInfo?>(new ApiProviderInfo(providerCode, "Test API", h.CostPerRequest,
                "test", null, "test", "Verified"));
    }
}

/// <summary>Returns queued responses in order and records every request it receives.</summary>
internal sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>> _responses = new();
    public List<string> RequestedUrls { get; } = [];

    public void Enqueue(HttpStatusCode status, string body) =>
        _responses.Enqueue((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) }));

    public void EnqueueHang() =>
        _responses.Enqueue(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; });

    public void EnqueueNetworkError() =>
        _responses.Enqueue((_, _) => throw new HttpRequestException("Connection refused (test)."));

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        RequestedUrls.Add(request.RequestUri!.ToString());
        if (_responses.Count == 0) throw new InvalidOperationException("Unexpected HTTP call: no response queued.");
        return _responses.Dequeue()(request, ct);
    }
}

internal sealed class InMemoryLogStore : IApiRequestLogStore
{
    public List<ApiRequestLogEntry> Entries { get; } = [];
    public decimal OtherProvidersSpend { get; set; }

    public Task<long> InsertAsync(ApiRequestLogEntry entry, CancellationToken ct = default)
    {
        Entries.Add(entry);
        return Task.FromResult((long)Entries.Count);
    }

    public Task<ProviderUsage> GetUsageAsync(string providerCode, DateTime nowUtc, CancellationToken ct = default)
    {
        var monthStart = new DateTime(nowUtc.Year, nowUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var mine = Entries.Where(e => e.ProviderCode == providerCode).ToList();
        var month = mine.Where(e => e.StartedAtUtc >= monthStart).ToList();
        return Task.FromResult(new ProviderUsage(
            month.Sum(e => e.EstimatedCostUsd),
            Entries.Where(e => e.StartedAtUtc >= monthStart).Sum(e => e.EstimatedCostUsd) + OtherProvidersSpend,
            mine.Count(e => e.IsBillable && e.StartedAtUtc >= nowUtc.Date),
            month.Count(e => e.IsBillable),
            mine.Where(e => e.Outcome == ApiCallOutcome.RateLimited).Select(e => (DateTime?)e.StartedAtUtc).Max()));
    }
}

internal sealed class InMemoryCacheStore : IResponseCacheStore
{
    public Dictionary<string, CachedResponse> Items { get; } = [];

    public Task<CachedResponse?> TryGetAsync(string providerCode, string requestKey, DateTime nowUtc, CancellationToken ct = default) =>
        Task.FromResult(Items.TryGetValue(providerCode + "|" + requestKey, out var c) && c.ExpiresAtUtc > nowUtc ? c : null);

    public Task SaveAsync(CachedResponse response, CancellationToken ct = default)
    {
        Items[response.ProviderCode + "|" + response.RequestKey] = response;
        return Task.CompletedTask;
    }
}
