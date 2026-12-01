using System.Text.RegularExpressions;

namespace WanderSignal.Providers.Pipeline;

/// <summary>Where API key values come from. An interface so tests can supply fake keys.</summary>
public interface IApiKeySource
{
    /// <summary>Returns the value of the named variable, or null when it is not set.</summary>
    string? Get(string variableName);
}

/// <summary>
/// Reads keys from environment variables: the current process first, then (on Windows) the
/// user's saved variables, so keys stored with tools\Set-WanderSignalKeys.ps1 work without a restart.
/// NOTE for Phase 4: a Windows Service running under another account will not see the owner's
/// user variables; it will need machine-level variables or user-secrets for that account.
/// </summary>
public sealed class EnvironmentApiKeySource : IApiKeySource
{
    public string? Get(string variableName)
    {
        var value = Environment.GetEnvironmentVariable(variableName);
        if (string.IsNullOrWhiteSpace(value) && OperatingSystem.IsWindows())
            value = Environment.GetEnvironmentVariable(variableName, EnvironmentVariableTarget.User);
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}

/// <summary>
/// Removes secrets from any text before it is logged, cached or stored.
/// POC lesson: SerpApi's account.json echoes the full key in its BODY, so masking URLs is not enough.
/// </summary>
public sealed partial class SecretMasker
{
    private readonly string[] _secrets;

    public SecretMasker(ProviderOptionsCatalog catalog, IApiKeySource keys)
    {
        _secrets = catalog.All
            .Select(o => o.ApiKeyEnvironmentVariable)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => keys.Get(n!))
            .Where(v => v is { Length: >= 8 })    // ignore tiny values that would mask ordinary text
            .Distinct()
            .ToArray()!;
    }

    public string Mask(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        foreach (var secret in _secrets)
            text = text.Replace(secret, "***", StringComparison.Ordinal);
        // Belt and braces: hide any api_key=/key= query value, even one we do not know about.
        return KeyParameter().Replace(text, "$1***");
    }

    [GeneratedRegex("\\b((?:api_key|apikey|key)=)[^&\\s\"]+", RegexOptions.IgnoreCase)]
    private static partial Regex KeyParameter();
}
