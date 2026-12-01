namespace WanderSignal.Core.Models;

/// <summary>Where an indicative fare came from.</summary>
public enum FareSourceKind
{
    /// <summary>One cell of a departure × return date grid (SearchApi google_flights_calendar).</summary>
    Calendar = 0,

    /// <summary>One date of a cheapest-dates list for a fixed stay length (Ignav).</summary>
    CheapestDates = 1,

    /// <summary>One destination from an "anywhere" explore search (SerpApi google_travel_explore).</summary>
    Explore = 2,
}

/// <summary>
/// An indicative round-trip fare: dates and a total price, usually without airline or stops.
/// Prices are the round-trip TOTAL for all travelers (verified in POC P4), in USD.
/// </summary>
/// <remarks>
/// "sealed record" = a read-only data class. The values are set once in the constructor-like
/// list below and two records with the same values compare as equal.
/// </remarks>
public sealed record FareObservation(
    string ProviderCode,
    FareSourceKind SourceKind,
    string SearchedOrigins,        // as searched, e.g. "DFW,DAL" (a calendar cell does not say which airport)
    string DestinationCode,        // IATA airport code
    DateOnly DepartDate,
    DateOnly ReturnDate,
    int Adults,
    decimal TotalPriceUsd,
    PriceStatus PriceStatus,
    DateTime ObservedAtUtc)
{
    public int Nights => ReturnDate.DayNumber - DepartDate.DayNumber;

    /// <summary>Derived for display only; the stored value is always the total.</summary>
    public decimal PerPersonUsd => Adults > 0 ? Math.Round(TotalPriceUsd / Adults, 2) : TotalPriceUsd;

    // Optional details that only some sources provide (Explore has them; calendar cells do not).
    public string? DestinationName { get; init; }
    public string? CountryName { get; init; }
    public string? Airline { get; init; }
    public int? Stops { get; init; }
}
