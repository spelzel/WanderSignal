using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using WanderSignal.Data;
using WanderSignal.Providers.Pipeline;

namespace WanderSignal.Web.Pages;

/// <summary>
/// Month-to-date API usage and estimated cost per provider, against the configured caps.
/// Code-behind for Usage.cshtml (like a Web Forms .aspx.vb, but OnGetAsync replaces Page_Load).
/// </summary>
public class UsageModel(UsageReportRepository report, ProviderOptionsCatalog providers, IOptions<BudgetOptions> budget)
    : PageModel
{
    public IReadOnlyList<UsageReportRepository.ProviderSpendRow> Spend { get; private set; } = [];
    public IReadOnlyList<UsageReportRepository.RecentCallRow> RecentCalls { get; private set; } = [];
    public BudgetOptions Budget => budget.Value;
    public decimal TotalSpendUsd => Spend.Sum(s => s.EstimatedCostUsd);

    public ProviderOptions? OptionsFor(string providerCode)
    {
        try { return providers.Get(providerCode); }
        catch (InvalidOperationException) { return null; }
    }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Spend = await report.GetSpendThisMonthAsync(ct);
        RecentCalls = await report.GetRecentCallsAsync(25, ct);
    }
}
