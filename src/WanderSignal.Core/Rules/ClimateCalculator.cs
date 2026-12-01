using WanderSignal.Core.Models;

namespace WanderSignal.Core.Rules;

/// <summary>
/// Reduces daily archive weather to monthly averages. Same method as the POC (P7):
/// average of daily highs/lows; monthly precipitation total averaged over the years;
/// a "rainy day" has at least <see cref="DefaultRainyDayThresholdIn"/> inches (about 1 mm).
/// </summary>
public static class ClimateCalculator
{
    public const decimal DefaultRainyDayThresholdIn = 0.04m;

    public static IReadOnlyList<ClimateMonthly> MonthlyAverages(
        string destinationCode, IReadOnlyList<DailyWeather> days,
        decimal rainyDayThresholdIn = DefaultRainyDayThresholdIn)
    {
        if (days.Count == 0) return [];

        int firstYear = days.Min(d => d.Date.Year);
        int lastYear = days.Max(d => d.Date.Year);
        var result = new List<ClimateMonthly>();

        for (int month = 1; month <= 12; month++)
        {
            var inMonth = days.Where(d => d.Date.Month == month).ToList();
            var highs = inMonth.Where(d => d.HighF.HasValue).Select(d => d.HighF!.Value).ToList();
            var lows = inMonth.Where(d => d.LowF.HasValue).Select(d => d.LowF!.Value).ToList();
            var withPrecip = inMonth.Where(d => d.PrecipitationIn.HasValue).ToList();
            if (highs.Count == 0 || lows.Count == 0) continue; // no usable data for this month

            // Years that actually have data for this month (a partial archive may miss some).
            int years = inMonth.Select(d => d.Date.Year).Distinct().Count();

            double precipTotal = withPrecip.Sum(d => d.PrecipitationIn!.Value);
            int rainyDays = withPrecip.Count(d => (decimal)d.PrecipitationIn!.Value >= rainyDayThresholdIn);

            result.Add(new ClimateMonthly(
                DestinationCode: destinationCode,
                Month: month,
                AvgHighF: Round(highs.Average(), 1),
                AvgLowF: Round(lows.Average(), 1),
                AvgPrecipitationIn: Round(precipTotal / years, 2),
                AvgRainyDays: Round(rainyDays / (double)years, 1),
                RainyDayThresholdIn: rainyDayThresholdIn,
                FirstYear: firstYear,
                LastYear: lastYear,
                YearsCounted: years));
        }
        return result;
    }

    private static decimal Round(double value, int digits) =>
        Math.Round((decimal)value, digits, MidpointRounding.AwayFromZero);
}
