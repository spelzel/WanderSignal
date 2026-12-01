using Dapper;

namespace WanderSignal.Data;

/// <summary>Read-only figures for the Usage page.</summary>
public sealed class UsageReportRepository(SqlConnectionFactory db)
{
    public sealed record ProviderSpendRow(
        string ProviderCode, string DisplayName, int LoggedAttempts, int BillableRequests, int CacheHits,
        int BlockedCalls, int FailedAttempts, decimal EstimatedCostUsd,
        decimal CostPerRequestUsd, string CostBasis, int? RetentionDays, string RetentionRule, string RetentionStatus);

    public sealed record RecentCallRow(
        long ApiRequestLogId, string ProviderCode, string Operation, string Outcome, int? HttpStatus,
        int Attempt, int? DurationMs, decimal EstimatedCostUsd, string? ErrorMessage, DateTime StartedAtUtc);

    public async Task<IReadOnlyList<ProviderSpendRow>> GetSpendThisMonthAsync(CancellationToken ct = default)
    {
        const string sql = """
            SELECT  s.ProviderCode, s.DisplayName, s.LoggedAttempts, s.BillableRequests, s.CacheHits,
                    s.BlockedCalls, s.FailedAttempts, CAST(s.EstimatedCostUsd AS decimal(10,5)) AS EstimatedCostUsd,
                    p.CostPerRequestUsd, p.CostBasis, p.RetentionDays, p.RetentionRule, p.RetentionStatus
            FROM    dbo.vw_ProviderSpendThisMonth s
            JOIN    dbo.ApiProvider p ON p.ProviderCode = s.ProviderCode
            ORDER BY s.ProviderCode;
            """;
        await using var cn = await db.OpenAsync(ct);
        return (await cn.QueryAsync<ProviderSpendRow>(new CommandDefinition(sql, cancellationToken: ct))).ToList();
    }

    public async Task<IReadOnlyList<RecentCallRow>> GetRecentCallsAsync(int top, CancellationToken ct = default)
    {
        const string sql = """
            SELECT TOP (@top)
                   ApiRequestLogId, ProviderCode, Operation, Outcome, CAST(HttpStatus AS int) AS HttpStatus,
                   CAST(Attempt AS int) AS Attempt, DurationMs, EstimatedCostUsd, ErrorMessage, StartedAtUtc
            FROM   dbo.ApiRequestLog
            ORDER BY ApiRequestLogId DESC;
            """;
        await using var cn = await db.OpenAsync(ct);
        return (await cn.QueryAsync<RecentCallRow>(new CommandDefinition(sql, new { top }, cancellationToken: ct))).ToList();
    }
}
