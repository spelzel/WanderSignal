using System.Text.Json;

namespace WanderSignal.Poc.Infrastructure;

/// <summary>
/// Persistent per-provider request counter with HARD caps. Every outbound call
/// must pass <see cref="EnsureCanCall"/> first; attempts count against the cap
/// even if they fail, so a bug can never burn through a free allowance.
/// Stored in data/usage.json so caps survive across runs.
/// </summary>
public sealed class UsageLedger
{
    // Caps are deliberately well below each free allowance (see docs/POC_SETUP.md).
    public static readonly IReadOnlyDictionary<string, int> CallCaps = new Dictionary<string, int>
    {
        ["serpapi"] = 40,     // free plan: 250 / month
        ["searchapi"] = 60,   // free trial: 100 one-time
        ["ignav"] = 40,       // free: 1,000 one-time
        ["liteapi"] = 20,     // sandbox
        ["openmeteo"] = 60,   // free: 10,000 / day
        ["anthropic"] = 20,   // paid per token (also capped in dollars below)
    };

    public const decimal AnthropicDollarCap = 1.00m;

    private readonly string _path;
    private readonly Dictionary<string, ProviderUsage> _usage;

    public UsageLedger(string dataDir)
    {
        _path = Path.Combine(dataDir, "usage.json");
        _usage = File.Exists(_path)
            ? JsonSerializer.Deserialize<Dictionary<string, ProviderUsage>>(File.ReadAllText(_path)) ?? new()
            : new();
    }

    public ProviderUsage For(string provider) =>
        _usage.TryGetValue(provider, out var u) ? u : _usage[provider] = new ProviderUsage();

    public void EnsureCanCall(string provider)
    {
        var u = For(provider);
        var cap = CallCaps.TryGetValue(provider, out var c) ? c : 0;
        if (u.Attempts >= cap)
            throw new CapReachedException($"{provider}: proof-of-concept cap of {cap} calls reached ({u.Attempts} used).");
        if (provider == "anthropic" && u.EstimatedCostUsd >= AnthropicDollarCap)
            throw new CapReachedException($"anthropic: ${AnthropicDollarCap} proof-of-concept cap reached.");
    }

    public void Record(string provider, bool success, decimal estimatedCostUsd)
    {
        var u = For(provider);
        u.Attempts++;
        if (success) u.Successes++;
        u.EstimatedCostUsd += estimatedCostUsd;
        u.LastCallUtc = DateTime.UtcNow;
        Save();
    }

    private void Save() =>
        File.WriteAllText(_path, JsonSerializer.Serialize(_usage, new JsonSerializerOptions { WriteIndented = true }));

    public void Print()
    {
        Console.WriteLine($"{"Provider",-11} {"Attempts",8} {"OK",4} {"Cap",5} {"Est. $",8}");
        foreach (var (name, cap) in CallCaps)
        {
            var u = For(name);
            Console.WriteLine($"{name,-11} {u.Attempts,8} {u.Successes,4} {cap,5} {u.EstimatedCostUsd,8:0.0000}");
        }
    }
}

public sealed class ProviderUsage
{
    public int Attempts { get; set; }
    public int Successes { get; set; }
    public decimal EstimatedCostUsd { get; set; }
    public DateTime? LastCallUtc { get; set; }
}

public sealed class CapReachedException(string message) : Exception(message);
