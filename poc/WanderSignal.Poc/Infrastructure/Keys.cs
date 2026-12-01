namespace WanderSignal.Poc.Infrastructure;

/// <summary>
/// Reads API keys from environment variables. Checks the current process first,
/// then the Windows *User* scope (so keys saved with Set-WanderSignalKeys.ps1 work
/// even before the terminal is restarted). Key values are never logged or printed.
/// </summary>
public static class Keys
{
    public const string SerpApi = "WS_SERPAPI_KEY";
    public const string SearchApi = "WS_SEARCHAPI_KEY";
    public const string LiteApi = "WS_LITEAPI_KEY";
    public const string Ignav = "WS_IGNAV_KEY";
    // Owner's naming, not the SDK default (ANTHROPIC_API_KEY). The Anthropic client
    // will NOT find this automatically: pass Keys.Require(Keys.Anthropic) as its ApiKey.
    public const string Anthropic = "MYAPP_ANTHROPIC_API_KEY";

    public static string? Get(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value) && OperatingSystem.IsWindows())
            value = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>Every key value that is currently set, for masking anything written to disk or console.</summary>
    public static IEnumerable<string> AllSetValues() =>
        new[] { SerpApi, SearchApi, LiteApi, Ignav, Anthropic }
            .Select(Get)
            .Where(v => v is { Length: >= 8 })!;

    /// <summary>Replaces any known key value in the text with ***. Some providers echo the key in
    /// response bodies (e.g., SerpApi account.json has an "api_key" field).</summary>
    public static string MaskSecrets(string text)
    {
        foreach (var value in AllSetValues())
            text = text.Replace(value, "***");
        return text;
    }

    public static string Require(string name) =>
        Get(name) ?? throw new InvalidOperationException(
            $"Environment variable {name} is not set. Run tools\\Set-WanderSignalKeys.ps1.");
}
