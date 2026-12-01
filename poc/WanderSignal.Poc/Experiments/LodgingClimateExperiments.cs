using System.Globalization;
using WanderSignal.Poc.Infrastructure;
using static WanderSignal.Poc.Destinations;

namespace WanderSignal.Poc.Experiments;

/// <summary>P6 lodging (LiteAPI sandbox + SearchApi Google Hotels) and P7 climate normals (Open-Meteo).</summary>
public sealed class LodgingClimateExperiments(ApiRunner api, string resultsDir)
{
    private const string CheckIn = "2027-01-17";
    private const string CheckOut = "2027-01-24";

    private static readonly (string City, string Country, string Query)[] Places =
    [
        ("Sedona", "US", "Sedona, Arizona"),
        ("Moab", "US", "Moab, Utah"),
        ("Tamarindo", "CR", "Tamarindo, Costa Rica"),
    ];

    private static string Q(IDictionary<string, string> p) =>
        string.Join("&", p.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));

    // ---------- P6 ----------
    public async Task HotelsAsync()
    {
        var output = new List<object>();
        var liteHeaders = new Dictionary<string, string> { ["X-API-Key"] = Keys.Require(Keys.LiteApi) };

        foreach (var (city, country, query) in Places)
        {
            // LiteAPI: static hotel list, then rates for those hotels (sandbox key).
            var list = await api.GetAsync("liteapi", $"hotels-{city}",
                $"https://api.liteapi.travel/v3.0/data/hotels?{Q(new Dictionary<string, string> { ["countryCode"] = country, ["cityName"] = city, ["limit"] = "30" })}",
                liteHeaders);
            var hotels = list.Json.Arr("data");
            var ids = hotels.Select(h => h.Str("id")).Where(id => id != null).Take(30).ToList();
            Console.WriteLine($"    LiteAPI {city}: {hotels.Count} hotels in content list");

            object? liteRates = null;
            if (ids.Count > 0)
            {
                var body = new
                {
                    hotelIds = ids,
                    occupancies = new[] { new { adults = Adults } },
                    currency = "USD",
                    guestNationality = "US",
                    checkin = CheckIn,
                    checkout = CheckOut,
                    timeout = 10,
                    maxRatesPerHotel = 1,
                };
                var r = await api.PostJsonAsync("liteapi", $"rates-{city}", "https://api.liteapi.travel/v3.0/hotels/rates", body, liteHeaders);
                var data = r.Json.Arr("data");
                var totals = data.SelectMany(h => h.Arr("roomTypes"))
                    .Select(rt => rt.Money("offerRetailRate", "amount")).Where(x => x != null).Select(x => x!.Value).ToList();
                var taxFlags = data.SelectMany(h => h.Arr("roomTypes")).SelectMany(rt => rt.Arr("rates"))
                    .SelectMany(rate => rate.At("retailRate").Arr("taxesAndFees"))
                    .Select(t => t.Str("included")).GroupBy(x => x ?? "null").ToDictionary(g => g.Key, g => g.Count());
                Console.WriteLine($"    LiteAPI {city}: {data.Count} hotels priced; total range ${(totals.Count > 0 ? totals.Min() : 0):0}-${(totals.Count > 0 ? totals.Max() : 0):0}; " +
                                  $"sandbox={r.Json.Str("sandbox")}; taxesAndFees.included: {string.Join(", ", taxFlags.Select(kv => $"{kv.Key}={kv.Value}"))}");
                liteRates = new { pricedHotels = data.Count, minTotal = totals.Count > 0 ? totals.Min() : (decimal?)null,
                                  maxTotal = totals.Count > 0 ? totals.Max() : (decimal?)null, sandbox = r.Json.Str("sandbox"), taxFlags };
            }

            // SearchApi Google Hotels: hotels and vacation rentals.
            var google = new List<object>();
            foreach (var type in new[] { "hotel", "vacation_rental" })
            {
                var p = new Dictionary<string, string>
                {
                    ["engine"] = "google_hotels",
                    ["q"] = query,
                    ["check_in_date"] = CheckIn,
                    ["check_out_date"] = CheckOut,
                    ["adults"] = Adults.ToString(),
                    ["property_type"] = type,
                    ["currency"] = "USD",
                    ["api_key"] = Keys.Require(Keys.SearchApi),
                };
                var r = await api.GetAsync("searchapi", $"hotels-{city}-{type}", $"https://www.searchapi.io/api/v1/search?{Q(p)}",
                    costPerSuccess: 0.004m);
                var props = r.Json.Arr("properties").Select(x => new
                {
                    name = x.Str("name"),
                    type = x.Str("type"),
                    nightly = x.Money("price_per_night", "extracted_price") ?? x.Money("price_per_night", "price"),
                    total = x.Money("total_price", "extracted_price") ?? x.Money("total_price", "price"),
                    totalBeforeTax = x.Money("total_price", "extracted_price_before_taxes"),
                    rating = x.Money("rating"),
                    reviews = x.Money("reviews"),
                    hasAmenities = x.Arr("amenities").Count > 0,
                    hasReviewBreakdown = x.At("reviews_breakdown") != null,
                    link = x.Str("link") != null,
                }).ToList();
                var priced = props.Where(x => x.total != null).ToList();
                Console.WriteLine($"    Google Hotels {city} [{type}]: {props.Count} properties, {priced.Count} with total price" +
                                  (priced.Count > 0 ? $" (${priced.Min(x => x.total):0}-${priced.Max(x => x.total):0})" : "") +
                                  $"; with rating {props.Count(x => x.rating != null)}; with review breakdown {props.Count(x => x.hasReviewBreakdown)}");
                google.Add(new { type, count = props.Count, sample = props.Take(8) });
            }
            output.Add(new { city, liteHotelsInContent = hotels.Count, liteRates, google });
        }
        Json.Save(Path.Combine(resultsDir, "hotels.json"), output);
    }

    // ---------- P7 ----------
    // Open-Meteo weights calls by size: a request longer than 2 weeks counts as several calls,
    // in proportion (https://open-meteo.com/en/pricing, read 2026-12-01). One 10-year request is
    // therefore ~260 calls (estimate). Free limits: 600/min, 5,000/hour, 10,000/day.
    // 35 s between requests keeps us under ~450/min; the hourly limit may still stop a long run,
    // in which case the 429 breaker stops it and a later rerun resumes where it left off.
    private static readonly TimeSpan OpenMeteoPause = TimeSpan.FromSeconds(35);

    public async Task ClimateAsync()
    {
        // Resume support: keep destinations already in climate.json, fetch only the missing ones.
        var path = Path.Combine(resultsDir, "climate.json");
        var output = new List<object>();
        var done = new HashSet<string>();
        if (File.Exists(path) && System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path)) is System.Text.Json.Nodes.JsonArray existing)
        {
            foreach (var item in existing)
            {
                var code = item.Str("Code");
                if (code != null && done.Add(code)) output.Add(item!.DeepClone());
            }
            Console.WriteLine($"  Resuming: {done.Count} destination(s) already saved.");
        }

        var first = true;
        foreach (var d in All.Where(x => !done.Contains(x.Code)))
        {
            if (!first) await Task.Delay(OpenMeteoPause);
            first = false;

            var p = new Dictionary<string, string>
            {
                ["latitude"] = d.Lat.ToString(CultureInfo.InvariantCulture),
                ["longitude"] = d.Lon.ToString(CultureInfo.InvariantCulture),
                ["start_date"] = "2016-01-01",
                ["end_date"] = "2025-12-31",
                ["daily"] = "temperature_2m_max,temperature_2m_min,precipitation_sum",
                ["temperature_unit"] = "fahrenheit",
                ["precipitation_unit"] = "inch",
                ["timezone"] = "auto",
            };
            var r = await api.GetAsync("openmeteo", $"archive-{d.Code}", $"https://archive-api.open-meteo.com/v1/archive?{Q(p)}");
            if (!r.Ok) continue;

            var times = r.Json.Arr("daily", "time");
            var tmax = r.Json.Arr("daily", "temperature_2m_max");
            var tmin = r.Json.Arr("daily", "temperature_2m_min");
            var prcp = r.Json.Arr("daily", "precipitation_sum");
            var rows = Enumerable.Range(0, times.Count).Select(i => new
            {
                date = DateOnly.Parse(times[i]!.ToString()),
                hi = tmax[i]?.GetValue<double?>(),
                lo = tmin[i]?.GetValue<double?>(),
                pr = prcp[i]?.GetValue<double?>(),
            }).ToList();

            var years = rows.Select(x => x.date.Year).Distinct().Count();
            var months = Enumerable.Range(1, 12).Select(m =>
            {
                var mr = rows.Where(x => x.date.Month == m).ToList();
                return new
                {
                    month = m,
                    avgHighF = Math.Round(mr.Where(x => x.hi != null).Average(x => x.hi!.Value), 1),
                    avgLowF = Math.Round(mr.Where(x => x.lo != null).Average(x => x.lo!.Value), 1),
                    avgPrecipIn = Math.Round(mr.Where(x => x.pr != null).Sum(x => x.pr!.Value) / years, 2),
                    rainyDaysPerMonth = Math.Round(mr.Count(x => x.pr >= 0.04) / (double)years, 1),
                };
            }).ToList();
            var jan = months[0];
            Console.WriteLine($"    {d.Name,-34} Jan avg high {jan.avgHighF,5}F  low {jan.avgLowF,5}F  precip {jan.avgPrecipIn,5}in  rainy days {jan.rainyDaysPerMonth}");
            output.Add(new { d.Code, d.Name, years, months });
            Json.Save(path, output); // save after each one so an interrupted run loses nothing
        }
        Console.WriteLine($"  climate.json now holds {output.Count} of {All.Length} destinations.");
    }
}
