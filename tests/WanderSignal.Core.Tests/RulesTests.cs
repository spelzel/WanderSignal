using WanderSignal.Core.Models;
using WanderSignal.Core.Rules;

namespace WanderSignal.Core.Tests;

public class TripRulesTests
{
    private static FareObservation Fare(int nights, string? country = null) =>
        new("test", FareSourceKind.Calendar, "AAA", "ZZZ",
            new DateOnly(2030, 3, 1), new DateOnly(2030, 3, 1).AddDays(nights), 2, 100m,
            PriceStatus.Indicative, DateTime.UtcNow) { CountryName = country };

    [Fact]
    public void WithinNights_drops_same_day_and_too_long_trips()
    {
        var fares = new[] { Fare(0), Fare(2), Fare(7), Fare(10), Fare(11) };

        var kept = TripRules.WithinNights(fares, 7, 10).Select(f => f.Nights).ToList();

        Assert.Equal([7, 10], kept);
    }

    [Fact]
    public void WithinNights_rejects_an_invalid_range()
    {
        Assert.Throws<ArgumentException>(() => TripRules.WithinNights([], 10, 7).ToList());
    }

    [Fact]
    public void ExcludingCountries_is_case_insensitive_and_keeps_unknown_country()
    {
        var fares = new[] { Fare(7, "Russia"), Fare(7, "Portugal"), Fare(7, null) };

        var kept = TripRules.ExcludingCountries(fares, ["russia"]).ToList();

        Assert.Equal(2, kept.Count);
        Assert.DoesNotContain(kept, f => f.CountryName == "Russia");
    }

    [Fact]
    public void Per_person_price_is_derived_from_the_total()
    {
        Assert.Equal(50m, Fare(7).PerPersonUsd);
    }
}

public class ClimateCalculatorTests
{
    [Fact]
    public void Monthly_averages_over_two_years()
    {
        // January in two years: highs 60/70 and 80 → avg 70; precipitation totals 0.5 and 0.1 → avg 0.3/month.
        var days = new List<DailyWeather>
        {
            new(new DateOnly(2020, 1, 1), 60, 40, 0.50),   // rainy (>= 0.04)
            new(new DateOnly(2020, 1, 2), 70, 50, 0.00),
            new(new DateOnly(2021, 1, 1), 80, 60, 0.04),   // rainy (exactly the threshold)
            new(new DateOnly(2021, 1, 2), null, null, 0.06), // rainy, no temperatures
        };

        var jan = Assert.Single(ClimateCalculator.MonthlyAverages("TST", days));

        Assert.Equal(1, jan.Month);
        Assert.Equal(70.0m, jan.AvgHighF);
        Assert.Equal(50.0m, jan.AvgLowF);
        Assert.Equal(0.30m, jan.AvgPrecipitationIn);     // (0.5 + 0.0 + 0.04 + 0.06) / 2 years
        Assert.Equal(1.5m, jan.AvgRainyDays);            // 3 rainy days / 2 years
        Assert.Equal(2, jan.YearsCounted);
        Assert.Equal(2020, jan.FirstYear);
        Assert.Equal(2021, jan.LastYear);
    }

    [Fact]
    public void No_data_gives_no_months()
    {
        Assert.Empty(ClimateCalculator.MonthlyAverages("TST", []));
    }
}
