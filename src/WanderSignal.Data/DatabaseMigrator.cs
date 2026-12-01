using DbUp;
using DbUp.Engine.Output;
using Microsoft.Extensions.Logging;

namespace WanderSignal.Data;

/// <summary>
/// Applies the .sql scripts from db/migrations (copied next to the app at build time) in name order.
/// DbUp records each script it has run in dbo.SchemaVersions, so running this again is safe:
/// only new scripts are applied. Creates the database first if it does not exist.
/// </summary>
public static class DatabaseMigrator
{
    public static void Migrate(string connectionString, ILogger logger, string? scriptsFolder = null)
    {
        scriptsFolder ??= Path.Combine(AppContext.BaseDirectory, "migrations");
        if (!Directory.Exists(scriptsFolder))
            throw new DirectoryNotFoundException($"Migration scripts folder not found: {scriptsFolder}");

        EnsureDatabase.For.SqlDatabase(connectionString, new DbUpLogger(logger));

        var upgrader = DeployChanges.To
            .SqlDatabase(connectionString)
            .WithScriptsFromFileSystem(scriptsFolder)
            .WithTransactionPerScript()
            .LogTo(new DbUpLogger(logger))
            .Build();

        var result = upgrader.PerformUpgrade();
        if (!result.Successful)
            throw new InvalidOperationException($"Database migration failed in script '{result.ErrorScript?.Name}'.", result.Error);
    }

    /// <summary>Sends DbUp's progress messages to the normal application log.</summary>
    private sealed class DbUpLogger(ILogger logger) : IUpgradeLog
    {
        public void LogTrace(string format, params object[] args) => logger.LogTrace(format, args);
        public void LogDebug(string format, params object[] args) => logger.LogDebug(format, args);
        public void LogInformation(string format, params object[] args) => logger.LogInformation(format, args);
        public void LogWarning(string format, params object[] args) => logger.LogWarning(format, args);
        public void LogError(string format, params object[] args) => logger.LogError(format, args);
        public void LogError(Exception ex, string format, params object[] args) => logger.LogError(ex, format, args);
    }
}
