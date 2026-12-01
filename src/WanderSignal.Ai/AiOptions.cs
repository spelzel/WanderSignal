namespace WanderSignal.Ai;

/// <summary>"Ai" section of appsettings. The API key is read from the environment variable named here.</summary>
public sealed class AiOptions
{
    public const string SectionName = "Ai";

    /// <summary>Off by default. AI calls cost money, so they must be switched on deliberately.</summary>
    public bool Enabled { get; set; }

    public string ApiKeyEnvironmentVariable { get; set; } = "MYAPP_ANTHROPIC_API_KEY";

    /// <summary>Cheap model for routine work (interpreting a request, short explanations).</summary>
    public string DefaultModel { get; set; } = "claude-haiku-5-5";

    /// <summary>Stronger model for ranking and comparisons.</summary>
    public string ReasoningModel { get; set; } = "claude-sonnet-5-5";

    /// <summary>Effort per tier: low, medium, high or max. Lower effort = fewer thinking tokens = lower cost.</summary>
    public string DefaultEffort { get; set; } = "low";
    public string ReasoningEffort { get; set; } = "medium";

    /// <summary>AI spending cap per UTC calendar month. Calls are blocked once it is reached.</summary>
    public decimal MonthlyCapUsd { get; set; } = 10.00m;

    public int DefaultMaxTokens { get; set; } = 4000;
    public int TimeoutSeconds { get; set; } = 120;

    /// <summary>Retries done by the Anthropic SDK itself (429, 5xx and connection errors, honoring retry-after).</summary>
    public int MaxRetries { get; set; } = 2;

    /// <summary>For future background jobs (Batch API = half price, results within 24 h). Not used yet.</summary>
    public bool UseBatchApiForBackgroundJobs { get; set; } = true;

    /// <summary>Price list per model id, used to estimate the cost of each call. Keep in sync with the pricing page.</summary>
    public Dictionary<string, ModelPrice> Models { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// USD per million tokens. Source: https://platform.claude.com/docs/en/about-claude/pricing (Verified 2026-12-01).
/// LongContext*: some models (Haiku 5.5) charge a multiple of every price when the prompt is over a size threshold.
/// </summary>
public sealed class ModelPrice
{
    public decimal InputPerMTok { get; set; }
    public decimal OutputPerMTok { get; set; }
    public decimal CacheWritePerMTok { get; set; }   // 5-minute cache writes
    public decimal CacheReadPerMTok { get; set; }
    public int? LongContextAboveInputTokens { get; set; }
    public decimal LongContextPriceMultiplier { get; set; } = 1m;
}
