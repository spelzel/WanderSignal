using WanderSignal.Core.Models;

namespace WanderSignal.Core.Rules;

/// <summary>Plain filtering rules applied to provider results before ranking or AI.</summary>
public static class TripRules
{
    /// <summary>
    /// Keeps fares whose stay length is within [minNights, maxNights].
    /// Needed because calendars include same-day and 2-night "round trips" (POC P3: HNL, SJD).
    /// </summary>
    public static IEnumerable<FareObservation> WithinNights(
        IEnumerable<FareObservation> fares, int minNights, int maxNights)
    {
        if (minNights < 0 || maxNights < minNights)
            throw new ArgumentException($"Invalid nights range {minNights}-{maxNights}.");

        return fares.Where(f => f.Nights >= minNights && f.Nights <= maxNights);
    }

    /// <summary>
    /// Removes destinations in excluded countries (POC P2: a "Europe" explore returned Russia).
    /// Comparison is case-insensitive on the country name the provider returns.
    /// </summary>
    public static IEnumerable<FareObservation> ExcludingCountries(
        IEnumerable<FareObservation> fares, IEnumerable<string> excludedCountryNames)
    {
        var excluded = new HashSet<string>(excludedCountryNames, StringComparer.OrdinalIgnoreCase);
        return fares.Where(f => f.CountryName is null || !excluded.Contains(f.CountryName));
    }
}
