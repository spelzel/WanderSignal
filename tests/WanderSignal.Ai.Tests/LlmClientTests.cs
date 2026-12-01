using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using WanderSignal.Ai;
using WanderSignal.Core.Pipeline;
using WanderSignal.Providers.Pipeline;

namespace WanderSignal.Ai.Tests;

// No live calls: the Anthropic SDK is replaced by FakeSender, and the log by an in-memory list.

public class AiCostCalculatorTests
{
    private static readonly ModelPrice Haiku = new()
    {
        InputPerMTok = 0.10m, OutputPerMTok = 0.50m, CacheWritePerMTok = 0.125m, CacheReadPerMTok = 0.01m,
        LongContextAboveInputTokens = 100_000, LongContextPriceMultiplier = 5m,
    };

    [Fact]
    public void Prices_each_token_kind()
    {
        // 10,000 in × $0.10 + 2,000 out × $0.50 + 1,000 read × $0.01 + 1,000 write × $0.125 (per million)
        var cost = AiCostCalculator.Estimate(Haiku, new LlmUsage(10_000, 2_000, 1_000, 1_000));
        Assert.Equal(0.00214m, cost);   // 0.001 + 0.001 + 0.00001 + 0.000125 = 0.002135 → rounded to 5 places
    }

    [Fact]
    public void Long_prompt_uses_the_higher_price_and_counts_cache_tokens()
    {
        // 90,000 input + 20,000 cache read = 110,000 prompt tokens > 100,000 → everything × 5
        var cost = AiCostCalculator.Estimate(Haiku, new LlmUsage(90_000, 1_000, 20_000, 0));
        Assert.Equal(Math.Round((90_000 * 0.10m + 1_000 * 0.50m + 20_000 * 0.01m) * 5m / 1_000_000m, 5), cost);
    }

    [Fact]
    public void Unknown_price_returns_null() => Assert.Null(AiCostCalculator.Estimate(null, new LlmUsage(1, 1, 0, 0)));
}

public class AnthropicLlmClientTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2030, 3, 15, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryAiLog _log = new();
    private readonly FakeSender _sender = new();

    private AnthropicLlmClient Create(Action<AiOptions>? ai = null, Action<BudgetOptions>? budget = null, string? key = "test-key")
    {
        var aiOptions = new AiOptions
        {
            Enabled = true,
            MonthlyCapUsd = 10m,
            DefaultMaxTokens = 1000,
            Models =
            {
                ["claude-haiku-5-5"] = new ModelPrice { InputPerMTok = 0.10m, OutputPerMTok = 0.50m },
                ["claude-sonnet-5-5"] = new ModelPrice { InputPerMTok = 2m, OutputPerMTok = 10m },
            },
        };
        ai?.Invoke(aiOptions);
        var budgetOptions = new BudgetOptions { MonthlyCapUsd = 50m, AlertAtPercent = 80, HardStopAtCap = true };
        budget?.Invoke(budgetOptions);

        return new AnthropicLlmClient(Options.Create(aiOptions), Options.Create(budgetOptions), _log,
            new FixedKeySource(key), _sender, _time, NullLogger<AnthropicLlmClient>.Instance);
    }

    private static LlmRequest Request(LlmModelTier tier = LlmModelTier.Default) =>
        new("interpret_request", "You are a travel assistant.", "Somewhere warm in January", tier, PromptVersion: "v1");

    [Fact]
    public async Task Success_logs_tokens_and_cost()
    {
        _sender.Reply = new AnthropicReply("Try Cancun.", "end_turn", new LlmUsage(1_000, 200, 0, 0));

        var result = await Create().CompleteAsync(Request());

        Assert.Equal(LlmCallStatus.Success, result.Status);
        Assert.Equal("Try Cancun.", result.Text);
        Assert.Equal(0.0002m, result.EstimatedCostUsd);          // 1,000 × 0.10 + 200 × 0.50, per million
        var row = Assert.Single(_log.Rows);
        Assert.Equal(AiCallOutcome.Success, row.Outcome);
        Assert.Equal(("claude-haiku-5-5", "low", 1000), (_sender.LastModel, _sender.LastEffort, _sender.LastMaxTokens));
        Assert.Equal((1_000, 200, 0.0002m, "v1"), (row.InputTokens!.Value, row.OutputTokens!.Value, row.EstimatedCostUsd, row.PromptVersion));
    }

    [Fact]
    public async Task Reasoning_tier_uses_the_reasoning_model_and_effort()
    {
        await Create().CompleteAsync(Request(LlmModelTier.Reasoning));
        Assert.Equal(("claude-sonnet-5-5", "medium"), (_sender.LastModel, _sender.LastEffort));
    }

    [Fact]
    public async Task Disabled_blocks_without_calling()
    {
        var result = await Create(ai: o => o.Enabled = false).CompleteAsync(Request());
        Assert.Equal(LlmCallStatus.Blocked, result.Status);
        Assert.Equal(0, _sender.Calls);
        Assert.Equal(AiCallOutcome.BlockedDisabled, Assert.Single(_log.Rows).Outcome);
    }

    [Fact]
    public async Task Kill_switch_blocks()
    {
        var result = await Create(budget: b => b.KillSwitchAllProviders = true).CompleteAsync(Request());
        Assert.Equal(LlmCallStatus.Blocked, result.Status);
        Assert.Equal(0, _sender.Calls);
    }

    [Fact]
    public async Task Missing_key_or_price_blocks()
    {
        Assert.Equal(LlmCallStatus.Blocked, (await Create(key: null).CompleteAsync(Request())).Status);
        Assert.Equal(LlmCallStatus.Blocked, (await Create(ai: o => o.DefaultModel = "claude-unpriced").CompleteAsync(Request())).Status);
        Assert.Equal(0, _sender.Calls);
    }

    [Fact]
    public async Task Ai_cap_blocks_including_worst_case_output()
    {
        // Spent $9.9996; worst case output = 1,000 × $0.50 / 1M = $0.0005 → would pass $10.
        _log.AiSpend = 9.9996m;
        var result = await Create().CompleteAsync(Request());
        Assert.Equal(LlmCallStatus.Blocked, result.Status);
        Assert.Equal(AiCallOutcome.BlockedBudget, Assert.Single(_log.Rows).Outcome);
        Assert.Equal(0, _sender.Calls);
    }

    [Fact]
    public async Task Global_cap_counts_ai_and_provider_spend()
    {
        _log.AiSpend = 1m;
        _log.ProviderSpend = 49.9999m;   // AI + providers ≥ $50 global cap
        Assert.Equal(LlmCallStatus.Blocked, (await Create().CompleteAsync(Request())).Status);

        // With HardStopAtCap off, the global cap only warns.
        Assert.Equal(LlmCallStatus.Success, (await Create(budget: b => b.HardStopAtCap = false).CompleteAsync(Request())).Status);
    }

    [Fact]
    public async Task Refusal_returns_no_text_but_is_logged_with_cost()
    {
        _sender.Reply = new AnthropicReply("", "refusal", new LlmUsage(500, 10, 0, 0));
        var result = await Create().CompleteAsync(Request());
        Assert.Equal(LlmCallStatus.Refused, result.Status);
        Assert.Null(result.Text);
        var row = Assert.Single(_log.Rows);
        Assert.Equal(AiCallOutcome.Refused, row.Outcome);
        Assert.True(row.EstimatedCostUsd > 0);
    }

    [Fact]
    public async Task Max_tokens_stop_is_reported_as_truncated()
    {
        _sender.Reply = new AnthropicReply("partial", "max_tokens", new LlmUsage(500, 1000, 0, 0));
        var result = await Create().CompleteAsync(Request());
        Assert.Equal(LlmCallStatus.Truncated, result.Status);
        Assert.Equal("partial", result.Text);
    }

    [Fact]
    public async Task Failure_is_logged_with_zero_cost()
    {
        _sender.Error = new AiCallException(AiCallOutcome.RateLimited, "429 too many requests");
        var result = await Create().CompleteAsync(Request());
        Assert.Equal(LlmCallStatus.Failed, result.Status);
        var row = Assert.Single(_log.Rows);
        Assert.Equal((AiCallOutcome.RateLimited, 0m), (row.Outcome, row.EstimatedCostUsd));
    }
}

// ---- test doubles ----

internal sealed class FakeSender : IAnthropicSender
{
    public AnthropicReply Reply { get; set; } = new("ok", "end_turn", new LlmUsage(100, 10, 0, 0));
    public AiCallException? Error { get; set; }
    public int Calls { get; private set; }
    public string? LastModel, LastEffort;
    public int LastMaxTokens;

    public Task<AnthropicReply> SendAsync(string apiKey, string model, string effort, int maxTokens,
        string systemPrompt, string userMessage, CancellationToken ct)
    {
        Calls++;
        (LastModel, LastEffort, LastMaxTokens) = (model, effort, maxTokens);
        if (Error is not null) throw Error;
        return Task.FromResult(Reply);
    }
}

internal sealed class InMemoryAiLog : IAiRequestLogStore
{
    public List<AiRequestLogEntry> Rows { get; } = [];
    public decimal AiSpend { get; set; }
    public decimal ProviderSpend { get; set; }

    public Task<long> InsertAsync(AiRequestLogEntry entry, CancellationToken ct = default)
    {
        Rows.Add(entry);
        return Task.FromResult((long)Rows.Count);
    }

    public Task<AiUsage> GetUsageAsync(DateTime nowUtc, CancellationToken ct = default) =>
        Task.FromResult(new AiUsage(AiSpend, AiSpend + ProviderSpend));
}

internal sealed class FixedKeySource(string? key) : IApiKeySource
{
    public string? Get(string variableName) => key;
}
