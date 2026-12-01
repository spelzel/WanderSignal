// This file is compiled into BOTH WanderSignal.Web and WanderSignal.Worker (linked in each .csproj),
// so both apps start up the same way.
using Microsoft.Extensions.Configuration.Json;
using WanderSignal.Data;

namespace WanderSignal;

internal static class SharedHostSetup
{
    /// <summary>
    /// Loads settings in this order (later wins):
    ///   appsettings.Shared.json → appsettings.json → appsettings.{Environment}.json → user secrets
    ///   → environment variables → command line → appsettings.Local.json (git-ignored personal overrides).
    /// </summary>
    public static void AddSharedSettings(IConfigurationManager config)
    {
        var shared = new JsonConfigurationSource
        {
            Path = Path.Combine(AppContext.BaseDirectory, "appsettings.Shared.json"),
            Optional = false,
            ReloadOnChange = false,
        };
        shared.ResolveFileProvider();
        config.Sources.Insert(0, shared);   // lowest priority: everything else can override it

        config.AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.Local.json"), optional: true, reloadOnChange: false);
    }

    /// <summary>Applies pending db/migrations scripts when Database:MigrateOnStartup is true.</summary>
    public static void MigrateIfConfigured(IServiceProvider services, IConfiguration config)
    {
        if (!config.GetValue("Database:MigrateOnStartup", false)) return;

        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("WanderSignal.Database");
        var cs = config.GetConnectionString(DataServiceCollectionExtensions.ConnectionStringName)!;
        logger.LogInformation("Applying database migrations (Database:MigrateOnStartup = true).");
        DatabaseMigrator.Migrate(cs, logger);
    }
}
