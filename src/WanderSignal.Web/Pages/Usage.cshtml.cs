using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using WanderSignal.Ai;
using WanderSignal.Core.Pipeline;
using WanderSignal.Data;
using WanderSignal.Providers.Pipeline;

namespace WanderSignal.Web.Pages;

/// <summary>
/// Month-to-date API usage and estimated cost per provider, against the configured caps.
/// Code-behind for Usage.cshtml (like a Web Forms .aspx.vb, but OnGetAsync replaces Page_Load).
/// </summary>
public class UsageModel(UsageReportRepository report, ProviderOptionsCatalog providers, IOptions<BudgetOptions> budget,
    IAiRequestLogStore aiLog, IOptions<AiOptions> ai, TimeProvider time)
    : PageModel
{
    public IReadOnlyList<UsageReportRepository.ProviderSpendRow> Spend { get; private set; } = [];
    public IReadOnlyList<UsageReportRepository.RecentCallRow> RecentCalls { get; private set; } = [];
    public BudgetOptions Budget => budget.Value;
    public AiOptions Ai => ai.Value;
    public AiUsage AiUsage { get; private set; } = new(0m, 0m);

    /// <summary>Everything that counts toward the global cap: providers + AI.</summary>
    public decimal TotalSpendUsd => AiUsage.TotalSpendThisMonthUsd;

    public ProviderOptions? OptionsFor(string providerCode)
    {
        try { return providers.Get(providerCode); }
        catch (InvalidOperationException) { return null; }
    }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Spend = await report.GetSpendThisMonthAsync(ct);
        RecentCalls = await report.GetRecentCallsAsync(25, ct);
        AiUsage = await aiLog.GetUsageAsync(time.GetUtcNow().UtcDateTime, ct);
    }
}
