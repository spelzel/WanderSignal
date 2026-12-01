namespace WanderSignal.Core.Models;

/// <summary>
/// One itinerary option from a live flight search (SearchApi google_flights).
/// TotalPriceUsd is the full round-trip total for all travelers (POC P4: labeled "Round trip",
/// and 1 adult = exactly half of 2 adults). The return-leg details need a second search.
/// </summary>
public sealed record FlightOffer(
    string ProviderCode,
    string SearchedOrigins,          // e.g. "DFW,DAL"
    string OriginAirport,            // airport this option actually departs from, e.g. "DAL"
    string DestinationAirport,
    DateOnly DepartDate,
    DateOnly ReturnDate,
    int Adults,
    decimal TotalPriceUsd,
    PriceStatus PriceStatus,
    DateTime ObservedAtUtc,
    string Airlines,                 // distinct airlines on the outbound legs, "/"-separated
    string FlightNumbers,            // e.g. "F9 1051" or "AA 3080 / AA 1234"
    int Stops,
    string? LayoverAirports,         // e.g. "LAS" or "DEN/SEA"
    bool HasOvernightLayover,
    int? TotalDurationMinutes,       // outbound only
    int? CarryOnBagsIncluded,        // null = not reported
    int? CheckedBagsIncluded,
    bool IsBestFlight);

/// <summary>
/// Google's own view of whether the price is low, from the same live search.
/// Useful for "is this a good deal" before we have our own price history.
/// </summary>
public sealed record FlightPriceInsight(
    string ProviderCode,
    string SearchedOrigins,
    string DestinationAirport,
    DateOnly DepartDate,
    DateOnly ReturnDate,
    int Adults,
    decimal? LowestPriceUsd,
    string? PriceLevel,              // "low" / "typical" / "high"
    decimal? TypicalLowUsd,
    decimal? TypicalHighUsd,
    DateTime ObservedAtUtc);
