using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using WanderSignal.Providers.Pipeline;

namespace WanderSignal.Ai;

public static class AiServiceCollectionExtensions
{
    /// <summary>
    /// Registers ILlmClient. Call after AddWanderSignalData (log store) and AddWanderSignalProviders
    /// (key source, budget options, TimeProvider).
    /// </summary>
    public static IServiceCollection AddWanderSignalAi(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<AiOptions>(config.GetSection(AiOptions.SectionName));
        services.Configure<BudgetOptions>(config.GetSection(BudgetOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IApiKeySource, EnvironmentApiKeySource>();

        services.AddSingleton<IAnthropicSender>(sp => new AnthropicSdkSender(sp.GetRequiredService<IOptions<AiOptions>>().Value));
        services.AddSingleton<ILlmClient, AnthropicLlmClient>();
        return services;
    }
}
