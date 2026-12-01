using System.Net;
using WanderSignal.Core.Pipeline;
using WanderSignal.Core.Providers;

namespace WanderSignal.Providers.Tests;

public class ProviderGatewayTests
{
    private const string Ok = """{"calendar":[]}""";

    [Fact]
    public async Task Success_is_logged_once_as_billable_with_cost()
    {
        var h = new GatewayTestHarness();
        h.Http.Enqueue(HttpStatusCode.OK, Ok);

        var r = await h.Build().SendAsync(GatewayTestHarness.Request());

        Assert.Equal(ProviderCallStatus.Success, r.Status);
        var e = Assert.Single(h.Log.Entries);
        Assert.Equal(ApiCallOutcome.Success, e.Outcome);
        Assert.True(e.IsBillable);
        Assert.Equal(0.004m, e.EstimatedCostUsd);
        Assert.Equal(1, e.Attempt);
    }

    [Fact]
    public async Task No_results_body_with_http_200_is_billed_and_reported_as_NoResults()
    {
        var h = new GatewayTestHarness();
        h.Http.Enqueue(HttpStatusCode.OK, """{"error":"Google Hotels didn't return any results."}""");

        var r = await h.Build().SendAsync(GatewayTestHarness.Request());

        Assert.Equal(ProviderCallStatus.NoResults, r.Status);
        Assert.Contains("didn't return any results", r.Message);
        var e = Assert.Single(h.Log.Entries);
        Assert.Equal(ApiCallOutcome.NoResults, e.Outcome);
        Assert.True(e.IsBillable);                                  // POC: no-results searches still count
        Assert.Equal(0.004m, e.EstimatedCostUsd);
    }

    [Fact]
    public async Task Server_error_is_retried_and_each_attempt_logged()
    {
        var h = new GatewayTestHarness();
        h.Http.Enqueue(HttpStatusCode.ServiceUnavailable, "busy");
        h.Http.EnqueueNetworkError();
        h.Http.Enqueue(HttpStatusCode.OK, Ok);

        var r = await h.Build().SendAsync(GatewayTestHarness.Request());

        Assert.Equal(ProviderCallStatus.Success, r.Status);
        Assert.Equal(3, h.Http.RequestedUrls.Count);
        Assert.Equal([ApiCallOutcome.HttpError, ApiCallOutcome.NetworkError, ApiCallOutcome.Success],
                     h.Log.Entries.Select(e => e.Outcome));
        Assert.Equal([1, 2, 3], h.Log.Entries.Select(e => e.Attempt));
        Assert.Equal(0.004m, h.Log.Entries.Sum(e => e.EstimatedCostUsd)); // only the 2xx is billed
    }

    [Fact]
    public async Task Client_error_is_not_retried()
    {
        var h = new GatewayTestHarness();
        h.Http.Enqueue(HttpStatusCode.BadRequest, """{"message":"bad"}""");

        var r = await h.Build().SendAsync(GatewayTestHarness.Request());

        Assert.Equal(ProviderCallStatus.Failed, r.Status);
        Assert.Single(h.Http.RequestedUrls);
        Assert.False(Assert.Single(h.Log.Entries).IsBillable);
    }

    [Fact]
    public async Task Rate_limit_is_not_retried_and_pauses_the_provider_until_cooldown_ends()
    {
        var h = new GatewayTestHarness();
        h.Http.Enqueue(HttpStatusCode.TooManyRequests, "slow down");
        var gw = h.Build();

        var first = await gw.SendAsync(GatewayTestHarness.Request("a"));
        var second = await gw.SendAsync(GatewayTestHarness.Request("b"));

        Assert.Equal(ProviderCallStatus.Failed, first.Status);
        Assert.Equal(ProviderCallStatus.CircuitOpen, second.Status);
        Assert.Single(h.Http.RequestedUrls);                        // the second call never went out
        Assert.Equal(ApiCallOutcome.BlockedCircuit, h.Log.Entries[^1].Outcome);

        h.Time.Advance(TimeSpan.FromMinutes(31));
        h.Http.Enqueue(HttpStatusCode.OK, Ok);
        var third = await gw.SendAsync(GatewayTestHarness.Request("c"));
        Assert.Equal(ProviderCallStatus.Success, third.Status);
    }

    [Fact]
    public async Task Rate_limit_seen_by_another_process_pauses_this_one()
    {
        var h = new GatewayTestHarness();
        // A 429 logged 5 minutes ago by "another process" (it is only in the shared log, not in this breaker).
        h.Log.Entries.Add(new ApiRequestLogEntry(GatewayTestHarness.Provider, "x", "k", "s", 1, ApiCallOutcome.RateLimited,
            429, 10, 0, 0m, false, null, h.Time.GetUtcNow().UtcDateTime.AddMinutes(-5)));

        var r = await h.Build().SendAsync(GatewayTestHarness.Request());

        Assert.Equal(ProviderCallStatus.CircuitOpen, r.Status);
        Assert.Empty(h.Http.RequestedUrls);
    }

    [Fact]
    public async Task Repeated_failures_open_the_circuit()
    {
        var h = new GatewayTestHarness();
        h.Options.MaxRetries = 0;
        h.Options.FailuresBeforeCircuitOpens = 2;
        h.Http.Enqueue(HttpStatusCode.InternalServerError, "x");
        h.Http.Enqueue(HttpStatusCode.InternalServerError, "x");
        var gw = h.Build();

        await gw.SendAsync(GatewayTestHarness.Request("a"));
        await gw.SendAsync(GatewayTestHarness.Request("b"));
        var third = await gw.SendAsync(GatewayTestHarness.Request("c"));

        Assert.Equal(ProviderCallStatus.CircuitOpen, third.Status);
        Assert.Equal(2, h.Http.RequestedUrls.Count);
    }

    [Fact]
    public async Task Timeout_is_classified_and_retried()
    {
        var h = new GatewayTestHarness();
        h.Options.TimeoutSeconds = 1;
        h.Options.MaxRetries = 1;
        h.Http.EnqueueHang();
        h.Http.Enqueue(HttpStatusCode.OK, Ok);

        var r = await h.Build().SendAsync(GatewayTestHarness.Request());

        Assert.Equal(ProviderCallStatus.Success, r.Status);
        Assert.Equal(ApiCallOutcome.Timeout, h.Log.Entries[0].Outcome);
    }

    [Fact]
    public async Task Provider_cap_blocks_the_call_before_it_is_sent()
    {
        var h = new GatewayTestHarness();
        h.Options.MonthlyCapUsd = 0.004m;
        h.Http.Enqueue(HttpStatusCode.OK, Ok);
        var gw = h.Build();

        var first = await gw.SendAsync(GatewayTestHarness.Request("a"));    // spends exactly the cap
        var second = await gw.SendAsync(GatewayTestHarness.Request("b"));   // would exceed it

        Assert.Equal(ProviderCallStatus.Success, first.Status);
        Assert.Equal(ProviderCallStatus.Blocked, second.Status);
        Assert.Equal(ApiCallOutcome.BlockedBudget, h.Log.Entries[^1].Outcome);
        Assert.Single(h.Http.RequestedUrls);
    }

    [Fact]
    public async Task Global_cap_blocks_when_other_providers_used_the_budget()
    {
        var h = new GatewayTestHarness();
        h.Log.OtherProvidersSpend = 49.999m;

        var r = await h.Build().SendAsync(GatewayTestHarness.Request());

        Assert.Equal(ProviderCallStatus.Blocked, r.Status);
        Assert.Contains("Global monthly cap", r.Message);
        Assert.Empty(h.Http.RequestedUrls);
    }

    [Fact]
    public async Task Monthly_request_cap_blocks_free_tier_overuse()
    {
        var h = new GatewayTestHarness();
        h.CostPerRequest = 0m;                                      // e.g. SerpApi free plan
        h.Options.MaxRequestsPerMonth = 1;
        h.Http.Enqueue(HttpStatusCode.OK, Ok);
        var gw = h.Build();

        await gw.SendAsync(GatewayTestHarness.Request("a"));
        var second = await gw.SendAsync(GatewayTestHarness.Request("b"));

        Assert.Equal(ProviderCallStatus.Blocked, second.Status);
        Assert.Contains("monthly request cap", second.Message);
    }

    [Fact]
    public async Task Kill_switch_and_disabled_provider_make_no_call()
    {
        var h = new GatewayTestHarness();
        h.Budget.KillSwitchAllProviders = true;
        var r1 = await h.Build().SendAsync(GatewayTestHarness.Request());

        h.Budget.KillSwitchAllProviders = false;
        h.Options.Enabled = false;
        var r2 = await h.Build().SendAsync(GatewayTestHarness.Request());

        Assert.Equal(ProviderCallStatus.Blocked, r1.Status);
        Assert.Equal(ProviderCallStatus.Blocked, r2.Status);
        Assert.Empty(h.Http.RequestedUrls);
        Assert.All(h.Log.Entries, e => Assert.Equal(ApiCallOutcome.BlockedDisabled, e.Outcome));
    }

    [Fact]
    public async Task Missing_api_key_blocks_instead_of_throwing()
    {
        var h = new GatewayTestHarness { KeyValue = null };

        var r = await h.Build().SendAsync(GatewayTestHarness.Request());

        Assert.Equal(ProviderCallStatus.Blocked, r.Status);
        Assert.Contains("WS_TEST_KEY", r.Message);
        Assert.Empty(h.Http.RequestedUrls);
    }

    [Fact]
    public async Task Identical_request_inside_cache_window_is_served_from_cache_at_no_cost()
    {
        var h = new GatewayTestHarness();
        h.Options.CacheMinutes = 60;
        h.Http.Enqueue(HttpStatusCode.OK, Ok);
        var gw = h.Build();

        var first = await gw.SendAsync(GatewayTestHarness.Request("same"));
        h.Time.Advance(TimeSpan.FromMinutes(10));
        var second = await gw.SendAsync(GatewayTestHarness.Request("same"));

        Assert.Single(h.Http.RequestedUrls);
        Assert.True(second.FromCache);
        Assert.Equal(first.ObservedAtUtc, second.ObservedAtUtc);    // a cache hit keeps the ORIGINAL fetch time
        Assert.Equal(ApiCallOutcome.CacheHit, h.Log.Entries[^1].Outcome);
        Assert.Equal(0m, h.Log.Entries[^1].EstimatedCostUsd);

        h.Time.Advance(TimeSpan.FromMinutes(51));                   // window expired
        h.Http.Enqueue(HttpStatusCode.OK, Ok);
        var third = await gw.SendAsync(GatewayTestHarness.Request("same"));
        Assert.False(third.FromCache);
        Assert.Equal(2, h.Http.RequestedUrls.Count);
    }

    [Fact]
    public async Task Api_key_is_sent_but_never_logged_or_cached_even_when_the_body_echoes_it()
    {
        var h = new GatewayTestHarness();
        h.Options.CacheMinutes = 60;
        // SerpApi's account.json echoes the key in the body (POC finding).
        h.Http.Enqueue(HttpStatusCode.OK, $$"""{"api_key":"{{GatewayTestHarness.Key}}","plan":"free"}""");

        var r = await h.Build().SendAsync(GatewayTestHarness.Request());

        Assert.Contains("api_key=" + GatewayTestHarness.Key, h.Http.RequestedUrls[0]);  // key was sent
        Assert.DoesNotContain(GatewayTestHarness.Key, r.Body);
        Assert.DoesNotContain(GatewayTestHarness.Key, h.Cache.Items.Values.Single().ResponseBody);
        Assert.All(h.Log.Entries, e =>
        {
            Assert.DoesNotContain(GatewayTestHarness.Key, e.RequestSummary);
            Assert.DoesNotContain(GatewayTestHarness.Key, e.ErrorMessage ?? "");
        });
    }

    [Fact]
    public async Task Same_request_produces_same_key_and_different_query_a_different_key()
    {
        var h = new GatewayTestHarness();
        h.Http.Enqueue(HttpStatusCode.OK, Ok);
        h.Http.Enqueue(HttpStatusCode.OK, Ok);
        h.Http.Enqueue(HttpStatusCode.OK, Ok);
        var gw = h.Build();

        await gw.SendAsync(GatewayTestHarness.Request("a"));
        await gw.SendAsync(GatewayTestHarness.Request("a"));
        await gw.SendAsync(GatewayTestHarness.Request("b"));

        Assert.Equal(h.Log.Entries[0].RequestKey, h.Log.Entries[1].RequestKey);
        Assert.NotEqual(h.Log.Entries[0].RequestKey, h.Log.Entries[2].RequestKey);
        Assert.Equal(64, h.Log.Entries[0].RequestKey.Length);
    }
}
