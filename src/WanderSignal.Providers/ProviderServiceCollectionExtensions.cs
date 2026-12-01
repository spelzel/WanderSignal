using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using WanderSignal.Core.Providers;
using WanderSignal.Providers.Adapters;
using WanderSignal.Providers.Pipeline;

namespace WanderSignal.Providers;

/// <summary>
/// Registers the provider pipeline and adapters with dependency injection ("DI": the host creates
/// objects and passes them into constructors, instead of code calling New itself).
/// Call from Program.cs: builder.Services.AddWanderSignalProviders(builder.Configuration);
/// The Data project must also be registered (it supplies the log, cache and provider stores).
/// </summary>
public static class ProviderServiceCollectionExtensions
{
    public static IServiceCollection AddWanderSignalProviders(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<BudgetOptions>(config.GetSection(BudgetOptions.SectionName));

        services.AddSingleton(_ =>
        {
            var dict = config.GetSection("Providers").Get<Dictionary<string, ProviderOptions>>()
                       ?? new Dictionary<string, ProviderOptions>();
            return new ProviderOptionsCatalog(dict);
        });

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IApiKeySource, EnvironmentApiKeySource>();
        services.AddSingleton<SecretMasker>();
        services.AddSingleton<ProviderCircuitBreaker>();
        services.AddSingleton<ProviderPacer>();

        // Typed HttpClient: the factory manages connection reuse. Per-provider timeouts are applied
        // by the gateway, so the client itself has no timeout.
        services.AddHttpClient<ProviderGateway>(c => c.Timeout = Timeout.InfiniteTimeSpan);

        services.AddTransient<IFlightCalendarProvider, SearchApiFlightCalendarProvider>();
        services.AddTransient<IFlightSearchProvider, SearchApiFlightSearchProvider>();
        services.AddTransient<ILodgingProvider, SearchApiLodgingProvider>();
        services.AddTransient<ICheapestDatesProvider, IgnavCheapestDatesProvider>();
        services.AddTransient<IDestinationExploreProvider, SerpApiExploreProvider>();
        services.AddTransient<IClimateHistoryProvider, OpenMeteoClimateProvider>();
        return services;
    }
}
