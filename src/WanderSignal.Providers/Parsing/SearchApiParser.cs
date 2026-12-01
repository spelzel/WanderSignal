using System.Globalization;
using System.Text.Json.Nodes;
using WanderSignal.Core.Models;
using WanderSignal.Core.Providers;
using WanderSignal.Providers.Pipeline;

namespace WanderSignal.Providers.Parsing;

/// <summary>
/// Maps SearchApi.io responses to Core models. Field names come from real POC payloads
/// (poc/data/raw/searchapi, 2026-12-01).
/// </summary>
public static class SearchApiParser
{
    private const string Code = ProviderCodes.SearchApi;

    /// <summary>google_flights_calendar: "calendar": [{ "departure", "return", "price" }]. Cells without a price are skipped.</summary>
    public static IReadOnlyList<FareObservation> ParseCalendar(
        JsonNode json, string searchedOrigins, string destination, int adults, DateTime observedAtUtc)
    {
        if (json.At("calendar") is not JsonArray)
            throw new ProviderParseException("SearchApi calendar response has no 'calendar' array.");

        var list = new List<FareObservation>();
        foreach (var cell in json.Arr("calendar"))
        {
            var dep = cell.Date("departure");
            var ret = cell.Date("return");
            var price = cell.Dec("price");
            if (dep is null || ret is null || price is null || price <= 0) continue;
            list.Add(new FareObservation(Code, FareSourceKind.Calendar, searchedOrigins, destination,
                dep.Value, ret.Value, adults, price.Value, PriceStatus.Indicative, observedAtUtc));
        }
        return list;
    }

    /// <summary>google_flights: best_flights + other_flights (outbound legs only) and price_insights.</summary>
    public static FlightSearchResult ParseFlights(
        JsonNode json, string searchedOrigins, string destination, DateOnly depart, DateOnly ret,
        int adults, DateTime observedAtUtc)
    {
        if (json.At("best_flights") is null && json.At("other_flights") is null)
            throw new ProviderParseException("SearchApi flights response has neither 'best_flights' nor 'other_flights'.");

        var offers = new List<FlightOffer>();
        foreach (var (group, isBest) in new[] { ("best_flights", true), ("other_flights", false) })
        {
            foreach (var option in json.Arr(group))
            {
                var price = option.Dec("price");
                var legs = option.Arr("flights");
                if (price is null || legs.Count == 0) continue;   // unpriced options are not stored

                var layovers = option.Arr("layovers");
                offers.Add(new FlightOffer(
                    ProviderCode: Code,
                    SearchedOrigins: searchedOrigins,
                    OriginAirport: legs[0].Str("departure_airport", "id") ?? "",
                    DestinationAirport: legs[^1].Str("arrival_airport", "id") ?? destination,
                    DepartDate: depart,
                    ReturnDate: ret,
                    Adults: adults,
                    TotalPriceUsd: price.Value,
                    PriceStatus: PriceStatus.LiveVerified,
                    ObservedAtUtc: observedAtUtc,
                    Airlines: string.Join("/", legs.Select(l => l.Str("airline")).Where(a => a is not null).Distinct()),
                    FlightNumbers: string.Join(" / ", legs.Select(l => l.Str("flight_number")).Where(n => n is not null)),
                    Stops: legs.Count - 1,
                    LayoverAirports: layovers.Count == 0 ? null
                        : string.Join("/", layovers.Select(l => l.Str("id")).Where(i => i is not null)),
                    HasOvernightLayover: layovers.Any(l => l.Bool("is_overnight") == true),
                    TotalDurationMinutes: option.Int("total_duration"),
                    CarryOnBagsIncluded: option.Int("baggage", "carry_on_bags_included"),
                    CheckedBagsIncluded: option.Int("baggage", "checked_bags_included"),
                    IsBestFlight: isBest));
            }
        }

        FlightPriceInsight? insight = null;
        if (json.At("price_insights") is JsonObject pi)
        {
            insight = new FlightPriceInsight(Code, searchedOrigins, destination, depart, ret, adults,
                LowestPriceUsd: pi.Dec("lowest_price"),
                PriceLevel: pi.Str("price_level"),
                TypicalLowUsd: pi.Dec("typical_price_range", "low_price"),
                TypicalHighUsd: pi.Dec("typical_price_range", "high_price"),
                ObservedAtUtc: observedAtUtc);
        }
        return new FlightSearchResult(offers, insight);
    }

    /// <summary>google_hotels: "properties": [...]. Properties without a property_token or name are skipped.</summary>
    public static IReadOnlyList<LodgingOffer> ParseHotels(
        JsonNode json, string query, DateOnly checkIn, DateOnly checkOut, int adults, DateTime observedAtUtc)
    {
        if (json.At("properties") is not JsonArray)
            throw new ProviderParseException("SearchApi hotels response has no 'properties' array.");

        var list = new List<LodgingOffer>();
        foreach (var p in json.Arr("properties"))
        {
            var key = p.Str("property_token");
            var name = p.Str("name");
            if (key is null || name is null) continue;

            list.Add(new LodgingOffer(
                ProviderCode: Code,
                PropertyKey: key,
                Name: name,
                PropertyType: p.Str("type") ?? "unknown",
                SearchQuery: query,
                CheckInDate: checkIn,
                CheckOutDate: checkOut,
                Adults: adults,
                TotalPriceUsd: p.Dec("total_price", "extracted_price"),
                TotalBeforeTaxesUsd: p.Dec("total_price", "extracted_price_before_taxes"),
                PricePerNightUsd: p.Dec("price_per_night", "extracted_price"),
                PriceStatus: PriceStatus.LiveVerified,
                ObservedAtUtc: observedAtUtc)
            {
                City = p.Str("city"),
                CountryCode = p.Str("country"),
                Latitude = p.Dec("gps_coordinates", "latitude"),
                Longitude = p.Dec("gps_coordinates", "longitude"),
                HotelClass = p.Int("extracted_hotel_class"),
                Rating = p.Dec("rating"),
                ReviewCount = p.Int("reviews"),
            });
        }
        return list;
    }

    internal static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
