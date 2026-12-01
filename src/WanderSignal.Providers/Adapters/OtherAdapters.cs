using System.Globalization;
using Microsoft.Extensions.Logging;
using WanderSignal.Core.Models;
using WanderSignal.Core.Providers;
using WanderSignal.Providers.Parsing;
using WanderSignal.Providers.Pipeline;
using static WanderSignal.Providers.Adapters.AdapterHelper;

namespace WanderSignal.Providers.Adapters;

/// <summary>
/// Ignav POST {BaseUrl}fares/cheapest-dates, key in the X-Api-Key header (verified in POC P5).
/// Fast (0.3–0.7 s) but one origin and one stay length per call. Same prices as Google, so it is a
/// backup channel, not an independent price check.
/// </summary>
public sealed class IgnavCheapestDatesProvider(ProviderGateway gateway, ILogger<IgnavCheapestDatesProvider> logger)
    : ICheapestDatesProvider
{
    public string ProviderCode => ProviderCodes.Ignav;

    public Task<ProviderResult<FareObservation>> GetCheapestDatesAsync(CheapestDatesRequest r, CancellationToken ct = default)
    {
        var body = new
        {
            origin = r.Origin,
            destination = r.Destination,
            departure_date_range = new { start = SearchApiParser.D(r.DepartFrom), end = SearchApiParser.D(r.DepartTo) },
            stay_days = r.StayNights,
            adults = r.Adults,
            market = "US",
        };
        var request = new ProviderRequest(ProviderCode, "cheapest_dates", HttpMethod.Post, "fares/cheapest-dates", [], body);
        return SendAndParseAsync(gateway, request, logger,
            (json, observed) => IgnavParser.ParseCheapestDates(json, r.Origin, r.Destination, r.Adults, observed), ct);
    }
}

/// <summary>
/// SerpApi google_travel_explore (free 250/month). Accepts "DFW,DAL" (verified P2). Returns ~85 destinations
/// Google picks, NOT every destination, so it supplements the curated destination list.
/// </summary>
public sealed class SerpApiExploreProvider(ProviderGateway gateway, ILogger<SerpApiExploreProvider> logger)
    : IDestinationExploreProvider
{
    public string ProviderCode => ProviderCodes.SerpApi;

    public Task<ProviderResult<FareObservation>> ExploreAsync(ExploreRequest r, CancellationToken ct = default)
    {
        string origins = string.Join(",", r.Origins);
        var query = new List<KeyValuePair<string, string>>
        {
            P("engine", "google_travel_explore"),
            P("departure_id", origins),
            P("adults", r.Adults.ToString(CultureInfo.InvariantCulture)),
            P("currency", "USD"),
            P("hl", "en"),
            P("gl", "us"),
            P("month", r.Month.ToString(CultureInfo.InvariantCulture)),
            P("travel_duration", ((int)r.TripLength).ToString(CultureInfo.InvariantCulture)),
            P("travel_mode", "1"),
        };
        if (!string.IsNullOrWhiteSpace(r.ArrivalAreaId)) query.Add(P("arrival_area_id", r.ArrivalAreaId));

        var request = new ProviderRequest(ProviderCode, "explore", HttpMethod.Get, "search.json", query);
        return SendAndParseAsync(gateway, request, logger,
            (json, observed) => SerpApiParser.ParseExplore(json, origins, r.Adults, observed), ct);
    }
}

/// <summary>
/// Open-Meteo archive API (free tier, no key). A request longer than 2 weeks counts as several calls;
/// a 10-year request ≈ 260 counted calls (estimate, POC P7), so pace with MinSecondsBetweenCalls ≈ 35.
/// </summary>
public sealed class OpenMeteoClimateProvider(ProviderGateway gateway, ILogger<OpenMeteoClimateProvider> logger)
    : IClimateHistoryProvider
{
    public string ProviderCode => ProviderCodes.OpenMeteo;

    public Task<ProviderResult<DailyWeather>> GetDailyHistoryAsync(ClimateHistoryRequest r, CancellationToken ct = default)
    {
        var request = new ProviderRequest(ProviderCode, "climate_history", HttpMethod.Get, "archive",
        [
            P("latitude", r.Latitude.ToString(CultureInfo.InvariantCulture)),
            P("longitude", r.Longitude.ToString(CultureInfo.InvariantCulture)),
            P("start_date", $"{r.FirstYear}-01-01"),
            P("end_date", $"{r.LastYear}-12-31"),
            P("daily", "temperature_2m_max,temperature_2m_min,precipitation_sum"),
            P("temperature_unit", "fahrenheit"),
            P("precipitation_unit", "inch"),
            P("timezone", "auto"),
        ]);
        return SendAndParseAsync(gateway, request, logger, (json, _) => OpenMeteoParser.ParseDaily(json), ct);
    }
}
