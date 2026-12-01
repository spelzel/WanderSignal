using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace WanderSignal.Poc.Infrastructure;

/// <summary>
/// Single gateway for every HTTP call in the proof of concept:
///   cap check -> send -> time -> save raw response -> append request log -> update ledger.
/// No automatic retries (a retry could silently spend free allowance).
/// API keys are redacted from anything written to disk.
/// </summary>
public sealed partial class ApiRunner(UsageLedger ledger, string dataDir)
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(90) };
    private readonly string _logPath = Path.Combine(dataDir, "requests.jsonl");

    public UsageLedger Ledger => ledger;

    // Simple circuit breaker: once a provider answers 429 (rate limited), no more calls
    // to it for the rest of this run. Prevents a loop from hammering a throttled API.
    private readonly HashSet<string> _rateLimited = new(StringComparer.OrdinalIgnoreCase);

    public Task<ApiResult> GetAsync(string provider, string label, string url,
        IDictionary<string, string>? headers = null, decimal costPerSuccess = 0m) =>
        SendAsync(provider, label, () => Build(HttpMethod.Get, url, headers, null), url, costPerSuccess);

    public Task<ApiResult> PostJsonAsync(string provider, string label, string url, object body,
        IDictionary<string, string>? headers = null, decimal costPerSuccess = 0m) =>
        SendAsync(provider, label, () => Build(HttpMethod.Post, url, headers, body), url, costPerSuccess);

    private static HttpRequestMessage Build(HttpMethod method, string url, IDictionary<string, string>? headers, object? body)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.UserAgent.ParseAdd("WanderSignal-POC/0.1 (personal research)");
        if (headers != null)
            foreach (var (k, v) in headers) req.Headers.TryAddWithoutValidation(k, v);
        if (body != null)
            req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        return req;
    }

    private async Task<ApiResult> SendAsync(string provider, string label, Func<HttpRequestMessage> factory,
        string url, decimal costPerSuccess)
    {
        if (_rateLimited.Contains(provider))
            throw new RateLimitedException($"{provider}: rate limited (HTTP 429) earlier in this run; stopping. Wait and rerun.");
        ledger.EnsureCanCall(provider);

        var sw = Stopwatch.StartNew();
        int status = 0;
        string text = "";
        string? error = null;
        try
        {
            using var req = factory();
            using var resp = await Http.SendAsync(req);
            status = (int)resp.StatusCode;
            text = await resp.Content.ReadAsStringAsync();
        }
        catch (Exception ex)
        {
            error = ex.GetType().Name + ": " + ex.Message;
        }
        sw.Stop();

        // Mask key values before anything is saved, logged, printed or parsed.
        text = Keys.MaskSecrets(text);
        if (error != null) error = Keys.MaskSecrets(error);

        bool ok = status is >= 200 and < 300;
        if (status == 429) _rateLimited.Add(provider);
        decimal cost = ok ? costPerSuccess : 0m;
        ledger.Record(provider, ok, cost);

        // Save raw response for later analysis (data/ is git-ignored).
        var rawDir = Directory.CreateDirectory(Path.Combine(dataDir, "raw", provider)).FullName;
        var rawFile = Path.Combine(rawDir, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Safe(label)}.json");
        await File.WriteAllTextAsync(rawFile, text);

        var logLine = JsonSerializer.Serialize(new
        {
            utc = DateTime.UtcNow,
            provider,
            label,
            url = Redact(url),
            status,
            ms = sw.ElapsedMilliseconds,
            bytes = text.Length,
            estCostUsd = cost,
            error,
            rawFile = Path.GetRelativePath(dataDir, rawFile),
        });
        await File.AppendAllTextAsync(_logPath, logLine + Environment.NewLine);

        JsonNode? json = null;
        if (text.Length > 0)
        {
            try { json = JsonNode.Parse(text); } catch (JsonException) { /* non-JSON body */ }
        }

        var shortErr = error ?? (ok ? null : Truncate(text, 300));
        Console.WriteLine($"  [{provider}] {label}: HTTP {status} in {sw.ElapsedMilliseconds} ms" +
                          (shortErr != null ? $"  !! {shortErr}" : ""));
        return new ApiResult(ok, status, json, shortErr, sw.ElapsedMilliseconds);
    }

    public static string Redact(string url) => Keys.MaskSecrets(ApiKeyRegex().Replace(url, "$1***"));

    private static string Safe(string s) => InvalidChars().Replace(s, "_");
    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n] + "...";

    [GeneratedRegex("((?:api_key|apikey|key)=)[^&]+", RegexOptions.IgnoreCase)]
    private static partial Regex ApiKeyRegex();

    [GeneratedRegex("[^A-Za-z0-9_.-]")]
    private static partial Regex InvalidChars();
}

public sealed class RateLimitedException(string message) : Exception(message);

public sealed record ApiResult(bool Ok, int Status, JsonNode? Json, string? Error, long Ms);
