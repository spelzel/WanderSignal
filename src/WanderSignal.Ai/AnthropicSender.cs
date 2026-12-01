using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;

namespace WanderSignal.Ai;

/// <summary>What came back from one Messages API call, in plain types (no SDK types leak out).</summary>
public sealed record AnthropicReply(string Text, string StopReason, LlmUsage Usage);

/// <summary>
/// Sends one request to the Anthropic Messages API. Separated from AnthropicLlmClient so the budget and
/// logging logic can be unit-tested with a fake sender (no live calls in tests).
/// Throws AiCallException on failure.
/// </summary>
public interface IAnthropicSender
{
    Task<AnthropicReply> SendAsync(string apiKey, string model, string effort, int maxTokens,
        string systemPrompt, string userMessage, CancellationToken ct);
}

public sealed class AiCallException(WanderSignal.Core.Pipeline.AiCallOutcome outcome, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public WanderSignal.Core.Pipeline.AiCallOutcome Outcome { get; } = outcome;
}

/// <summary>The real sender, using the official Anthropic C# SDK (NuGet "Anthropic").</summary>
public sealed class AnthropicSdkSender(AiOptions options) : IAnthropicSender
{
    private AnthropicClient? _client;
    private string? _clientKey;
    private readonly Lock _lock = new();

    public async Task<AnthropicReply> SendAsync(string apiKey, string model, string effort, int maxTokens,
        string systemPrompt, string userMessage, CancellationToken ct)
    {
        var client = GetClient(apiKey);
        try
        {
            // Thinking is left at the model default (adaptive). "Effort" controls how much the model thinks.
            var response = await client.Messages.Create(new MessageCreateParams
            {
                Model = model,
                MaxTokens = maxTokens,
                System = systemPrompt,
                OutputConfig = new OutputConfig { Effort = ToEffort(effort) },
                Messages = [new UserMessageParam { Content = userMessage }],
            }, cancellationToken: ct);

            string text = string.Concat(response.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
            var usage = new LlmUsage(
                InputTokens: (int)response.Usage.InputTokens,
                OutputTokens: (int)response.Usage.OutputTokens,
                CacheReadTokens: (int)(response.Usage.CacheReadInputTokens ?? 0),
                CacheWriteTokens: (int)(response.Usage.CacheCreationInputTokens ?? 0));
            // Raw() = the value exactly as the API sent it ("end_turn", "max_tokens", "refusal", ...).
            return new AnthropicReply(text, response.StopReason?.Raw() ?? "", usage);
        }
        catch (AnthropicRateLimitException ex) { throw new AiCallException(Core.Pipeline.AiCallOutcome.RateLimited, ex.Message, ex); }
        catch (AnthropicApiException ex)       { throw new AiCallException(Core.Pipeline.AiCallOutcome.HttpError, ex.Message, ex); }
        catch (HttpRequestException ex)        { throw new AiCallException(Core.Pipeline.AiCallOutcome.NetworkError, ex.Message, ex); }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new AiCallException(Core.Pipeline.AiCallOutcome.Timeout, "The AI call timed out.", ex);
        }
    }

    private AnthropicClient GetClient(string apiKey)
    {
        lock (_lock)
        {
            if (_client is null || _clientKey != apiKey)
            {
                _client = new AnthropicClient
                {
                    ApiKey = apiKey,
                    Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds),
                    MaxRetries = options.MaxRetries,
                };
                _clientKey = apiKey;
            }
            return _client;
        }
    }

    private static Effort ToEffort(string effort) => effort.ToLowerInvariant() switch
    {
        "low" => Effort.Low,
        "medium" => Effort.Medium,
        "high" => Effort.High,
        "max" => Effort.Max,
        _ => throw new InvalidOperationException($"Unknown AI effort '{effort}'. Use low, medium, high or max."),
    };
}
