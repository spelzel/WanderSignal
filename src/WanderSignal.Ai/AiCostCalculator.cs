namespace WanderSignal.Ai;

/// <summary>Token counts reported by the API for one call (output includes thinking tokens).</summary>
public sealed record LlmUsage(int InputTokens, int OutputTokens, int CacheReadTokens, int CacheWriteTokens);

public static class AiCostCalculator
{
    /// <summary>
    /// Estimated cost in USD. Returns null when the model has no price in config (the caller then
    /// blocks the call: we never spend money we cannot measure).
    /// The prompt size for the long-context rule counts all input tokens, including cache reads and writes.
    /// </summary>
    public static decimal? Estimate(ModelPrice? price, LlmUsage u)
    {
        if (price is null) return null;

        decimal multiplier = 1m;
        int promptTokens = u.InputTokens + u.CacheReadTokens + u.CacheWriteTokens;
        if (price.LongContextAboveInputTokens.HasValue && promptTokens > price.LongContextAboveInputTokens.Value)
            multiplier = price.LongContextPriceMultiplier;

        decimal cost =
              u.InputTokens      * price.InputPerMTok
            + u.OutputTokens     * price.OutputPerMTok
            + u.CacheReadTokens  * price.CacheReadPerMTok
            + u.CacheWriteTokens * price.CacheWritePerMTok;

        return Math.Round(cost * multiplier / 1_000_000m, 5);
    }
}
