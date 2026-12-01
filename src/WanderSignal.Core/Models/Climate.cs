namespace WanderSignal.Core.Models;

/// <summary>One day of historical weather (Open-Meteo archive). Any value may be missing.</summary>
public sealed record DailyWeather(DateOnly Date, double? HighF, double? LowF, double? PrecipitationIn);

/// <summary>
/// Long-term monthly average for a destination, computed by us from daily archive data.
/// Averages barely change, so compute once per destination and store; never fetch per search.
/// </summary>
public sealed record ClimateMonthly(
    string DestinationCode,
    int Month,                       // 1-12
    decimal AvgHighF,
    decimal AvgLowF,
    decimal AvgPrecipitationIn,      // average monthly total
    decimal AvgRainyDays,            // days with precipitation >= RainyDayThresholdIn
    decimal RainyDayThresholdIn,
    int FirstYear,
    int LastYear,
    int YearsCounted);
