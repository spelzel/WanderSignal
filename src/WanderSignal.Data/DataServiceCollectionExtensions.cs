using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WanderSignal.Core.Pipeline;

namespace WanderSignal.Data;

public static class DataServiceCollectionExtensions
{
    public const string ConnectionStringName = "WanderSignal";

    /// <summary>Registers the SQL Server repositories. Call from Program.cs: builder.Services.AddWanderSignalData(builder.Configuration);</summary>
    public static IServiceCollection AddWanderSignalData(this IServiceCollection services, IConfiguration config)
    {
        var cs = config.GetConnectionString(ConnectionStringName)
                 ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is missing (ConnectionStrings:{ConnectionStringName}).");

        DapperTypeHandlers.Register();

        services.AddSingleton(new SqlConnectionFactory(cs));
        services.AddSingleton<ApiProviderRepository>();
        services.AddSingleton<IApiProviderStore>(sp => sp.GetRequiredService<ApiProviderRepository>());
        services.AddSingleton<IApiRequestLogStore, ApiRequestLogRepository>();
        services.AddSingleton<IResponseCacheStore, ResponseCacheRepository>();
        services.AddSingleton<IAiRequestLogStore, AiRequestLogRepository>();
        services.AddSingleton<ObservationRepository>();
        services.AddSingleton<RetentionPurge>();
        services.AddSingleton<UsageReportRepository>();
        return services;
    }

    /// <summary>For tests that create repositories without dependency injection.</summary>
    public static void RegisterTypeHandlersForTests() => DapperTypeHandlers.Register();
}

/// <summary>Lets Dapper read SQL 'date' columns into DateOnly properties.</summary>
internal static class DapperTypeHandlers
{
    private static int _registered;

    public static void Register()
    {
        if (Interlocked.Exchange(ref _registered, 1) == 1) return;
        SqlMapper.AddTypeHandler(new DateOnlyHandler());
    }

    private sealed class DateOnlyHandler : SqlMapper.TypeHandler<DateOnly>
    {
        public override DateOnly Parse(object value) => DateOnly.FromDateTime((DateTime)value);
        public override void SetValue(System.Data.IDbDataParameter parameter, DateOnly value)
        {
            parameter.DbType = System.Data.DbType.Date;
            parameter.Value = value.ToDateTime(TimeOnly.MinValue);
        }
    }
}
