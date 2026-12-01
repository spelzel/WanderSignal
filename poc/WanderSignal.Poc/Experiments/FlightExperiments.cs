using System.Text.Json.Nodes;
using WanderSignal.Poc.Infrastructure;
using static WanderSignal.Poc.Destinations;

namespace WanderSignal.Poc.Experiments;

/// <summary>
/// P2 explore, P3 calendar, P4 verification, P5 Ignav (see docs/ROADMAP.md).
/// Parameter names follow the providers' docs as read on 2026-12-01.
/// </summary>
public sealed class FlightExperiments(ApiRunner api, string resultsDir)
{
    private const string SerpBase = "https://serpapi.com/search.json";
    private const string SearchApiBase = "https://www.searchapi.io/api/v1/search";
    private const decimal SearchApiCost = 0.004m; // $40 / 10,000 (Developer plan rate, for cost modeling; trial is free)
    private const decimal IgnavCost = 0.002m;     // $2 / 1,000 (first 1,000 free)

    private static string Q(IDictionary<string, string> p) =>
        string.Join("&", p.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));

    // ---------- Account / quota checks ----------
    public async Task AccountAsync()
    {
        Console.WriteLine("SerpApi account (documented as free, not counted against quota):");
        var serp = await api.GetAsync("serpapi", "account",
            $"https://serpapi.com/account.json?api_key={Keys.Require(Keys.SerpApi)}");
        if (serp.Ok)
            Console.WriteLine($"  plan={serp.Json.Str("plan_name")} searches_left={serp.Json.Str("total_searches_left")} " +
                              $"this_month={serp.Json.Str("this_month_usage")}");

        Console.WriteLine("SearchApi account (/me):");
        var sa = await api.GetAsync("searchapi", "me", "https://www.searchapi.io/api/v1/me",
            new Dictionary<string, string> { ["Authorization"] = "Bearer " + Keys.Require(Keys.SearchApi) });
        if (sa.Ok)
            Console.WriteLine($"  remaining_searches={sa.Json.Str("account", "remaining_searches")} " +
                              $"monthly_allowance={sa.Json.Str("account", "monthly_allowance")} " +
                              $"used={sa.Json.Str("account", "current_month_usage")}");
    }

    // ---------- P2: "anywhere" discovery ----------
    public async Task ExploreAsync()
    {
        var serpKey = Keys.Require(Keys.SerpApi);
        var runs = new (string Label, Dictionary<string, string> Extra)[]
        {
            ("anywhere-jan-1wk",   new() { ["month"] = "1", ["travel_duration"] = "2", ["travel_mode"] = "1" }),
            ("anywhere-jan-2wk",   new() { ["month"] = "1", ["travel_duration"] = "3", ["travel_mode"] = "1" }),
            ("europe-6mo-1wk",     new() { ["arrival_area_id"] = "/m/02j9z", ["month"] = "0", ["travel_duration"] = "2", ["travel_mode"] = "1" }),
            ("outdoors-jan-1wk",   new() { ["month"] = "1", ["travel_duration"] = "2", ["interest"] = "/g/11bc58l13w" }),
        };

        var all = new List<object>();
        foreach (var (label, extra) in runs)
        {
            var p = new Dictionary<string, string>
            {
                ["engine"] = "google_travel_explore",
                ["departure_id"] = "DFW,DAL",
                ["adults"] = Adults.ToString(),
                ["currency"] = "USD",
                ["hl"] = "en",
                ["gl"] = "us",
                ["api_key"] = serpKey,
            };
            foreach (var (k, v) in extra) p[k] = v;

            var r = await api.GetAsync("serpapi", "explore-" + label, $"{SerpBase}?{Q(p)}");
            if (!r.Ok) continue;
            var dests = r.Json.Arr("destinations").Select(d => new
            {
                run = label,
                name = d.Str("name"),
                country = d.Str("country"),
                airport = d.Str("destination_airport", "code"),
                price = d.Money("flight_price"),
                start = d.Str("start_date"),
                end = d.Str("end_date"),
                stops = d.Str("number_of_stops"),
                airline = d.Str("airline"),
            }).ToList();
            Console.WriteLine($"    {dests.Count} destinations; cheapest: " +
                string.Join(", ", dests.Where(x => x.price != null).OrderBy(x => x.price).Take(5)
                    .Select(x => $"{x.name} ${x.price:0}")));
            all.AddRange(dests);
        }

        // SearchApi's Travel Explore, single origin, for comparison.
        var sp = new Dictionary<string, string>
        {
            ["engine"] = "google_travel_explore",
            ["departure_id"] = "DFW",
            ["time_period"] = "one_week_trip_in_the_next_six_months",
            ["travel_mode"] = "flights_only",
            ["adults"] = Adults.ToString(),
            ["currency"] = "USD",
            ["api_key"] = Keys.Require(Keys.SearchApi),
        };
        var sr = await api.GetAsync("searchapi", "explore-dfw-6mo-1wk", $"{SearchApiBase}?{Q(sp)}", costPerSuccess: SearchApiCost);
        if (sr.Ok)
        {
            var dests = sr.Json.Arr("destinations").Select(d => new
            {
                run = "searchapi-dfw-6mo-1wk",
                name = d.Str("name"),
                country = d.Str("country"),
                airport = d.Str("flight", "airport_code"),
                price = d.Money("flight", "price"),
                start = d.Str("outbound_date"),
                end = d.Str("return_date"),
                stops = d.Str("flight", "stops"),
                airline = d.Str("flight", "airline_name"),
            }).ToList();
            Console.WriteLine($"    SearchApi: {dests.Count} destinations");
            all.AddRange(dests);
        }

        Json.Save(Path.Combine(resultsDir, "explore.json"), all);
    }

    // ---------- P3: flexible-date calendars ----------
    public async Task CalendarAsync()
    {
        var key = Keys.Require(Keys.SearchApi);
        var results = new List<CalendarRoute>();
        foreach (var dest in Routes)
        {
            var p = new Dictionary<string, string>
            {
                ["engine"] = "google_flights_calendar",
                ["departure_id"] = "DFW,DAL",          // C2: multi-origin in one call (docs: up to 10)
                ["arrival_id"] = dest.Code,
                ["flight_type"] = "round_trip",
                ["outbound_date"] = D(OutboundStart),
                ["outbound_date_start"] = D(OutboundStart),
                ["outbound_date_end"] = D(OutboundEnd),
                ["return_date"] = D(ReturnStart),
                ["return_date_start"] = D(ReturnStart),
                ["return_date_end"] = D(ReturnEnd),
                ["adults"] = Adults.ToString(),
                ["currency"] = "USD",
                ["api_key"] = key,
            };
            var r = await api.GetAsync("searchapi", $"calendar-{dest.Code}", $"{SearchApiBase}?{Q(p)}", costPerSuccess: SearchApiCost);
            if (!r.Ok) { results.Add(new CalendarRoute(dest.Code, false, 0, 0, null, null, null, null, null, null, r.Error)); continue; }

            var cells = r.Json.Arr("calendar").Select(c => new
            {
                dep = c.Str("departure"),
                ret = c.Str("return"),
                price = c.Money("price"),
                none = c.Str("has_no_flights") == "true",
            }).ToList();

            var priced = cells.Where(c => c.price != null && c.dep != null && c.ret != null).ToList();
            var cheapest = priced.OrderBy(c => c.price).FirstOrDefault();
            // Best 7-10 night trip (matches the example traveler request).
            var bestStay = priced
                .Select(c => new { c, nights = DateOnly.Parse(c.ret!).DayNumber - DateOnly.Parse(c.dep!).DayNumber })
                .Where(x => x.nights is >= 7 and <= 10)
                .OrderBy(x => x.c.price).FirstOrDefault();

            results.Add(new CalendarRoute(dest.Code, true, cells.Count, priced.Count,
                cheapest?.price, cheapest?.dep, cheapest?.ret,
                bestStay?.c.price, bestStay?.c.dep, bestStay?.c.ret, null));
            Console.WriteLine($"    {dest.Code}: {priced.Count}/{cells.Count} priced; cheapest ${cheapest?.price:0} " +
                              $"({cheapest?.dep}->{cheapest?.ret}); best 7-10n ${bestStay?.c.price:0} ({bestStay?.c.dep}->{bestStay?.c.ret})");
        }
        Json.Save(Path.Combine(resultsDir, "calendar.json"), results);

        // SerpApi calendar for 2 routes, for cross-provider comparison.
        // Finding 2026-12-01: SerpApi's calendar returns "no results" for departure_id=DFW,DAL
        // (its docs show single airports only), so SearchApi alone is used above for multi-origin.
        await SerpCalendarAsync("DFW,DAL", "CUN", "LAS");
    }

    /// <summary>SerpApi google_flights_calendar, 7-night round trips. One search per destination.</summary>
    public async Task SerpCalendarAsync(string origin, params string[] destinations)
    {
        var serpKey = Keys.Require(Keys.SerpApi);
        var serpCal = new List<object>();
        foreach (var code in destinations)
        {
            var p = new Dictionary<string, string>
            {
                ["engine"] = "google_flights_calendar",
                ["departure_id"] = origin,
                ["arrival_id"] = code,
                ["type"] = "1",
                ["date_range_start"] = D(OutboundStart),
                ["date_range_end"] = D(OutboundEnd),
                ["round_trip_days"] = "7",
                ["adults"] = Adults.ToString(),
                ["currency"] = "USD",
                ["api_key"] = serpKey,
            };
            var r = await api.GetAsync("serpapi", $"calendar-{Safe(origin)}-{code}", $"{SerpBase}?{Q(p)}");
            if (!r.Ok) continue;
            if (r.Json.Str("error") is { } err) Console.WriteLine($"    SerpApi {origin}->{code}: {err}");
            var prices = r.Json.Arr("prices").Select(x => new
            {
                route = code, dep = x.Str("outbound_date"), ret = x.Str("return_date"), price = x.Money("price"),
            }).ToList();
            var min = prices.Where(x => x.price != null).OrderBy(x => x.price).FirstOrDefault();
            Console.WriteLine($"    SerpApi {origin}->{code}: {prices.Count} cells; cheapest 7n ${min?.price:0} ({min?.dep}->{min?.ret})");
            serpCal.AddRange(prices);
        }
        Json.Save(Path.Combine(resultsDir, $"calendar-serpapi-{Safe(origin)}.json"), serpCal);
    }

    private static string Safe(string s) => s.Replace(",", "+");

    // ---------- P4: live verification of calendar results ----------
    public async Task VerifyAsync(int maxRoutes = 8, int serpRoutes = 3)
    {
        var calPath = Path.Combine(resultsDir, "calendar.json");
        if (!File.Exists(calPath)) { Console.WriteLine("Run 'calendar' first."); return; }
        var routes = System.Text.Json.JsonSerializer.Deserialize<List<CalendarRoute>>(File.ReadAllText(calPath))!
            .Where(r => r.BestStayPrice != null).Take(maxRoutes).ToList();

        var key = Keys.Require(Keys.SearchApi);
        var serpKey = Keys.Require(Keys.SerpApi);
        var output = new List<object>();
        int i = 0;
        foreach (var route in routes)
        {
            var p = new Dictionary<string, string>
            {
                ["engine"] = "google_flights",
                ["departure_id"] = "DFW,DAL",
                ["arrival_id"] = route.Code,
                ["flight_type"] = "round_trip",
                ["outbound_date"] = route.BestStayDep!,
                ["return_date"] = route.BestStayRet!,
                ["adults"] = Adults.ToString(),
                ["currency"] = "USD",
                ["api_key"] = key,
            };
            var r = await api.GetAsync("searchapi", $"flights-{route.Code}", $"{SearchApiBase}?{Q(p)}", costPerSuccess: SearchApiCost);
            var sa = r.Ok ? Summarize(r.Json) : null;

            FlightSummary? serp = null;
            if (i++ < serpRoutes)
            {
                var sp = new Dictionary<string, string>
                {
                    ["engine"] = "google_flights",
                    ["departure_id"] = "DFW,DAL",
                    ["arrival_id"] = route.Code,
                    ["type"] = "1",
                    ["outbound_date"] = route.BestStayDep!,
                    ["return_date"] = route.BestStayRet!,
                    ["adults"] = Adults.ToString(),
                    ["currency"] = "USD",
                    ["hl"] = "en",
                    ["gl"] = "us",
                    ["api_key"] = serpKey,
                };
                var s = await api.GetAsync("serpapi", $"flights-{route.Code}", $"{SerpBase}?{Q(sp)}");
                if (s.Ok) serp = Summarize(s.Json);
            }

            var diffPct = sa?.MinPrice is decimal live && route.BestStayPrice is decimal cal && cal > 0
                ? Math.Round((live - cal) / cal * 100m, 1) : (decimal?)null;
            Console.WriteLine($"    {route.Code} {route.BestStayDep}->{route.BestStayRet}: calendar ${route.BestStayPrice:0} | " +
                              $"SearchApi live ${sa?.MinPrice:0} ({diffPct:+0.0;-0.0}%) | SerpApi ${serp?.MinPrice:0} | " +
                              $"Southwest seen: {sa?.HasSouthwest}");
            if (sa != null)
                Console.WriteLine($"        SearchApi origins {string.Join(", ", sa.OptionsByOrigin.Select(kv => $"{kv.Key}={kv.Value}"))}; " +
                                  $"cheapest from {sa.CheapestOrigin} on {sa.CheapestAirline} ({sa.CheapestStops} stop(s))");
            output.Add(new { route.Code, route.BestStayDep, route.BestStayRet, calendarPrice = route.BestStayPrice,
                             searchApi = sa, serpApi = serp, liveVsCalendarPct = diffPct });
        }
        Json.Save(Path.Combine(resultsDir, "verify.json"), output);
    }

    /// <summary>
    /// Per-person vs total: repeat the verified LAS search (2 adults, $76) with 1 adult. 1 SearchApi search.
    /// Same price => prices are per person; about half => prices are totals for all travelers.
    /// </summary>
    public async Task PassengerCheckAsync()
    {
        var p = new Dictionary<string, string>
        {
            ["engine"] = "google_flights",
            ["departure_id"] = "DFW,DAL",
            ["arrival_id"] = "LAS",
            ["flight_type"] = "round_trip",
            ["outbound_date"] = "2027-01-12",
            ["return_date"] = "2027-01-20",
            ["adults"] = "1",
            ["currency"] = "USD",
            ["api_key"] = Keys.Require(Keys.SearchApi),
        };
        var r = await api.GetAsync("searchapi", "flights-LAS-1adult", $"{SearchApiBase}?{Q(p)}", costPerSuccess: SearchApiCost);
        if (!r.Ok) return;
        var s = Summarize(r.Json);
        Console.WriteLine($"    LAS Jan 12-20, 1 adult: cheapest ${s.MinPrice:0} from {s.CheapestOrigin} on {s.CheapestAirline} " +
                          $"(2 adults was $76). Insights lowest ${s.InsightLowest:0}");
        Json.Save(Path.Combine(resultsDir, "passenger-check.json"), s);
    }

    private static FlightSummary Summarize(JsonNode? json)
    {
        var options = json.Arr("best_flights").Concat(json.Arr("other_flights")).ToList();
        var prices = options.Select(o => o.Money("price")).Where(p => p != null).Select(p => p!.Value).ToList();
        var airlines = options.SelectMany(o => o.Arr("flights")).Select(f => f.Str("airline"))
            .Where(a => !string.IsNullOrEmpty(a)).Distinct().OrderBy(a => a).ToList();
        var nonstop = options.Count(o => o.Arr("flights").Count == 1);
        var insights = json.At("price_insights");

        // Departure airport of an option = first leg's departure_airport (id, or code as a fallback).
        static string? Origin(JsonNode? o)
        {
            var leg = o.Arr("flights").FirstOrDefault();
            return leg.Str("departure_airport", "id") ?? leg.Str("departure_airport", "code");
        }
        var byOrigin = options.GroupBy(o => Origin(o) ?? "?").ToDictionary(g => g.Key, g => g.Count());
        var cheapest = options.Where(o => o.Money("price") != null).OrderBy(o => o.Money("price")).FirstOrDefault();

        return new FlightSummary(
            options.Count, prices.Count > 0 ? prices.Min() : null, airlines!,
            airlines.Any(a => a!.Contains("Southwest", StringComparison.OrdinalIgnoreCase)),
            nonstop,
            insights.Str("price_level"),
            insights.Money("lowest_price"),
            options.Any(o => o.Str("departure_token") != null),
            options.Any(o => o.Str("booking_token") != null),
            byOrigin,
            cheapest == null ? null : Origin(cheapest),
            cheapest == null ? null : string.Join("/", cheapest.Arr("flights").Select(f => f.Str("airline")).Distinct()),
            cheapest == null ? null : cheapest.Arr("flights").Count - 1);
    }

    // ---------- P5: Ignav cheapest-dates ----------
    public async Task IgnavAsync()
    {
        var key = Keys.Require(Keys.Ignav);
        var headers = new Dictionary<string, string> { ["X-Api-Key"] = key };
        var codes = new[] { "LAS", "DEN", "PHX", "CUN", "SJD" };
        var output = new List<object>();

        foreach (var origin in Origins)
        foreach (var code in codes)
        {
            var body = new
            {
                origin,
                destination = code,
                departure_date_range = new { start = "2027-01-10", end = "2027-01-23" },
                stay_days = 7,
                adults = Adults,
                market = "US",
            };
            var r = await api.PostJsonAsync("ignav", $"cheapest-{origin}-{code}", "https://ignav.com/api/fares/cheapest-dates",
                body, headers, IgnavCost);
            if (!r.Ok) { output.Add(new { origin, code, error = r.Error }); continue; }
            var dates = r.Json.Arr("dates").Select(d => new
            {
                dep = d.Str("departure_date"), ret = d.Str("return_date"),
                price = d.Money("price", "amount"), priceStatus = d.Str("price", "status"), status = d.Str("status"),
            }).ToList();
            var min = dates.Where(d => d.price != null).OrderBy(d => d.price).FirstOrDefault();
            Console.WriteLine($"    Ignav {origin}->{code}: {dates.Count(d => d.price != null)}/{dates.Count} priced; " +
                              $"cheapest 7n ${min?.price:0} ({min?.dep}) [{min?.priceStatus}] observed {r.Json.Str("observed_at")}");
            output.Add(new { origin, code, observedAt = r.Json.Str("observed_at"), cheapest = min, dates });
        }

        // Round-trip detail for DAL routes to check which airlines (e.g., Southwest) appear.
        foreach (var code in new[] { "LAS", "DEN", "PHX" })
        {
            var body = new { origin = "DAL", destination = code, departure_date = "2027-01-16", return_date = "2027-01-23",
                             adults = Adults, market = "US" };
            var r = await api.PostJsonAsync("ignav", $"roundtrip-DAL-{code}", "https://ignav.com/api/fares/round-trip",
                body, headers, IgnavCost);
            if (!r.Ok) continue;
            var its = r.Json.Arr("itineraries");
            var carriers = its.SelectMany(it => it.Arr("outbound", "segments"))
                .Select(s => s.Str("operating_carrier_name") ?? s.Str("marketing_carrier_code"))
                .Where(x => x != null).Distinct().ToList();
            var min = its.Select(it => it.Money("price", "amount")).Where(p => p != null).Min();
            Console.WriteLine($"    Ignav DAL->{code} RT 01-16/01-23: {its.Count} itineraries, min ${min:0}, carriers: {string.Join(", ", carriers)}");
            output.Add(new { origin = "DAL", code, roundTrip = true, itineraries = its.Count, minPrice = min, carriers });
        }
        Json.Save(Path.Combine(resultsDir, "ignav.json"), output);
    }
}

public sealed record CalendarRoute(string Code, bool Ok, int Cells, int Priced,
    decimal? CheapestPrice, string? CheapestDep, string? CheapestRet,
    decimal? BestStayPrice, string? BestStayDep, string? BestStayRet, string? Error);

public sealed record FlightSummary(int Options, decimal? MinPrice, List<string> Airlines, bool HasSouthwest,
    int NonstopOptions, string? PriceLevel, decimal? InsightLowest, bool HasDepartureToken, bool HasBookingToken,
    // Added for the DFW-vs-DAL question: options per departure airport, and the cheapest option's details.
    Dictionary<string, int> OptionsByOrigin, string? CheapestOrigin, string? CheapestAirline, int? CheapestStops);
