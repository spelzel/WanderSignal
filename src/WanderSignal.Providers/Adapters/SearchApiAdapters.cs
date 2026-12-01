using Microsoft.Extensions.Logging;
using WanderSignal.Core.Models;
using WanderSignal.Core.Providers;
using WanderSignal.Providers.Parsing;
using WanderSignal.Providers.Pipeline;
using static WanderSignal.Providers.Adapters.AdapterHelper;
using static WanderSignal.Providers.Parsing.SearchApiParser;

namespace WanderSignal.Providers.Adapters;

// SearchApi.io: GET {BaseUrl}search?engine=...  (key as api_key query parameter; verified in POC).
// Request parameters below are exactly those used successfully in POC P3/P4/P6 (2026-12-01).

/// <summary>Flight calendar: one call = all origins × 14 departure × 14 return dates (POC P3).</summary>
public sealed class SearchApiFlightCalendarProvider(ProviderGateway gateway, ILogger<SearchApiFlightCalendarProvider> logger)
    : IFlightCalendarProvider
{
    public string ProviderCode => ProviderCodes.SearchApi;

    public Task<ProviderResult<FareObservation>> GetCalendarAsync(FlightCalendarRequest r, CancellationToken ct = default)
    {
        string origins = string.Join(",", r.Origins);
        var request = new ProviderRequest(ProviderCode, "flight_calendar", HttpMethod.Get, "search",
        [
            P("engine", "google_flights_calendar"),
            P("departure_id", origins),
            P("arrival_id", r.Destination),
            P("flight_type", "round_trip"),
            P("outbound_date", D(r.DepartFrom)),
            P("outbound_date_start", D(r.DepartFrom)),
            P("outbound_date_end", D(r.DepartTo)),
            P("return_date", D(r.ReturnFrom)),
            P("return_date_start", D(r.ReturnFrom)),
            P("return_date_end", D(r.ReturnTo)),
            P("adults", r.Adults.ToString()),
            P("currency", "USD"),
        ]);
        return SendAndParseAsync(gateway, request, logger,
            (json, observed) => ParseCalendar(json, origins, r.Destination, r.Adults, observed), ct);
    }
}

/// <summary>Live flight search for exact dates (POC P4). Price = round-trip total for all travelers.</summary>
public sealed class SearchApiFlightSearchProvider(ProviderGateway gateway, ILogger<SearchApiFlightSearchProvider> logger)
    : IFlightSearchProvider
{
    public string ProviderCode => ProviderCodes.SearchApi;

    public Task<ProviderResult<FlightSearchResult>> SearchAsync(FlightSearchRequest r, CancellationToken ct = default)
    {
        string origins = string.Join(",", r.Origins);
        var request = new ProviderRequest(ProviderCode, "flight_search", HttpMethod.Get, "search",
        [
            P("engine", "google_flights"),
            P("departure_id", origins),
            P("arrival_id", r.Destination),
            P("flight_type", "round_trip"),
            P("outbound_date", D(r.DepartDate)),
            P("return_date", D(r.ReturnDate)),
            P("adults", r.Adults.ToString()),
            P("currency", "USD"),
        ]);
        return SendAndParseAsync(gateway, request, logger,
            (json, observed) => (IReadOnlyList<FlightSearchResult>)
                [ParseFlights(json, origins, r.Destination, r.DepartDate, r.ReturnDate, r.Adults, observed)], ct);
    }
}

/// <summary>Google Hotels: hotels or vacation rentals for fixed dates (POC P6).</summary>
public sealed class SearchApiLodgingProvider(ProviderGateway gateway, ILogger<SearchApiLodgingProvider> logger)
    : ILodgingProvider
{
    public string ProviderCode => ProviderCodes.SearchApi;

    public Task<ProviderResult<LodgingOffer>> SearchAsync(LodgingSearchRequest r, CancellationToken ct = default)
    {
        var request = new ProviderRequest(ProviderCode, "lodging_search", HttpMethod.Get, "search",
        [
            P("engine", "google_hotels"),
            P("q", r.Query),
            P("check_in_date", D(r.CheckIn)),
            P("check_out_date", D(r.CheckOut)),
            P("adults", r.Adults.ToString()),
            P("property_type", r.Type == LodgingType.VacationRental ? "vacation_rental" : "hotel"),
            P("currency", "USD"),
        ]);
        return SendAndParseAsync(gateway, request, logger,
            (json, observed) => ParseHotels(json, r.Query, r.CheckIn, r.CheckOut, r.Adults, observed), ct);
    }
}
