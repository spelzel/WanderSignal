using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using WanderSignal.Core.Providers;
using WanderSignal.Providers.Parsing;
using WanderSignal.Providers.Pipeline;

namespace WanderSignal.Providers.Adapters;

/// <summary>Shared steps for every adapter: send through the gateway, then parse only real data.</summary>
internal static class AdapterHelper
{
    public static async Task<ProviderResult<T>> SendAndParseAsync<T>(
        ProviderGateway gateway, ProviderRequest request, ILogger logger,
        Func<JsonNode, DateTime, IReadOnlyList<T>> parse, CancellationToken ct)
    {
        var response = await gateway.SendAsync(request, ct);

        if (response.Status != ProviderCallStatus.Success)
            return Empty<T>(response, response.Status, response.Message);

        var json = response.ParseJson();
        if (json is null)
            return Empty<T>(response, ProviderCallStatus.Failed, "Response body is not JSON.");

        try
        {
            var items = parse(json, response.ObservedAtUtc);
            return new ProviderResult<T>(ProviderCallStatus.Success, items, response.ApiRequestLogId,
                response.ObservedAtUtc, response.FromCache, null);
        }
        catch (ProviderParseException ex)
        {
            logger.LogError("{Provider} {Operation}: unexpected response shape (log id {LogId}): {Message}",
                request.ProviderCode, request.Operation, response.ApiRequestLogId, ex.Message);
            return Empty<T>(response, ProviderCallStatus.Failed, ex.Message);
        }
    }

    private static ProviderResult<T> Empty<T>(ProviderResponse r, ProviderCallStatus status, string? message) =>
        new(status, [], r.ApiRequestLogId, r.ObservedAtUtc, r.FromCache, message);

    public static KeyValuePair<string, string> P(string key, string value) => new(key, value);
}
