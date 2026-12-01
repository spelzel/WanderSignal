namespace WanderSignal.Poc;

public sealed record Destination(string Code, string Name, double Lat, double Lon, bool FlightRoute, string Note = "");

/// <summary>
/// Fixed test set for the POC. "FlightRoute" destinations get calendar/verification
/// searches; all of them get climate normals. Coordinates are approximate city centers.
/// </summary>
public static class Destinations
{
    public static readonly string[] Origins = ["DFW", "DAL"];

    public static readonly Destination[] All =
    [
        // Flight routes (domestic ones include Southwest-heavy DAL markets for the Southwest coverage test)
        new("LAS", "Las Vegas, NV",            36.17, -115.14, true, "Southwest from DAL"),
        new("DEN", "Denver, CO",               39.74, -104.99, true, "Southwest from DAL"),
        new("PHX", "Phoenix, AZ (Sedona gateway)", 33.45, -112.07, true, "Southwest from DAL"),
        new("SLC", "Salt Lake City, UT (Utah parks)", 40.76, -111.89, true),
        new("SJD", "Los Cabos, MX",            22.89, -109.92, true),
        new("CUN", "Cancun, MX",               21.16,  -86.85, true),
        new("LIR", "Liberia, Costa Rica",      10.63,  -85.44, true),
        new("HNL", "Honolulu, HI",             21.31, -157.86, true),
        new("LIS", "Lisbon, Portugal",         38.72,   -9.14, true),
        new("ZRH", "Zurich, Switzerland",      47.37,    8.54, true),
        // Climate-only destinations
        new("SEDONA",  "Sedona, AZ",            34.87, -111.76, false),
        new("MOAB",    "Moab, UT",              38.57, -109.55, false),
        new("TAMA",    "Tamarindo, Costa Rica", 10.30,  -85.84, false),
        new("KOA",     "Kona, HI",              19.64, -155.99, false),
        new("SJU",     "San Juan, PR",          18.47,  -66.11, false),
        new("OAX",     "Oaxaca, MX",            17.07,  -96.73, false),
        new("FNC",     "Funchal, Madeira",      32.65,  -16.91, false),
        new("TUS",     "Tucson, AZ",            32.22, -110.97, false),
        new("PSP",     "Palm Springs, CA",      33.83, -116.55, false),
        new("BIGBEND", "Big Bend / Terlingua, TX", 29.32, -103.62, false),
    ];

    public static IEnumerable<Destination> Routes => All.Where(d => d.FlightRoute);

    // Test travel window: January 2027 (matches the "somewhere warm in January" example request).
    public static readonly DateOnly OutboundStart = new(2027, 1, 10);
    public static readonly DateOnly OutboundEnd = new(2027, 1, 23);   // 14 days
    public static readonly DateOnly ReturnStart = new(2027, 1, 17);
    public static readonly DateOnly ReturnEnd = new(2027, 1, 30);     // 14 days -> 196 combos (<= 200)
    public const int Adults = 2;

    public static string D(DateOnly d) => d.ToString("yyyy-MM-dd");
}
