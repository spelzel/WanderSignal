using Dapper;
using WanderSignal.Core.Pipeline;

namespace WanderSignal.Data;

// Dapper: "cn.QueryAsync<T>(sql, params)" runs the SQL and maps columns to properties by name.
// Parameters are passed as an anonymous object (new { ProviderCode = ... }) and become @ProviderCode.

public sealed class ApiProviderRepository(SqlConnectionFactory db) : IApiProviderStore
{
    public async Task<ApiProviderInfo?> GetAsync(string providerCode, CancellationToken ct = default)
    {
        const string sql = """
            SELECT ProviderCode, DisplayName, CostPerRequestUsd, CostBasis,
                   RetentionDays, RetentionRule, RetentionStatus
            FROM   dbo.ApiProvider
            WHERE  ProviderCode = @providerCode;
            """;
        await using var cn = await db.OpenAsync(ct);
        return await cn.QuerySingleOrDefaultAsync<ApiProviderInfo>(
            new CommandDefinition(sql, new { providerCode }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<ApiProviderInfo>> GetAllAsync(CancellationToken ct = default)
    {
        const string sql = """
            SELECT ProviderCode, DisplayName, CostPerRequestUsd, CostBasis,
                   RetentionDays, RetentionRule, RetentionStatus
            FROM   dbo.ApiProvider
            ORDER BY ProviderCode;
            """;
        await using var cn = await db.OpenAsync(ct);
        return (await cn.QueryAsync<ApiProviderInfo>(new CommandDefinition(sql, cancellationToken: ct))).ToList();
    }
}

public sealed class ApiRequestLogRepository(SqlConnectionFactory db) : IApiRequestLogStore
{
    public async Task<long> InsertAsync(ApiRequestLogEntry e, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO dbo.ApiRequestLog
                (ProviderCode, Operation, RequestKey, RequestSummary, Attempt, Outcome, HttpStatus,
                 DurationMs, ResponseBytes, EstimatedCostUsd, IsBillable, ErrorMessage, StartedAtUtc)
            OUTPUT INSERTED.ApiRequestLogId
            VALUES
                (@ProviderCode, @Operation, @RequestKey, @RequestSummary, @Attempt, @Outcome, @HttpStatus,
                 @DurationMs, @ResponseBytes, @EstimatedCostUsd, @IsBillable, @ErrorMessage, @StartedAtUtc);
            """;
        await using var cn = await db.OpenAsync(ct);
        return await cn.ExecuteScalarAsync<long>(new CommandDefinition(sql, new
        {
            e.ProviderCode,
            e.Operation,
            e.RequestKey,
            RequestSummary = Cut(e.RequestSummary, 1000),
            e.Attempt,
            Outcome = e.Outcome.ToString(),
            e.HttpStatus,
            e.DurationMs,
            e.ResponseBytes,
            e.EstimatedCostUsd,
            e.IsBillable,
            ErrorMessage = e.ErrorMessage is null ? null : Cut(e.ErrorMessage, 1000),
            e.StartedAtUtc,
        }, cancellationToken: ct));
    }

    public async Task<ProviderUsage> GetUsageAsync(string providerCode, DateTime nowUtc, CancellationToken ct = default)
    {
        // UTC calendar month and UTC day. Blocked calls and cache hits have cost 0 and IsBillable = 0.
        const string sql = """
            DECLARE @monthStart datetime2(3) = DATEFROMPARTS(YEAR(@nowUtc), MONTH(@nowUtc), 1);
            DECLARE @dayStart   datetime2(3) = CAST(CAST(@nowUtc AS date) AS datetime2(3));

            SELECT
                ProviderSpendThisMonthUsd     = ISNULL((SELECT SUM(EstimatedCostUsd) FROM dbo.ApiRequestLog
                                                        WHERE ProviderCode = @providerCode AND StartedAtUtc >= @monthStart), 0),
                -- Global cap = every external API provider + AI calls.
                AllProvidersSpendThisMonthUsd = ISNULL((SELECT SUM(EstimatedCostUsd) FROM dbo.ApiRequestLog
                                                        WHERE StartedAtUtc >= @monthStart), 0)
                                              + ISNULL((SELECT SUM(EstimatedCostUsd) FROM dbo.AiRequestLog
                                                        WHERE StartedAtUtc >= @monthStart), 0),
                BillableRequestsToday         = (SELECT COUNT(*) FROM dbo.ApiRequestLog
                                                 WHERE ProviderCode = @providerCode AND IsBillable = 1 AND StartedAtUtc >= @dayStart),
                BillableRequestsThisMonth     = (SELECT COUNT(*) FROM dbo.ApiRequestLog
                                                 WHERE ProviderCode = @providerCode AND IsBillable = 1 AND StartedAtUtc >= @monthStart),
                LastRateLimitedAtUtc          = (SELECT MAX(StartedAtUtc) FROM dbo.ApiRequestLog
                                                 WHERE ProviderCode = @providerCode AND Outcome = 'RateLimited');
            """;
        await using var cn = await db.OpenAsync(ct);
        return await cn.QuerySingleAsync<ProviderUsage>(
            new CommandDefinition(sql, new { providerCode, nowUtc }, cancellationToken: ct));
    }

    private static string Cut(string s, int n) => s.Length <= n ? s : s[..n];
}

public sealed class ResponseCacheRepository(SqlConnectionFactory db) : IResponseCacheStore
{
    public async Task<CachedResponse?> TryGetAsync(string providerCode, string requestKey, DateTime nowUtc, CancellationToken ct = default)
    {
        const string sql = """
            SELECT ProviderCode, RequestKey, CAST(HttpStatus AS int) AS HttpStatus, ResponseBody,
                   ApiRequestLogId, CreatedAtUtc, ExpiresAtUtc
            FROM   dbo.ResponseCache
            WHERE  ProviderCode = @providerCode AND RequestKey = @requestKey AND ExpiresAtUtc > @nowUtc;
            """;
        await using var cn = await db.OpenAsync(ct);
        return await cn.QuerySingleOrDefaultAsync<CachedResponse>(
            new CommandDefinition(sql, new { providerCode, requestKey, nowUtc }, cancellationToken: ct));
    }

    public async Task SaveAsync(CachedResponse r, CancellationToken ct = default)
    {
        // Insert or replace (an expired row for the same request may still exist until the purge runs).
        const string sql = """
            UPDATE dbo.ResponseCache
               SET HttpStatus = @HttpStatus, ResponseBody = @ResponseBody, ApiRequestLogId = @ApiRequestLogId,
                   CreatedAtUtc = @CreatedAtUtc, ExpiresAtUtc = @ExpiresAtUtc
             WHERE ProviderCode = @ProviderCode AND RequestKey = @RequestKey;

            IF @@ROWCOUNT = 0
                INSERT INTO dbo.ResponseCache (ProviderCode, RequestKey, HttpStatus, ResponseBody, ApiRequestLogId, CreatedAtUtc, ExpiresAtUtc)
                VALUES (@ProviderCode, @RequestKey, @HttpStatus, @ResponseBody, @ApiRequestLogId, @CreatedAtUtc, @ExpiresAtUtc);
            """;
        await using var cn = await db.OpenAsync(ct);
        await cn.ExecuteAsync(new CommandDefinition(sql, r, cancellationToken: ct));
    }
}
