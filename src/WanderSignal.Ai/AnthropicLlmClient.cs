using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WanderSignal.Core.Pipeline;
using WanderSignal.Providers.Pipeline;

namespace WanderSignal.Ai;

/// <summary>
/// ILlmClient for Anthropic. Order of checks before a call is sent (same spirit as ProviderGateway, D-014):
///   1. Ai:Enabled and the global kill switch (Budget:KillSwitchAllProviders)
///   2. the model has a price in config (no price = cannot measure cost = blocked)
///   3. the API key environment variable is set
///   4. AI monthly cap (Ai:MonthlyCapUsd) and the global cap (Budget:MonthlyCapUsd, AI + providers),
///      counting the worst-case output cost of this call so a call cannot run far past a cap
/// Then: send (the SDK retries 429/5xx/connection errors itself), compute cost from the reported
/// token counts, and write one dbo.AiRequestLog row. Blocked calls are logged too, at cost 0.
/// </summary>
public sealed class AnthropicLlmClient(
    IOptions<AiOptions> aiOptions,
    IOptions<BudgetOptions> budgetOptions,
    IAiRequestLogStore log,
    IApiKeySource keys,
    IAnthropicSender sender,
    TimeProvider time,
    ILogger<AnthropicLlmClient> logger) : ILlmClient
{
    private readonly AiOptions _ai = aiOptions.Value;
    private readonly BudgetOptions _budget = budgetOptions.Value;

    public async Task<LlmResult> CompleteAsync(LlmRequest request, CancellationToken ct = default)
    {
        DateTime started = time.GetUtcNow().UtcDateTime;
        bool reasoning = request.Tier == LlmModelTier.Reasoning;
        string model = reasoning ? _ai.ReasoningModel : _ai.DefaultModel;
        string effort = reasoning ? _ai.ReasoningEffort : _ai.DefaultEffort;
        int maxTokens = request.MaxTokens ?? _ai.DefaultMaxTokens;

        // 1. Switched off?
        if (!_ai.Enabled)
            return await BlockedAsync(request, model, started, AiCallOutcome.BlockedDisabled, "AI is disabled (Ai:Enabled = false).", ct);
        if (_budget.KillSwitchAllProviders)
            return await BlockedAsync(request, model, started, AiCallOutcome.BlockedDisabled, "Global kill switch is on (Budget:KillSwitchAllProviders).", ct);

        // 2. Known price?
        _ai.Models.TryGetValue(model, out var price);
        if (price is null)
            return await BlockedAsync(request, model, started, AiCallOutcome.BlockedDisabled, $"No price configured for model '{model}' (Ai:Models).", ct);

        // 3. Key present?
        string? apiKey = keys.Get(_ai.ApiKeyEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(apiKey))
            return await BlockedAsync(request, model, started, AiCallOutcome.BlockedDisabled, $"Environment variable {_ai.ApiKeyEnvironmentVariable} is not set.", ct);

        // 4. Budget. Worst case for this call = every allowed output token (input is small and not known yet).
        var usage = await log.GetUsageAsync(started, ct);
        decimal worstCaseOutput = maxTokens * price.OutputPerMTok * price.LongContextPriceMultiplier / 1_000_000m;
        if (usage.AiSpendThisMonthUsd + worstCaseOutput > _ai.MonthlyCapUsd)
            return await BlockedAsync(request, model, started, AiCallOutcome.BlockedBudget,
                $"AI monthly cap: spent ${usage.AiSpendThisMonthUsd:0.00} of ${_ai.MonthlyCapUsd:0.00}.", ct);
        if (_budget.HardStopAtCap && usage.TotalSpendThisMonthUsd + worstCaseOutput > _budget.MonthlyCapUsd)
            return await BlockedAsync(request, model, started, AiCallOutcome.BlockedBudget,
                $"Global monthly cap: spent ${usage.TotalSpendThisMonthUsd:0.00} of ${_budget.MonthlyCapUsd:0.00}.", ct);
        if (_ai.MonthlyCapUsd > 0 && usage.AiSpendThisMonthUsd >= _ai.MonthlyCapUsd * _budget.AlertAtPercent / 100m)
            logger.LogWarning("AI spend ${Spent:0.00} has reached {Percent}% of the ${Cap:0.00} monthly cap.",
                usage.AiSpendThisMonthUsd, _budget.AlertAtPercent, _ai.MonthlyCapUsd);

        // Send.
        var watch = Stopwatch.StartNew();
        AnthropicReply reply;
        try
        {
            reply = await sender.SendAsync(apiKey, model, effort, maxTokens, request.SystemPrompt, request.UserMessage, ct);
        }
        catch (AiCallException ex)
        {
            // Failed calls are not billed (no tokens reported), so cost is 0.
            long failedId = await log.InsertAsync(Entry(request, model, ex.Outcome, null, 0m, (int)watch.ElapsedMilliseconds, ex.Message, started), ct);
            logger.LogWarning("AI call {Purpose} failed: {Outcome} {Message}", request.Purpose, ex.Outcome, ex.Message);
            return new LlmResult(LlmCallStatus.Failed, null, model, 0, 0, 0m, failedId, ex.Message);
        }

        decimal cost = AiCostCalculator.Estimate(price, reply.Usage) ?? 0m;
        bool refused = reply.StopReason.Equals("refusal", StringComparison.OrdinalIgnoreCase);
        bool truncated = reply.StopReason.Equals("max_tokens", StringComparison.OrdinalIgnoreCase);

        var outcome = refused ? AiCallOutcome.Refused : AiCallOutcome.Success;
        long id = await log.InsertAsync(Entry(request, model, outcome, reply.Usage, cost, (int)watch.ElapsedMilliseconds,
            truncated ? "Answer truncated at MaxTokens." : null, started), ct);

        var status = refused ? LlmCallStatus.Refused : truncated ? LlmCallStatus.Truncated : LlmCallStatus.Success;
        return new LlmResult(status, refused ? null : reply.Text, model,
            reply.Usage.InputTokens, reply.Usage.OutputTokens, cost, id,
            refused ? "The model declined this request." : truncated ? "Answer truncated at MaxTokens." : null);
    }

    private async Task<LlmResult> BlockedAsync(LlmRequest request, string model, DateTime started,
        AiCallOutcome outcome, string message, CancellationToken ct)
    {
        long id = await log.InsertAsync(Entry(request, model, outcome, null, 0m, null, message, started), ct);
        logger.LogInformation("AI call {Purpose} blocked: {Message}", request.Purpose, message);
        return new LlmResult(LlmCallStatus.Blocked, null, model, 0, 0, 0m, id, message);
    }

    private static AiRequestLogEntry Entry(LlmRequest r, string model, AiCallOutcome outcome, LlmUsage? u,
        decimal cost, int? durationMs, string? error, DateTime started) =>
        new(model, r.Purpose, r.PromptVersion, outcome,
            u?.InputTokens, u?.OutputTokens, u?.CacheReadTokens, u?.CacheWriteTokens,
            cost, durationMs, error, started);
}
