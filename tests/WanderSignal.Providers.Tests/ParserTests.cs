using System.Text.Json.Nodes;
using WanderSignal.Core.Models;
using WanderSignal.Providers.Parsing;

namespace WanderSignal.Providers.Tests;

public class ParserTests
{
    private static readonly DateTime Observed = new(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    internal static JsonNode Fixture(string name) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name)))!;

    [Fact]
    public void Calendar_skips_cells_without_price_and_keeps_totals()
    {
        var fares = SearchApiParser.ParseCalendar(Fixture("searchapi-calendar.json"), "AAA,BBB", "ZZZ", 2, Observed);

        Assert.Equal(3, fares.Count);                              // 2 cells have no price
        Assert.All(fares, f => Assert.Equal(PriceStatus.Indicative, f.PriceStatus));
        Assert.All(fares, f => Assert.Equal("AAA,BBB", f.SearchedOrigins));
        var week = fares.Single(f => f.Nights == 7 && f.DepartDate == new DateOnly(2030, 3, 1));
        Assert.Equal(222m, week.TotalPriceUsd);                    // stored as total for 2 adults
        Assert.Equal(111m, week.PerPersonUsd);                     // derived only
        Assert.Contains(fares, f => f.Nights == 0);                // same-day "round trip" is kept by the parser; filtered by TripRules
    }

    [Fact]
    public void Flights_map_origin_stops_layovers_bags_and_insight()
    {
        var result = SearchApiParser.ParseFlights(Fixture("searchapi-flights.json"), "AAA,BBB", "ZZZ",
            new DateOnly(2030, 3, 1), new DateOnly(2030, 3, 8), 2, Observed);

        Assert.Equal(2, result.Offers.Count);                      // the unpriced option is skipped

        var best = result.Offers.Single(o => o.IsBestFlight);
        Assert.Equal("AAA", best.OriginAirport);
        Assert.Equal(0, best.Stops);
        Assert.Null(best.LayoverAirports);
        Assert.Equal(150m, best.TotalPriceUsd);
        Assert.Equal(0, best.CheckedBagsIncluded);
        Assert.Equal(PriceStatus.LiveVerified, best.PriceStatus);

        var other = result.Offers.Single(o => !o.IsBestFlight);
        Assert.Equal("BBB", other.OriginAirport);
        Assert.Equal("ZZZ", other.DestinationAirport);             // last leg's arrival
        Assert.Equal(1, other.Stops);
        Assert.Equal("MMM", other.LayoverAirports);
        Assert.True(other.HasOvernightLayover);
        Assert.Equal("Sample Lines", other.Airlines);              // distinct airlines
        Assert.Equal("SL 1 / SL 2", other.FlightNumbers);
        Assert.Equal(2, other.CheckedBagsIncluded);

        Assert.NotNull(result.Insight);
        Assert.Equal("low", result.Insight!.PriceLevel);
        Assert.Equal(200m, result.Insight.TypicalLowUsd);
        Assert.Equal(300m, result.Insight.TypicalHighUsd);
    }

    [Fact]
    public void Hotels_keep_unpriced_properties_with_null_price_and_skip_those_without_token()
    {
        var offers = SearchApiParser.ParseHotels(Fixture("searchapi-hotels.json"), "Testville",
            new DateOnly(2030, 3, 1), new DateOnly(2030, 3, 8), 2, Observed);

        Assert.Equal(2, offers.Count);
        var priced = offers.Single(o => o.PropertyKey == "TESTPROP1");
        Assert.Equal(700m, priced.TotalPriceUsd);
        Assert.Equal(630m, priced.TotalBeforeTaxesUsd);
        Assert.Equal(100m, priced.PricePerNightUsd);
        Assert.Equal(7, priced.Nights);
        Assert.Equal(3, priced.HotelClass);
        Assert.Equal(4.2m, priced.Rating);
        Assert.Equal(10.5m, priced.Latitude);

        var unpriced = offers.Single(o => o.PropertyKey == "TESTPROP2");
        Assert.Null(unpriced.TotalPriceUsd);                       // never invent a price
    }

    [Fact]
    public void Hotels_without_properties_array_is_a_parse_error()
    {
        Assert.Throws<ProviderParseException>(() => SearchApiParser.ParseHotels(Fixture("searchapi-no-results.json"),
            "Testville", new DateOnly(2030, 3, 1), new DateOnly(2030, 3, 8), 2, Observed));
    }

    [Fact]
    public void Ignav_uses_its_observed_time_skips_unpriced_and_non_usd()
    {
        var fares = IgnavParser.ParseCheapestDates(Fixture("ignav-cheapest.json"), "AAA", "ZZZ", 2, Observed);

        Assert.Equal(2, fares.Count);
        Assert.Equal(new DateTime(2030, 1, 1, 12, 30, 0, 123, DateTimeKind.Utc).Ticks / TimeSpan.TicksPerSecond,
                     fares[0].ObservedAtUtc.Ticks / TimeSpan.TicksPerSecond);
        Assert.Equal(175.5m, fares[1].TotalPriceUsd);
        Assert.All(fares, f => Assert.Equal(PriceStatus.Indicative, f.PriceStatus));   // Ignav: "unverified"
    }

    [Fact]
    public void Explore_skips_rows_without_price_and_keeps_country()
    {
        var fares = SerpApiParser.ParseExplore(Fixture("serpapi-explore.json"), "AAA,BBB", 2, Observed);

        Assert.Equal(2, fares.Count);
        var t = fares.Single(f => f.DestinationCode == "TST");
        Assert.Equal("Testopolis", t.DestinationName);
        Assert.Equal("Testland", t.CountryName);
        Assert.Equal(0, t.Stops);
        Assert.Equal(250m, t.TotalPriceUsd);
    }

    [Fact]
    public void OpenMeteo_keeps_missing_values_as_null()
    {
        var days = OpenMeteoParser.ParseDaily(Fixture("openmeteo-archive.json"));

        Assert.Equal(3, days.Count);
        Assert.Equal(72.5, days[1].HighF);
        Assert.Null(days[2].HighF);
        Assert.Equal(0.25, days[1].PrecipitationIn);
    }
}
