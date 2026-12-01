using Dapper;
using WanderSignal.Core.Pipeline;

namespace WanderSignal.Data;

/// <summary>dbo.AiRequestLog: one row per AI call (including blocked ones), with token counts and estimated cost.</summary>
public sealed class AiRequestLogRepository(SqlConnectionFactory db) : IAiRequestLogStore
{
    public async Task<long> InsertAsync(AiRequestLogEntry e, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO dbo.AiRequestLog
                (Model, Purpose, PromptVersion, Outcome, InputTokens, OutputTokens, CacheReadTokens, CacheWriteTokens,
                 EstimatedCostUsd, DurationMs, ErrorMessage, StartedAtUtc)
            OUTPUT INSERTED.AiRequestLogId
            VALUES
                (@Model, @Purpose, @PromptVersion, @Outcome, @InputTokens, @OutputTokens, @CacheReadTokens, @CacheWriteTokens,
                 @EstimatedCostUsd, @DurationMs, @ErrorMessage, @StartedAtUtc);
            """;
        await using var cn = await db.OpenAsync(ct);
        return await cn.ExecuteScalarAsync<long>(new CommandDefinition(sql, new
        {
            Model = Cut(e.Model, 60),
            Purpose = Cut(e.Purpose, 50),
            PromptVersion = e.PromptVersion is null ? null : Cut(e.PromptVersion, 20),
            Outcome = e.Outcome.ToString(),
            e.InputTokens,
            e.OutputTokens,
            e.CacheReadTokens,
            e.CacheWriteTokens,
            e.EstimatedCostUsd,
            e.DurationMs,
            ErrorMessage = e.ErrorMessage is null ? null : Cut(e.ErrorMessage, 1000),
            e.StartedAtUtc,
        }, cancellationToken: ct));
    }

    public async Task<AiUsage> GetUsageAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        // UTC calendar month, same as the provider caps.
        const string sql = """
            DECLARE @monthStart datetime2(3) = DATEFROMPARTS(YEAR(@nowUtc), MONTH(@nowUtc), 1);

            DECLARE @ai  decimal(12,5) = ISNULL((SELECT SUM(EstimatedCostUsd) FROM dbo.AiRequestLog  WHERE StartedAtUtc >= @monthStart), 0);
            DECLARE @api decimal(12,5) = ISNULL((SELECT SUM(EstimatedCostUsd) FROM dbo.ApiRequestLog WHERE StartedAtUtc >= @monthStart), 0);

            SELECT AiSpendThisMonthUsd = @ai, TotalSpendThisMonthUsd = @ai + @api;
            """;
        await using var cn = await db.OpenAsync(ct);
        return await cn.QuerySingleAsync<AiUsage>(new CommandDefinition(sql, new { nowUtc }, cancellationToken: ct));
    }

    private static string Cut(string s, int n) => s.Length <= n ? s : s[..n];
}
