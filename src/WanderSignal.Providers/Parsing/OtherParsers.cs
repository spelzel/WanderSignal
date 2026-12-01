using System.Globalization;
using System.Text.Json.Nodes;
using WanderSignal.Core.Models;
using WanderSignal.Providers.Pipeline;

namespace WanderSignal.Providers.Parsing;

/// <summary>Ignav /fares/cheapest-dates (POC P5 payloads).</summary>
public static class IgnavParser
{
    /// <summary>
    /// "dates": [{ departure_date, return_date, price: { amount, currency, status }, status }].
    /// Ignav labels every price "unverified", so all are Indicative. Ignav's own observed_at is used when present.
    /// </summary>
    public static IReadOnlyList<FareObservation> ParseCheapestDates(
        JsonNode json, string origin, string destination, int adults, DateTime fetchedAtUtc)
    {
        if (json.At("dates") is not JsonArray)
            throw new ProviderParseException("Ignav cheapest-dates response has no 'dates' array.");

        var observed = DateTime.TryParse(json.Str("observed_at"), CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : fetchedAtUtc;

        var list = new List<FareObservation>();
        foreach (var d in json.Arr("dates"))
        {
            var dep = d.Date("departure_date");
            var ret = d.Date("return_date");
            var amount = d.Dec("price", "amount");
            var currency = d.Str("price", "currency");
            if (dep is null || ret is null || amount is null || amount <= 0) continue;
            if (currency is not null && !currency.Equals("USD", StringComparison.OrdinalIgnoreCase)) continue;

            list.Add(new FareObservation(ProviderCodes.Ignav, FareSourceKind.CheapestDates, origin, destination,
                dep.Value, ret.Value, adults, amount.Value, PriceStatus.Indicative, observed));
        }
        return list;
    }
}

/// <summary>SerpApi google_travel_explore (POC P2 payloads).</summary>
public static class SerpApiParser
{
    /// <summary>"destinations": [...]. 35–45% of rows have no flight_price in the POC; those are skipped.</summary>
    public static IReadOnlyList<FareObservation> ParseExplore(
        JsonNode json, string searchedOrigins, int adults, DateTime observedAtUtc)
    {
        if (json.At("destinations") is not JsonArray)
            throw new ProviderParseException("SerpApi explore response has no 'destinations' array.");

        var list = new List<FareObservation>();
        foreach (var d in json.Arr("destinations"))
        {
            var airport = d.Str("destination_airport", "code");
            var start = d.Date("start_date");
            var end = d.Date("end_date");
            var price = d.Dec("flight_price");
            if (airport is null || start is null || end is null || price is null || price <= 0) continue;

            list.Add(new FareObservation(ProviderCodes.SerpApi, FareSourceKind.Explore, searchedOrigins, airport,
                start.Value, end.Value, adults, price.Value, PriceStatus.Indicative, observedAtUtc)
            {
                DestinationName = d.Str("name"),
                CountryName = d.Str("country"),
                Airline = d.Str("airline"),
                Stops = d.Int("number_of_stops"),
            });
        }
        return list;
    }
}

/// <summary>Open-Meteo archive API, daily variables in °F and inches (POC P7 payloads).</summary>
public static class OpenMeteoParser
{
    public static IReadOnlyList<DailyWeather> ParseDaily(JsonNode json)
    {
        var times = json.Arr("daily", "time");
        var highs = json.At("daily", "temperature_2m_max") as JsonArray;
        var lows = json.At("daily", "temperature_2m_min") as JsonArray;
        var precip = json.At("daily", "precipitation_sum") as JsonArray;
        if (times.Count == 0 || highs is null || lows is null || precip is null)
            throw new ProviderParseException("Open-Meteo response is missing daily time/temperature/precipitation arrays.");
        if (json.Str("daily_units", "temperature_2m_max") is { } unit && unit != "°F")
            throw new ProviderParseException($"Open-Meteo returned temperatures in '{unit}', expected °F.");

        var list = new List<DailyWeather>(times.Count);
        for (int i = 0; i < times.Count; i++)
        {
            if (!DateOnly.TryParseExact(times[i].Str(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                continue;
            list.Add(new DailyWeather(date,
                i < highs.Count ? highs[i].Dbl() : null,
                i < lows.Count ? lows[i].Dbl() : null,
                i < precip.Count ? precip[i].Dbl() : null));
        }
        return list;
    }
}
