using WanderSignal.Core.Models;

namespace WanderSignal.Core.Providers;

// ---------------------------------------------------------------------------------
// Provider-neutral interfaces. Each external API gets one adapter class (in the
// Providers project) that implements one of these and maps its JSON to Core models.
// Business code depends only on these interfaces, so a provider can be swapped.
// ---------------------------------------------------------------------------------

/// <summary>Flexible-date grid: departure range × return range for one destination.</summary>
public sealed record FlightCalendarRequest(
    IReadOnlyList<string> Origins,       // e.g. ["DFW","DAL"]
    string Destination,                  // IATA code
    DateOnly DepartFrom, DateOnly DepartTo,
    DateOnly ReturnFrom, DateOnly ReturnTo,
    int Adults);

public interface IFlightCalendarProvider
{
    string ProviderCode { get; }
    Task<ProviderResult<FareObservation>> GetCalendarAsync(FlightCalendarRequest request, CancellationToken ct = default);
}

/// <summary>Cheapest price for each departure date with a fixed stay length (one origin per call).</summary>
public sealed record CheapestDatesRequest(
    string Origin, string Destination,
    DateOnly DepartFrom, DateOnly DepartTo,
    int StayNights, int Adults);

public interface ICheapestDatesProvider
{
    string ProviderCode { get; }
    Task<ProviderResult<FareObservation>> GetCheapestDatesAsync(CheapestDatesRequest request, CancellationToken ct = default);
}

/// <summary>Live itinerary search for exact dates. Used to verify an opportunity before showing it.</summary>
public sealed record FlightSearchRequest(
    IReadOnlyList<string> Origins, string Destination,
    DateOnly DepartDate, DateOnly ReturnDate, int Adults);

public sealed record FlightSearchResult(IReadOnlyList<FlightOffer> Offers, FlightPriceInsight? Insight);

public interface IFlightSearchProvider
{
    string ProviderCode { get; }
    Task<ProviderResult<FlightSearchResult>> SearchAsync(FlightSearchRequest request, CancellationToken ct = default);
}

/// <summary>"Anywhere" discovery. Month: 1-12, or 0 = the provider's "next 6 months".</summary>
public sealed record ExploreRequest(
    IReadOnlyList<string> Origins, int Month, ExploreTripLength TripLength, int Adults,
    string? ArrivalAreaId = null);       // provider-specific region id (e.g. Google "/m/02j9z" = Europe)

public enum ExploreTripLength { Weekend = 1, OneWeek = 2, TwoWeeks = 3 }

public interface IDestinationExploreProvider
{
    string ProviderCode { get; }
    Task<ProviderResult<FareObservation>> ExploreAsync(ExploreRequest request, CancellationToken ct = default);
}

public enum LodgingType { Hotel, VacationRental }

public sealed record LodgingSearchRequest(
    string Query,                        // e.g. "Sedona, Arizona"
    LodgingType Type,
    DateOnly CheckIn, DateOnly CheckOut, int Adults);

public interface ILodgingProvider
{
    string ProviderCode { get; }
    Task<ProviderResult<LodgingOffer>> SearchAsync(LodgingSearchRequest request, CancellationToken ct = default);
}

/// <summary>Daily historical weather for a point, used to compute monthly averages once per destination.</summary>
public sealed record ClimateHistoryRequest(
    string DestinationCode, decimal Latitude, decimal Longitude, int FirstYear, int LastYear);

public interface IClimateHistoryProvider
{
    string ProviderCode { get; }
    Task<ProviderResult<DailyWeather>> GetDailyHistoryAsync(ClimateHistoryRequest request, CancellationToken ct = default);
}
