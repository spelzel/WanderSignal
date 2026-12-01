using Dapper;
using Microsoft.Extensions.Logging;

namespace WanderSignal.Data;

/// <summary>
/// Deletes stored provider data older than each provider's ApiProvider.RetentionDays, and
/// expired ResponseCache rows. Providers with RetentionDays = NULL (no known limit) are not purged.
/// Run nightly by the Worker. The ApiRequestLog (our own call log) is kept.
/// </summary>
public sealed class RetentionPurge(SqlConnectionFactory db, ILogger<RetentionPurge> logger)
{
    public sealed record PurgeResult(int CacheRows, int FareRows, int FlightOfferRows, int InsightRows, int LodgingRows);

    public async Task<PurgeResult> RunAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        // Each DELETE joins to ApiProvider so the rule lives in one place (the RetentionDays column).
        const string sql = """
            SET NOCOUNT ON;
            DECLARE @cache int, @fare int, @offer int, @insight int, @lodging int;

            DELETE FROM dbo.ResponseCache WHERE ExpiresAtUtc <= @nowUtc;
            SET @cache = @@ROWCOUNT;

            DELETE o FROM dbo.FareObservation o
            JOIN dbo.ApiProvider p ON p.ProviderCode = o.ProviderCode
            WHERE p.RetentionDays IS NOT NULL AND o.ObservedAtUtc < DATEADD(day, -p.RetentionDays, @nowUtc);
            SET @fare = @@ROWCOUNT;

            DELETE o FROM dbo.FlightOfferObservation o
            JOIN dbo.ApiProvider p ON p.ProviderCode = o.ProviderCode
            WHERE p.RetentionDays IS NOT NULL AND o.ObservedAtUtc < DATEADD(day, -p.RetentionDays, @nowUtc);
            SET @offer = @@ROWCOUNT;

            DELETE o FROM dbo.FlightPriceInsight o
            JOIN dbo.ApiProvider p ON p.ProviderCode = o.ProviderCode
            WHERE p.RetentionDays IS NOT NULL AND o.ObservedAtUtc < DATEADD(day, -p.RetentionDays, @nowUtc);
            SET @insight = @@ROWCOUNT;

            DELETE o FROM dbo.LodgingObservation o
            JOIN dbo.ApiProvider p ON p.ProviderCode = o.ProviderCode
            WHERE p.RetentionDays IS NOT NULL AND o.ObservedAtUtc < DATEADD(day, -p.RetentionDays, @nowUtc);
            SET @lodging = @@ROWCOUNT;

            SELECT @cache AS CacheRows, @fare AS FareRows, @offer AS FlightOfferRows, @insight AS InsightRows, @lodging AS LodgingRows;
            """;
        await using var cn = await db.OpenAsync(ct);
        var result = await cn.QuerySingleAsync<PurgeResult>(new CommandDefinition(sql, new { nowUtc }, cancellationToken: ct));
        logger.LogInformation(
            "Retention purge: {Cache} cache, {Fare} fare, {Offer} flight offer, {Insight} price insight, {Lodging} lodging rows deleted.",
            result.CacheRows, result.FareRows, result.FlightOfferRows, result.InsightRows, result.LodgingRows);
        return result;
    }
}
