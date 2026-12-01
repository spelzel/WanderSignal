using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using WanderSignal.Core.Models;
using WanderSignal.Core.Pipeline;

namespace WanderSignal.Data.Tests;

/// <summary>
/// Runs only when WS_TEST_SQL is set to a connection string whose database name ends in "_Test",
/// e.g. Server=localhost;Database=WanderSignal_Test;Integrated Security=True;TrustServerCertificate=True
/// Otherwise these tests show as SKIPPED. The test database is dropped and rebuilt from
/// db/migrations at the start of each run, so it also proves the migration scripts work.
/// </summary>
public sealed class SqlFactAttribute : FactAttribute
{
    public SqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(TestDatabase.EnvVar)))
            Skip = $"Set {TestDatabase.EnvVar} to a *_Test database connection string to run SQL Server tests.";
    }
}

public sealed class TestDatabase
{
    public const string EnvVar = "WS_TEST_SQL";
    public SqlConnectionFactory Db { get; }

    public TestDatabase()
    {
        var cs = Environment.GetEnvironmentVariable(EnvVar);
        if (string.IsNullOrWhiteSpace(cs)) { Db = new SqlConnectionFactory(""); return; }

        var builder = new SqlConnectionStringBuilder(cs);
        if (!builder.InitialCatalog.EndsWith("_Test", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"{EnvVar} must point to a database whose name ends in _Test (it is dropped and recreated).");

        // Drop the test database (only ever a *_Test database), then rebuild it from the migration scripts.
        var master = new SqlConnectionStringBuilder(cs) { InitialCatalog = "master" }.ConnectionString;
        using (var cn = new SqlConnection(master))
        {
            cn.Execute($"""
                IF DB_ID(N'{builder.InitialCatalog}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{builder.InitialCatalog}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{builder.InitialCatalog}];
                END
                """);
        }
        DatabaseMigrator.Migrate(cs, NullLogger.Instance);
        DataServiceCollectionExtensions.RegisterTypeHandlersForTests();
        Db = new SqlConnectionFactory(cs);
    }
}

public class SqlServerTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private readonly SqlConnectionFactory _db = database.Db;
    private static readonly DateTime Now = new(2030, 1, 15, 12, 0, 0, DateTimeKind.Utc);

    private async Task<long> LogAsync(string provider, ApiCallOutcome outcome, decimal cost, bool billable, DateTime when) =>
        await new ApiRequestLogRepository(_db).InsertAsync(new ApiRequestLogEntry(provider, "test", new string('A', 64),
            "GET https://test.invalid/search?q=x", 1, outcome, outcome == ApiCallOutcome.RateLimited ? 429 : 200,
            100, 10, cost, billable, null, when));

    [SqlFact]
    public async Task Seeded_providers_map_with_retention_rules()
    {
        var search = await new ApiProviderRepository(_db).GetAsync("searchapi");

        Assert.NotNull(search);
        Assert.Equal(0.004m, search!.CostPerRequestUsd);
        Assert.Equal(31, search.RetentionDays);
        Assert.Equal("Provisional", search.RetentionStatus);
        Assert.Null((await new ApiProviderRepository(_db).GetAsync("serpapi"))!.RetentionDays);
    }

    [SqlFact]
    public async Task Usage_sums_this_month_only_and_finds_last_429()
    {
        var repo = new ApiRequestLogRepository(_db);
        await LogAsync("ignav", ApiCallOutcome.Success, 0.002m, true, Now.AddMinutes(-1));
        await LogAsync("ignav", ApiCallOutcome.Success, 0.002m, true, Now.AddDays(-20));      // last month
        await LogAsync("ignav", ApiCallOutcome.CacheHit, 0m, false, Now.AddMinutes(-2));
        await LogAsync("ignav", ApiCallOutcome.RateLimited, 0m, false, Now.AddMinutes(-3));

        var u = await repo.GetUsageAsync("ignav", Now);

        Assert.Equal(0.002m, u.ProviderSpendThisMonthUsd);
        Assert.Equal(1, u.BillableRequestsThisMonth);
        Assert.Equal(1, u.BillableRequestsToday);
        Assert.Equal(Now.AddMinutes(-3), u.LastRateLimitedAtUtc);
        Assert.True(u.AllProvidersSpendThisMonthUsd >= 0.002m);
    }

    [SqlFact]
    public async Task Cache_round_trips_replaces_and_expires()
    {
        var cache = new ResponseCacheRepository(_db);
        var key = new string('C', 64);
        await cache.SaveAsync(new CachedResponse("serpapi", key, 200, "{\"v\":1}", null, Now, Now.AddHours(1)));
        await cache.SaveAsync(new CachedResponse("serpapi", key, 200, "{\"v\":2}", null, Now, Now.AddHours(1)));

        var hit = await cache.TryGetAsync("serpapi", key, Now.AddMinutes(30));
        var expired = await cache.TryGetAsync("serpapi", key, Now.AddHours(2));

        Assert.Equal("{\"v\":2}", hit!.ResponseBody);
        Assert.Equal(200, hit.HttpStatus);
        Assert.Null(expired);
    }

    [SqlFact]
    public async Task Observations_save_with_provenance_and_computed_nights()
    {
        var obs = new ObservationRepository(_db);
        long logId = await LogAsync("searchapi", ApiCallOutcome.Success, 0.004m, true, Now);
        var dep = new DateOnly(2031, 2, 1);

        int fares = await obs.SaveFaresAsync(logId,
        [
            new FareObservation("searchapi", FareSourceKind.Calendar, "AAA,BBB", "ZZZ", dep, dep.AddDays(7), 2, 222m, PriceStatus.Indicative, Now),
            new FareObservation("searchapi", FareSourceKind.Calendar, "AAA,BBB", "ZZZ", dep, dep.AddDays(9), 2, 333m, PriceStatus.Indicative, Now),
        ]);
        int offers = await obs.SaveFlightOffersAsync(logId,
        [
            new FlightOffer("searchapi", "AAA,BBB", "BBB", "ZZZ", dep, dep.AddDays(7), 2, 400m, PriceStatus.LiveVerified, Now,
                "Sample Lines", "SL 1 / SL 2", 1, "MMM", true, 900, 1, 2, false),
        ]);
        await obs.SaveFlightPriceInsightAsync(logId,
            new FlightPriceInsight("searchapi", "AAA,BBB", "ZZZ", dep, dep.AddDays(7), 2, 150m, "low", 200m, 300m, Now));
        int lodging = await obs.SaveLodgingAsync(logId,
        [
            new LodgingOffer("searchapi", "TESTPROP1", "Test Hotel One", "hotel", "Testville", dep, dep.AddDays(7), 2,
                700m, 630m, 100m, PriceStatus.LiveVerified, Now) { Rating = 4.2m, ReviewCount = 123, Latitude = 10.5m },
            new LodgingOffer("searchapi", "TESTPROP2", "Test Inn", "hotel", "Testville", dep, dep.AddDays(7), 2,
                null, null, null, PriceStatus.LiveVerified, Now),
        ]);

        Assert.Equal(2, fares);
        Assert.Equal(1, offers);
        Assert.Equal(2, lodging);

        await using var cn = await _db.OpenAsync();
        var nights = (await cn.QueryAsync<int>(
            "SELECT Nights FROM dbo.FareObservation WHERE ApiRequestLogId = @logId ORDER BY Nights", new { logId })).ToList();
        Assert.Equal([7, 9], nights);
        Assert.Equal(1, await cn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.LodgingObservation WHERE ApiRequestLogId = @logId AND TotalPriceUsd IS NULL", new { logId }));
    }

    [SqlFact]
    public async Task Ai_log_counts_toward_ai_and_global_spend()
    {
        // Uses year 2031 so rows from other tests (2030) don't affect the monthly sums.
        var when = new DateTime(2031, 6, 10, 8, 0, 0, DateTimeKind.Utc);
        var ai = new AiRequestLogRepository(_db);
        var api = new ApiRequestLogRepository(_db);

        long id = await ai.InsertAsync(new AiRequestLogEntry("claude-haiku-5-5", "interpret_request", "v1",
            AiCallOutcome.Success, 1000, 200, 0, 0, 0.00020m, 850, null, when));
        await ai.InsertAsync(new AiRequestLogEntry("claude-haiku-5-5", "interpret_request", "v1",
            AiCallOutcome.BlockedBudget, null, null, null, null, 0m, null, "cap", when));
        await api.InsertAsync(new ApiRequestLogEntry("searchapi", "flight_search", new string('a', 64), "GET test", 1,
            ApiCallOutcome.Success, 200, 100, 10, 0.004m, true, null, when));

        Assert.True(id > 0);
        var usage = await ai.GetUsageAsync(when);
        Assert.Equal(0.00020m, usage.AiSpendThisMonthUsd);
        Assert.Equal(0.00420m, usage.TotalSpendThisMonthUsd);

        // The provider gateway's global cap now includes AI spend too.
        var providerUsage = await api.GetUsageAsync("searchapi", when);
        Assert.Equal(0.00420m, providerUsage.AllProvidersSpendThisMonthUsd);
    }

    [SqlFact]
    public async Task Destination_seed_has_the_poc_list()
    {
        await using var cn = await _db.OpenAsync();
        Assert.Equal(20, await cn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.Destination WHERE DestinationCode <> 'TSTCLM'"));
        // Every destination except the drive-only one has a flight airport.
        var noAirport = (await cn.QueryAsync<string>(
            "SELECT DestinationCode FROM dbo.Destination WHERE AirportCode IS NULL")).ToList();
        Assert.Equal(["BIGBEND"], noAirport);
    }

    [SqlFact]
    public async Task Climate_replaces_the_destination_set()
    {
        await using (var cn = await _db.OpenAsync())
        {
            await cn.ExecuteAsync("""
                INSERT INTO dbo.Destination (DestinationCode, Name, CountryCode, AirportCode, Latitude, Longitude)
                VALUES ('TSTCLM', N'Test Climate Town', 'US', 'TST', 10.0, 20.0);
                """);
        }
        var obs = new ObservationRepository(_db);
        ClimateMonthly Month(int m, decimal hi) => new("TSTCLM", m, hi, 50m, 1.2m, 3.5m, 0.04m, 2016, 2025, 10);

        await obs.SaveClimateAsync("openmeteo", null, [Month(1, 60m), Month(2, 62m)], Now);
        await obs.SaveClimateAsync("openmeteo", null, [Month(1, 61m)], Now);

        await using var cn2 = await _db.OpenAsync();
        var rows = (await cn2.QueryAsync<decimal>("SELECT AvgHighF FROM dbo.ClimateMonthly WHERE DestinationCode = 'TSTCLM'")).ToList();
        Assert.Equal([61m], rows);
    }

    [SqlFact]
    public async Task Purge_deletes_only_data_past_the_provider_retention_period()
    {
        var obs = new ObservationRepository(_db);
        var dep = new DateOnly(2031, 5, 1);
        long searchLog = await LogAsync("searchapi", ApiCallOutcome.Success, 0.004m, true, Now);
        long serpLog = await LogAsync("serpapi", ApiCallOutcome.Success, 0m, true, Now);

        // searchapi keeps 31 days (provisional); serpapi has no limit.
        await obs.SaveFaresAsync(searchLog,
        [
            new FareObservation("searchapi", FareSourceKind.Calendar, "AAA", "PRG", dep, dep.AddDays(7), 2, 100m, PriceStatus.Indicative, Now.AddDays(-40)),
            new FareObservation("searchapi", FareSourceKind.Calendar, "AAA", "PRG", dep, dep.AddDays(8), 2, 100m, PriceStatus.Indicative, Now.AddDays(-5)),
        ]);
        await obs.SaveFaresAsync(serpLog,
        [
            new FareObservation("serpapi", FareSourceKind.Explore, "AAA", "PRG", dep, dep.AddDays(7), 2, 100m, PriceStatus.Indicative, Now.AddDays(-400)),
        ]);

        var result = await new RetentionPurge(_db, NullLogger<RetentionPurge>.Instance).RunAsync(Now);

        Assert.True(result.FareRows >= 1);
        await using var cn = await _db.OpenAsync();
        var left = (await cn.QueryAsync<string>(
            "SELECT ProviderCode FROM dbo.FareObservation WHERE DestinationCode = 'PRG' ORDER BY ProviderCode")).ToList();
        Assert.Equal(["searchapi", "serpapi"], left);   // old searchapi row gone; recent one and serpapi kept
    }
}
