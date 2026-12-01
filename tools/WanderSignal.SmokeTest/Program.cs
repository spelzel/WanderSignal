using WanderSignal;
using WanderSignal.Core.Models;
using WanderSignal.Core.Providers;
using WanderSignal.Core.Rules;
using WanderSignal.Data;
using WanderSignal.Providers;

// ---------------------------------------------------------------------------------
// Live smoke test: ONE real call per adapter, through the normal ProviderGateway, so the
// calls are logged in ApiRequestLog with cost like any other. FREE allowances only:
//   SearchApi trial (4 searches), SerpApi free plan (1), Ignav free credits (1), Open-Meteo (1).
// The SearchApi calendar call is then repeated to prove the cache answers it (no new call).
// Providers are enabled here in memory only; appsettings.Shared.json keeps them disabled.
// ---------------------------------------------------------------------------------
if (!args.Contains("--confirm"))
{
    Console.WriteLine("This makes about 7 LIVE provider calls (free allowances). Re-run with --confirm.");
    return 1;
}

var builder = Host.CreateApplicationBuilder(args);
SharedHostSetup.AddSharedSettings(builder.Configuration);

// Added last, so it wins over every other settings source. Tight per-day caps for this run.
builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
{
    ["Budget:KillSwitchAllProviders"] = "false",
    ["Providers:SearchApi:Enabled"] = "true",
    ["Providers:SearchApi:MaxRequestsPerDay"] = "5",
    ["Providers:SerpApi:Enabled"] = "true",
    ["Providers:SerpApi:MaxRequestsPerDay"] = "2",
    ["Providers:Ignav:Enabled"] = "true",
    ["Providers:Ignav:MaxRequestsPerDay"] = "2",
    ["Providers:OpenMeteo:Enabled"] = "true",
    ["Providers:OpenMeteo:MaxRequestsPerDay"] = "2",
});

builder.Services.AddWanderSignalData(builder.Configuration);
builder.Services.AddWanderSignalProviders(builder.Configuration);
using var host = builder.Build();
SharedHostSetup.MigrateIfConfigured(host.Services, builder.Configuration);

var sp = host.Services;
var repo = sp.GetRequiredService<ObservationRepository>();
int failures = 0;

// Same route and dates the POC used (Jan 2027, 2 adults), so results can be compared.
string[] origins = ["DFW", "DAL"];
const int adults = 2;
var depart = new DateOnly(2027, 1, 12);
var ret = new DateOnly(2027, 1, 19);

void Report<T>(string name, ProviderResult<T> r, Func<T, string> describe)
{
    Console.WriteLine();
    Console.WriteLine($"== {name}: {r.Status}  items={r.Items.Count}  logId={r.ApiRequestLogId}  cache={r.FromCache}  observed={r.ObservedAtUtc:u}");
    if (r.Message is not null) Console.WriteLine($"   message: {r.Message}");
    foreach (var item in r.Items.Take(3)) Console.WriteLine($"   {describe(item)}");
    if (r.Status is not (ProviderCallStatus.Success or ProviderCallStatus.NoResults)) failures++;
}

// 1. SearchApi flight calendar
var calendarRequest = new FlightCalendarRequest(origins, "LAS",
    depart, depart.AddDays(6), ret, ret.AddDays(6), adults);
var calendar = await sp.GetRequiredService<IFlightCalendarProvider>().GetCalendarAsync(calendarRequest);
Report("SearchApi calendar DFW,DAL-LAS", calendar,
    f => $"{f.DepartDate:yyyy-MM-dd} → {f.ReturnDate:yyyy-MM-dd}  ${f.TotalPriceUsd} total (${f.PerPersonUsd}/person)");
if (calendar.IsSuccess && !calendar.FromCache && calendar.ApiRequestLogId is long calLog)
    Console.WriteLine($"   saved {await repo.SaveFaresAsync(calLog, calendar.Items)} fare rows");

// 1b. Same request again: must come from the cache (no new provider call).
var again = await sp.GetRequiredService<IFlightCalendarProvider>().GetCalendarAsync(calendarRequest);
Report("SearchApi calendar (repeat, expect cache)", again, f => $"{f.DepartDate:yyyy-MM-dd} ${f.TotalPriceUsd}");
if (!again.FromCache) { Console.WriteLine("   EXPECTED A CACHE HIT"); failures++; }

// 2. SearchApi live flight search
var flights = await sp.GetRequiredService<IFlightSearchProvider>()
    .SearchAsync(new FlightSearchRequest(origins, "LAS", depart, ret, adults));
Report("SearchApi flights DFW,DAL-LAS", flights,
    x => $"{x.Offers.Count} offers; cheapest ${x.Offers.MinBy(o => o.TotalPriceUsd)?.TotalPriceUsd} " +
         $"({x.Offers.MinBy(o => o.TotalPriceUsd)?.Airlines} from {x.Offers.MinBy(o => o.TotalPriceUsd)?.OriginAirport}); " +
         $"insight level={x.Insight?.PriceLevel ?? "n/a"}");
if (flights.IsSuccess && !flights.FromCache && flights.ApiRequestLogId is long flLog && flights.Items.Count == 1)
{
    Console.WriteLine($"   saved {await repo.SaveFlightOffersAsync(flLog, flights.Items[0].Offers)} offer rows");
    if (flights.Items[0].Insight is { } insight) await repo.SaveFlightPriceInsightAsync(flLog, insight);
}

// 3. SearchApi hotels and 4. vacation rentals
var lodging = sp.GetRequiredService<ILodgingProvider>();
foreach (var (query, type) in new[] { ("Las Vegas, Nevada", LodgingType.Hotel), ("Sedona, Arizona", LodgingType.VacationRental) })
{
    var r = await lodging.SearchAsync(new LodgingSearchRequest(query, type, depart, ret, adults));
    Report($"SearchApi {type} {query}", r,
        l => $"{l.Name}: ${l.TotalPriceUsd?.ToString() ?? "?"} total, rating {l.Rating?.ToString() ?? "-"}");
    if (r.IsSuccess && !r.FromCache && r.ApiRequestLogId is long lgLog)
        Console.WriteLine($"   saved {await repo.SaveLodgingAsync(lgLog, r.Items)} lodging rows");
}

// 5. Ignav cheapest dates (one origin per call)
var cheapest = await sp.GetRequiredService<ICheapestDatesProvider>()
    .GetCheapestDatesAsync(new CheapestDatesRequest("DFW", "LAS", depart, depart.AddDays(6), 7, adults));
Report("Ignav cheapest dates DFW-LAS", cheapest,
    f => $"{f.DepartDate:yyyy-MM-dd} → {f.ReturnDate:yyyy-MM-dd}  ${f.TotalPriceUsd} total  {f.Airline}");
if (cheapest.IsSuccess && !cheapest.FromCache && cheapest.ApiRequestLogId is long igLog)
    Console.WriteLine($"   saved {await repo.SaveFaresAsync(igLog, cheapest.Items)} fare rows");

// 6. SerpApi Travel Explore (next 6 months, one-week trips)
var explore = await sp.GetRequiredService<IDestinationExploreProvider>()
    .ExploreAsync(new ExploreRequest(origins, 0, ExploreTripLength.OneWeek, adults));
Report("SerpApi explore from DFW,DAL", explore,
    f => $"{f.DestinationName} ({f.DestinationCode}) {f.DepartDate:yyyy-MM-dd} ${f.TotalPriceUsd} total");
if (explore.IsSuccess && !explore.FromCache && explore.ApiRequestLogId is long exLog)
    Console.WriteLine($"   saved {await repo.SaveFaresAsync(exLog, explore.Items)} fare rows");

// 7. Open-Meteo: one year only (~26 counted calls of the free 10,000/day). Averages printed, not saved
//    (ClimateMonthly needs a Destination row; the destination seed is a later Phase 3 step).
var climate = await sp.GetRequiredService<IClimateHistoryProvider>()
    .GetDailyHistoryAsync(new ClimateHistoryRequest("LAS", 36.0840m, -115.1537m, 2025, 2025));
Report("Open-Meteo archive LAS 2025", climate, d => $"{d.Date:yyyy-MM-dd} high {d.HighF}F low {d.LowF}F precip {d.PrecipitationIn}in");
if (climate.IsSuccess)
    foreach (var m in ClimateCalculator.MonthlyAverages("LAS", climate.Items).Where(m => m.Month is 1 or 7))
        Console.WriteLine($"   month {m.Month}: avg high {m.AvgHighF}F, low {m.AvgLowF}F, rainy days {m.AvgRainyDays}");

Console.WriteLine();
Console.WriteLine(failures == 0 ? "SMOKE TEST PASSED" : $"SMOKE TEST: {failures} problem(s)");
return failures == 0 ? 0 : 2;
