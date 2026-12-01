namespace WanderSignal.Providers.Pipeline;

/// <summary>Provider codes as stored in the ApiProvider table. Config section names map to these.</summary>
public static class ProviderCodes
{
    public const string SearchApi = "searchapi";
    public const string SerpApi = "serpapi";
    public const string Ignav = "ignav";
    public const string OpenMeteo = "openmeteo";
}

/// <summary>How the API key is sent. The key itself is never in config: only the NAME of the
/// environment variable that holds it.</summary>
public enum ProviderAuthStyle
{
    None,           // no key (Open-Meteo free tier)
    QueryApiKey,    // ?api_key=... (SearchApi, SerpApi; verified in POC)
    HeaderApiKey,   // X-Api-Key: ... (Ignav; verified in POC)
    BearerToken,    // Authorization: Bearer ...
}

/// <summary>
/// "Budget" section of appsettings.json: global switches and caps that apply to every provider.
/// </summary>
public sealed class BudgetOptions
{
    public const string SectionName = "Budget";

    /// <summary>Global spending cap per UTC calendar month, all providers together.</summary>
    public decimal MonthlyCapUsd { get; set; } = 50m;

    /// <summary>Log a warning when a provider or the total passes this share of its cap.</summary>
    public int AlertAtPercent { get; set; } = 80;

    /// <summary>When true, calls are blocked once the global cap would be exceeded.</summary>
    public bool HardStopAtCap { get; set; } = true;

    /// <summary>Emergency stop: when true, NO external provider call is made.</summary>
    public bool KillSwitchAllProviders { get; set; }
}

/// <summary>One entry under "Providers" in appsettings.json (e.g. "Providers:SearchApi").</summary>
public sealed class ProviderOptions
{
    public bool Enabled { get; set; }
    public string BaseUrl { get; set; } = "";
    public ProviderAuthStyle Auth { get; set; } = ProviderAuthStyle.None;

    /// <summary>Query parameter or header name for the key, e.g. "api_key" or "X-Api-Key".</summary>
    public string? AuthParameterName { get; set; }

    /// <summary>Name of the environment variable that holds the key, e.g. "WS_SEARCHAPI_KEY".</summary>
    public string? ApiKeyEnvironmentVariable { get; set; }

    /// <summary>Per-provider monthly spending cap (estimated cost). Null = only the global cap applies.</summary>
    public decimal? MonthlyCapUsd { get; set; }

    /// <summary>Billable-request caps. Null = no cap. Free tiers (SerpApi 250/month) use these.</summary>
    public int? MaxRequestsPerDay { get; set; }
    public int? MaxRequestsPerMonth { get; set; }

    /// <summary>Minimum gap between calls to this provider (pacing). Open-Meteo needs ~35 s for 10-year requests.</summary>
    public double MinSecondsBetweenCalls { get; set; } = 1;

    /// <summary>Identical requests within this window are answered from ResponseCache. 0 = no cache.</summary>
    public int CacheMinutes { get; set; }

    /// <summary>Extra attempts after a transient failure (5xx, 408, timeout, network). 429 is never retried.</summary>
    public int MaxRetries { get; set; } = 2;
    public double RetryBaseDelaySeconds { get; set; } = 2;

    public int TimeoutSeconds { get; set; } = 60;

    /// <summary>After an HTTP 429, no calls to this provider for this many minutes (all processes).</summary>
    public int RateLimitCooldownMinutes { get; set; } = 30;

    /// <summary>After this many failed calls in a row (retries exhausted), pause the provider.</summary>
    public int FailuresBeforeCircuitOpens { get; set; } = 5;
    public int CircuitOpenMinutes { get; set; } = 10;
}

/// <summary>Case-insensitive lookup of provider options by provider code ("searchapi" finds "SearchApi").</summary>
public sealed class ProviderOptionsCatalog
{
    private readonly Dictionary<string, ProviderOptions> _byCode;

    public ProviderOptionsCatalog(IDictionary<string, ProviderOptions> fromConfig) =>
        _byCode = new Dictionary<string, ProviderOptions>(fromConfig, StringComparer.OrdinalIgnoreCase);

    public ProviderOptions Get(string providerCode) =>
        _byCode.TryGetValue(providerCode, out var o)
            ? o
            : throw new InvalidOperationException($"No configuration found for provider '{providerCode}' under \"Providers\".");

    public IEnumerable<ProviderOptions> All => _byCode.Values;
}
