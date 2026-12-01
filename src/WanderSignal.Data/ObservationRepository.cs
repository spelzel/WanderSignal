using Dapper;
using WanderSignal.Core.Models;

namespace WanderSignal.Data;

/// <summary>
/// Saves normalized provider data. Every row carries the ApiRequestLogId that produced it.
/// Rows are inserted inside one transaction per batch, so a batch is stored completely or not at all.
/// </summary>
public sealed class ObservationRepository(SqlConnectionFactory db)
{
    public async Task<int> SaveFaresAsync(long apiRequestLogId, IReadOnlyList<FareObservation> fares, CancellationToken ct = default)
    {
        if (fares.Count == 0) return 0;
        const string sql = """
            INSERT INTO dbo.FareObservation
                (ApiRequestLogId, ProviderCode, SourceKind, SearchedOrigins, DestinationCode, DepartDate, ReturnDate,
                 Adults, TotalPriceUsd, PriceStatus, DestinationName, CountryName, Airline, Stops, ObservedAtUtc)
            VALUES
                (@ApiRequestLogId, @ProviderCode, @SourceKind, @SearchedOrigins, @DestinationCode, @DepartDate, @ReturnDate,
                 @Adults, @TotalPriceUsd, @PriceStatus, @DestinationName, @CountryName, @Airline, @Stops, @ObservedAtUtc);
            """;
        var rows = fares.Select(f => new
        {
            ApiRequestLogId = apiRequestLogId,
            f.ProviderCode,
            SourceKind = f.SourceKind.ToString(),
            f.SearchedOrigins,
            f.DestinationCode,
            DepartDate = f.DepartDate.ToDateTime(TimeOnly.MinValue),
            ReturnDate = f.ReturnDate.ToDateTime(TimeOnly.MinValue),
            f.Adults,
            f.TotalPriceUsd,
            PriceStatus = f.PriceStatus.ToString(),
            f.DestinationName,
            f.CountryName,
            f.Airline,
            f.Stops,
            f.ObservedAtUtc,
        });
        return await ExecuteBatchAsync(sql, rows, ct);
    }

    public async Task<int> SaveFlightOffersAsync(long apiRequestLogId, IReadOnlyList<FlightOffer> offers, CancellationToken ct = default)
    {
        if (offers.Count == 0) return 0;
        const string sql = """
            INSERT INTO dbo.FlightOfferObservation
                (ApiRequestLogId, ProviderCode, SearchedOrigins, OriginAirport, DestinationAirport, DepartDate, ReturnDate,
                 Adults, TotalPriceUsd, PriceStatus, Airlines, FlightNumbers, Stops, LayoverAirports, HasOvernightLayover,
                 TotalDurationMin, CarryOnBagsIncluded, CheckedBagsIncluded, IsBestFlight, ObservedAtUtc)
            VALUES
                (@ApiRequestLogId, @ProviderCode, @SearchedOrigins, @OriginAirport, @DestinationAirport, @DepartDate, @ReturnDate,
                 @Adults, @TotalPriceUsd, @PriceStatus, @Airlines, @FlightNumbers, @Stops, @LayoverAirports, @HasOvernightLayover,
                 @TotalDurationMinutes, @CarryOnBagsIncluded, @CheckedBagsIncluded, @IsBestFlight, @ObservedAtUtc);
            """;
        var rows = offers.Select(o => new
        {
            ApiRequestLogId = apiRequestLogId,
            o.ProviderCode,
            o.SearchedOrigins,
            o.OriginAirport,
            o.DestinationAirport,
            DepartDate = o.DepartDate.ToDateTime(TimeOnly.MinValue),
            ReturnDate = o.ReturnDate.ToDateTime(TimeOnly.MinValue),
            o.Adults,
            o.TotalPriceUsd,
            PriceStatus = o.PriceStatus.ToString(),
            o.Airlines,
            o.FlightNumbers,
            o.Stops,
            o.LayoverAirports,
            o.HasOvernightLayover,
            o.TotalDurationMinutes,
            o.CarryOnBagsIncluded,
            o.CheckedBagsIncluded,
            o.IsBestFlight,
            o.ObservedAtUtc,
        });
        return await ExecuteBatchAsync(sql, rows, ct);
    }

    public async Task SaveFlightPriceInsightAsync(long apiRequestLogId, FlightPriceInsight i, CancellationToken ct = default)
    {
        const string sql = """
            IF NOT EXISTS (SELECT 1 FROM dbo.FlightPriceInsight WHERE ApiRequestLogId = @ApiRequestLogId)
            INSERT INTO dbo.FlightPriceInsight
                (ApiRequestLogId, ProviderCode, SearchedOrigins, DestinationAirport, DepartDate, ReturnDate, Adults,
                 LowestPriceUsd, PriceLevel, TypicalLowUsd, TypicalHighUsd, ObservedAtUtc)
            VALUES
                (@ApiRequestLogId, @ProviderCode, @SearchedOrigins, @DestinationAirport, @DepartDate, @ReturnDate, @Adults,
                 @LowestPriceUsd, @PriceLevel, @TypicalLowUsd, @TypicalHighUsd, @ObservedAtUtc);
            """;
        await using var cn = await db.OpenAsync(ct);
        await cn.ExecuteAsync(new CommandDefinition(sql, new
        {
            ApiRequestLogId = apiRequestLogId,
            i.ProviderCode,
            i.SearchedOrigins,
            i.DestinationAirport,
            DepartDate = i.DepartDate.ToDateTime(TimeOnly.MinValue),
            ReturnDate = i.ReturnDate.ToDateTime(TimeOnly.MinValue),
            i.Adults,
            i.LowestPriceUsd,
            i.PriceLevel,
            i.TypicalLowUsd,
            i.TypicalHighUsd,
            i.ObservedAtUtc,
        }, cancellationToken: ct));
    }

    public async Task<int> SaveLodgingAsync(long apiRequestLogId, IReadOnlyList<LodgingOffer> offers, CancellationToken ct = default)
    {
        if (offers.Count == 0) return 0;
        const string sql = """
            INSERT INTO dbo.LodgingObservation
                (ApiRequestLogId, ProviderCode, PropertyKey, Name, PropertyType, SearchQuery, City, CountryCode,
                 Latitude, Longitude, CheckInDate, CheckOutDate, Adults, TotalPriceUsd, TotalBeforeTaxesUsd,
                 PricePerNightUsd, PriceStatus, HotelClass, Rating, ReviewCount, ObservedAtUtc)
            VALUES
                (@ApiRequestLogId, @ProviderCode, @PropertyKey, @Name, @PropertyType, @SearchQuery, @City, @CountryCode,
                 @Latitude, @Longitude, @CheckInDate, @CheckOutDate, @Adults, @TotalPriceUsd, @TotalBeforeTaxesUsd,
                 @PricePerNightUsd, @PriceStatus, @HotelClass, @Rating, @ReviewCount, @ObservedAtUtc);
            """;
        var rows = offers.Select(o => new
        {
            ApiRequestLogId = apiRequestLogId,
            o.ProviderCode,
            o.PropertyKey,
            o.Name,
            o.PropertyType,
            o.SearchQuery,
            o.City,
            o.CountryCode,
            o.Latitude,
            o.Longitude,
            CheckInDate = o.CheckInDate.ToDateTime(TimeOnly.MinValue),
            CheckOutDate = o.CheckOutDate.ToDateTime(TimeOnly.MinValue),
            o.Adults,
            o.TotalPriceUsd,
            o.TotalBeforeTaxesUsd,
            o.PricePerNightUsd,
            PriceStatus = o.PriceStatus.ToString(),
            o.HotelClass,
            o.Rating,
            o.ReviewCount,
            o.ObservedAtUtc,
        });
        return await ExecuteBatchAsync(sql, rows, ct);
    }

    /// <summary>Replaces the 12 monthly rows for a destination (averages are recomputed as a set).</summary>
    public async Task SaveClimateAsync(string providerCode, long? apiRequestLogId, IReadOnlyList<ClimateMonthly> months,
        DateTime computedAtUtc, CancellationToken ct = default)
    {
        if (months.Count == 0) return;
        const string delete = "DELETE FROM dbo.ClimateMonthly WHERE DestinationCode = @DestinationCode;";
        const string insert = """
            INSERT INTO dbo.ClimateMonthly
                (DestinationCode, [Month], AvgHighF, AvgLowF, AvgPrecipitationIn, AvgRainyDays, RainyDayThresholdIn,
                 FirstYear, LastYear, YearsCounted, ProviderCode, ApiRequestLogId, ComputedAtUtc)
            VALUES
                (@DestinationCode, @Month, @AvgHighF, @AvgLowF, @AvgPrecipitationIn, @AvgRainyDays, @RainyDayThresholdIn,
                 @FirstYear, @LastYear, @YearsCounted, @ProviderCode, @ApiRequestLogId, @ComputedAtUtc);
            """;
        await using var cn = await db.OpenAsync(ct);
        await using var tx = await cn.BeginTransactionAsync(ct);
        await cn.ExecuteAsync(new CommandDefinition(delete, new { months[0].DestinationCode }, tx, cancellationToken: ct));
        await cn.ExecuteAsync(new CommandDefinition(insert, months.Select(m => new
        {
            m.DestinationCode, m.Month, m.AvgHighF, m.AvgLowF, m.AvgPrecipitationIn, m.AvgRainyDays,
            m.RainyDayThresholdIn, m.FirstYear, m.LastYear, m.YearsCounted,
            ProviderCode = providerCode, ApiRequestLogId = apiRequestLogId, ComputedAtUtc = computedAtUtc,
        }), tx, cancellationToken: ct));
        await tx.CommitAsync(ct);
    }

    /// <summary>Runs one INSERT for each row inside a single transaction.</summary>
    private async Task<int> ExecuteBatchAsync(string sql, IEnumerable<object> rows, CancellationToken ct)
    {
        await using var cn = await db.OpenAsync(ct);
        await using var tx = await cn.BeginTransactionAsync(ct);
        int count = await cn.ExecuteAsync(new CommandDefinition(sql, rows, tx, cancellationToken: ct));
        await tx.CommitAsync(ct);
        return count;
    }
}
