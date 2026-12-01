namespace WanderSignal.Core.Models;

/// <summary>
/// One property from a lodging search for fixed check-in/check-out dates.
/// TotalPriceUsd is the stay total including taxes as reported by the provider; it is null when
/// the provider did not price the property. Always show what a price includes.
/// </summary>
public sealed record LodgingOffer(
    string ProviderCode,
    string PropertyKey,              // provider's stable id (Google: property_token)
    string Name,
    string PropertyType,             // "hotel" or "vacation_rental"
    string SearchQuery,              // what we searched, e.g. "Sedona, Arizona"
    DateOnly CheckInDate,
    DateOnly CheckOutDate,
    int Adults,
    decimal? TotalPriceUsd,
    decimal? TotalBeforeTaxesUsd,
    decimal? PricePerNightUsd,
    PriceStatus PriceStatus,
    DateTime ObservedAtUtc)
{
    public int Nights => CheckOutDate.DayNumber - CheckInDate.DayNumber;

    public string? City { get; init; }
    public string? CountryCode { get; init; }
    public decimal? Latitude { get; init; }
    public decimal? Longitude { get; init; }
    public int? HotelClass { get; init; }
    public decimal? Rating { get; init; }       // aggregate rating only (D-009: no review text analysis)
    public int? ReviewCount { get; init; }
}
