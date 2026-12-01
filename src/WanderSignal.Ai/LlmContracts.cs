namespace WanderSignal.Ai;

// ---------------------------------------------------------------------------------
// ILlmClient: the only way the app talks to an AI model. AI interprets, ranks and explains;
// it never supplies prices or availability (CLAUDE.md). Every call, including blocked ones,
// is written to dbo.AiRequestLog with token counts and estimated cost.
// ---------------------------------------------------------------------------------

/// <summary>Default = cheap model (Haiku); Reasoning = stronger model (Sonnet). Set in config.</summary>
public enum LlmModelTier { Default, Reasoning }

public enum LlmCallStatus
{
    /// <summary>Answer returned.</summary>
    Success,
    /// <summary>Answer cut off at MaxTokens; Text is incomplete.</summary>
    Truncated,
    /// <summary>The model declined (stop_reason "refusal").</summary>
    Refused,
    /// <summary>Not sent: AI disabled, key missing, kill switch, or a spending cap reached.</summary>
    Blocked,
    /// <summary>Sent but failed (HTTP error, rate limit after retries, timeout, network).</summary>
    Failed,
}

/// <param name="Purpose">Short label stored in the log, e.g. "interpret_request".</param>
/// <param name="PromptVersion">Version of the prompt text, e.g. "v1", so results can be compared over time.</param>
public sealed record LlmRequest(
    string Purpose,
    string SystemPrompt,
    string UserMessage,
    LlmModelTier Tier = LlmModelTier.Default,
    int? MaxTokens = null,
    string? PromptVersion = null);

public sealed record LlmResult(
    LlmCallStatus Status,
    string? Text,
    string Model,
    int InputTokens,
    int OutputTokens,
    decimal EstimatedCostUsd,
    long? AiRequestLogId,
    string? Message)
{
    public bool IsSuccess => Status == LlmCallStatus.Success;
}

public interface ILlmClient
{
    Task<LlmResult> CompleteAsync(LlmRequest request, CancellationToken ct = default);
}
