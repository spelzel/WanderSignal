/* =====================================================================================
   0002_TravelObservations
   Stored provider data, designed from the POC payloads (poc/data/raw, 2026-12-01).
   Rules (CLAUDE.md):
   - Prices are TOTALS for all travelers, with Adults, ObservedAtUtc and PriceStatus.
     A stored price is never "current"; re-confirm live before alerting.
   - Every row links to the ApiRequestLog row that produced it (provenance).
   - Rows are purged per ApiProvider.RetentionDays by the retention job.
   ===================================================================================== */

/* Curated list of candidate destinations (our own list, not provider data).
   POC P2: Explore misses obvious places, so this list is checked with calendar searches. */
CREATE TABLE dbo.Destination
(
    DestinationCode     varchar(10)     NOT NULL CONSTRAINT PK_Destination PRIMARY KEY,  -- IATA code, or a short code like SEDONA
    Name                nvarchar(120)   NOT NULL,
    CountryCode         char(2)         NOT NULL,
    AirportCode         char(3)         NULL,        -- airport to search flights to
    Latitude            decimal(9,6)    NOT NULL,
    Longitude           decimal(9,6)    NOT NULL,
    LodgingQuery        nvarchar(200)   NULL,        -- e.g. N'Sedona, Arizona'
    IsActive            bit             NOT NULL CONSTRAINT DF_Destination_IsActive DEFAULT (1),
    Notes               nvarchar(500)   NULL,
    CreatedAtUtc        datetime2(0)    NOT NULL CONSTRAINT DF_Destination_Created DEFAULT (SYSUTCDATETIME())
);

/* Indicative fares: calendar cells (SearchApi), cheapest dates (Ignav), explore results (SerpApi). */
CREATE TABLE dbo.FareObservation
(
    FareObservationId   bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_FareObservation PRIMARY KEY,
    ApiRequestLogId     bigint          NOT NULL CONSTRAINT FK_FareObservation_ApiRequestLog REFERENCES dbo.ApiRequestLog (ApiRequestLogId),
    ProviderCode        varchar(30)     NOT NULL CONSTRAINT FK_FareObservation_ApiProvider REFERENCES dbo.ApiProvider (ProviderCode),
    SourceKind          varchar(20)     NOT NULL
        CONSTRAINT CK_FareObservation_SourceKind CHECK (SourceKind IN ('Calendar','CheapestDates','Explore')),
    SearchedOrigins     varchar(40)     NOT NULL,    -- as searched, e.g. 'DFW,DAL'
    DestinationCode     varchar(10)     NOT NULL,    -- airport code
    DepartDate          date            NOT NULL,
    ReturnDate          date            NOT NULL,
    Nights              AS (DATEDIFF(day, DepartDate, ReturnDate)) PERSISTED,
    Adults              tinyint         NOT NULL,
    TotalPriceUsd       decimal(10,2)   NOT NULL,    -- round-trip total for all travelers
    PriceStatus         varchar(20)     NOT NULL
        CONSTRAINT CK_FareObservation_PriceStatus CHECK (PriceStatus IN ('Indicative','LiveVerified','TestOnly')),
    DestinationName     nvarchar(120)   NULL,        -- Explore only
    CountryName         nvarchar(80)    NULL,        -- Explore only
    Airline             nvarchar(100)   NULL,        -- Explore only
    Stops               tinyint         NULL,        -- Explore only
    ObservedAtUtc       datetime2(0)    NOT NULL
);

CREATE INDEX IX_FareObservation_Route
    ON dbo.FareObservation (DestinationCode, DepartDate, ReturnDate, ObservedAtUtc)
    INCLUDE (TotalPriceUsd, Adults, PriceStatus, SourceKind);

CREATE INDEX IX_FareObservation_Provider_Observed
    ON dbo.FareObservation (ProviderCode, ObservedAtUtc);

/* Live itinerary options (SearchApi google_flights), outbound legs. Price = round-trip total. */
CREATE TABLE dbo.FlightOfferObservation
(
    FlightOfferObservationId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_FlightOfferObservation PRIMARY KEY,
    ApiRequestLogId     bigint          NOT NULL CONSTRAINT FK_FlightOffer_ApiRequestLog REFERENCES dbo.ApiRequestLog (ApiRequestLogId),
    ProviderCode        varchar(30)     NOT NULL CONSTRAINT FK_FlightOffer_ApiProvider REFERENCES dbo.ApiProvider (ProviderCode),
    SearchedOrigins     varchar(40)     NOT NULL,
    OriginAirport       char(3)         NOT NULL,    -- the airport this option departs from (DFW or DAL)
    DestinationAirport  char(3)         NOT NULL,
    DepartDate          date            NOT NULL,
    ReturnDate          date            NOT NULL,
    Nights              AS (DATEDIFF(day, DepartDate, ReturnDate)) PERSISTED,
    Adults              tinyint         NOT NULL,
    TotalPriceUsd       decimal(10,2)   NOT NULL,
    PriceStatus         varchar(20)     NOT NULL
        CONSTRAINT CK_FlightOffer_PriceStatus CHECK (PriceStatus IN ('Indicative','LiveVerified','TestOnly')),
    Airlines            nvarchar(200)   NOT NULL,
    FlightNumbers       nvarchar(200)   NOT NULL,
    Stops               tinyint         NOT NULL,
    LayoverAirports     varchar(60)     NULL,
    HasOvernightLayover bit             NOT NULL,
    TotalDurationMin    int             NULL,
    CarryOnBagsIncluded tinyint         NULL,        -- bags are part of the real price (Frontier vs Southwest)
    CheckedBagsIncluded tinyint         NULL,
    IsBestFlight        bit             NOT NULL,
    ObservedAtUtc       datetime2(0)    NOT NULL
);

CREATE INDEX IX_FlightOffer_Route
    ON dbo.FlightOfferObservation (DestinationAirport, DepartDate, ReturnDate, ObservedAtUtc)
    INCLUDE (TotalPriceUsd, OriginAirport, Stops, Airlines);

CREATE INDEX IX_FlightOffer_Provider_Observed
    ON dbo.FlightOfferObservation (ProviderCode, ObservedAtUtc);

/* Google's price_insights from the same live search: one row per search. */
CREATE TABLE dbo.FlightPriceInsight
(
    ApiRequestLogId     bigint          NOT NULL CONSTRAINT PK_FlightPriceInsight PRIMARY KEY
                                        CONSTRAINT FK_FlightPriceInsight_ApiRequestLog REFERENCES dbo.ApiRequestLog (ApiRequestLogId),
    ProviderCode        varchar(30)     NOT NULL CONSTRAINT FK_FlightPriceInsight_ApiProvider REFERENCES dbo.ApiProvider (ProviderCode),
    SearchedOrigins     varchar(40)     NOT NULL,
    DestinationAirport  char(3)         NOT NULL,
    DepartDate          date            NOT NULL,
    ReturnDate          date            NOT NULL,
    Adults              tinyint         NOT NULL,
    LowestPriceUsd      decimal(10,2)   NULL,
    PriceLevel          varchar(20)     NULL,        -- low / typical / high
    TypicalLowUsd       decimal(10,2)   NULL,
    TypicalHighUsd      decimal(10,2)   NULL,
    ObservedAtUtc       datetime2(0)    NOT NULL
);

CREATE INDEX IX_FlightPriceInsight_Provider_Observed
    ON dbo.FlightPriceInsight (ProviderCode, ObservedAtUtc);

/* Lodging offers for fixed dates (SearchApi google_hotels: hotels and vacation rentals). */
CREATE TABLE dbo.LodgingObservation
(
    LodgingObservationId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_LodgingObservation PRIMARY KEY,
    ApiRequestLogId     bigint          NOT NULL CONSTRAINT FK_Lodging_ApiRequestLog REFERENCES dbo.ApiRequestLog (ApiRequestLogId),
    ProviderCode        varchar(30)     NOT NULL CONSTRAINT FK_Lodging_ApiProvider REFERENCES dbo.ApiProvider (ProviderCode),
    PropertyKey         varchar(200)    NOT NULL,    -- Google property_token
    Name                nvarchar(300)   NOT NULL,
    PropertyType        varchar(30)     NOT NULL,    -- hotel / vacation_rental
    SearchQuery         nvarchar(200)   NOT NULL,
    City                nvarchar(120)   NULL,
    CountryCode         varchar(2)      NULL,
    Latitude            decimal(9,6)    NULL,
    Longitude           decimal(9,6)    NULL,
    CheckInDate         date            NOT NULL,
    CheckOutDate        date            NOT NULL,
    Nights              AS (DATEDIFF(day, CheckInDate, CheckOutDate)) PERSISTED,
    Adults              tinyint         NOT NULL,
    TotalPriceUsd       decimal(10,2)   NULL,        -- stay total incl. taxes as reported; NULL = not priced
    TotalBeforeTaxesUsd decimal(10,2)   NULL,
    PricePerNightUsd    decimal(10,2)   NULL,
    PriceStatus         varchar(20)     NOT NULL
        CONSTRAINT CK_Lodging_PriceStatus CHECK (PriceStatus IN ('Indicative','LiveVerified','TestOnly')),
    HotelClass          tinyint         NULL,
    Rating              decimal(3,2)    NULL,        -- aggregate only (D-009)
    ReviewCount         int             NULL,
    ObservedAtUtc       datetime2(0)    NOT NULL
);

CREATE INDEX IX_Lodging_Query_Dates
    ON dbo.LodgingObservation (SearchQuery, CheckInDate, CheckOutDate, ObservedAtUtc)
    INCLUDE (TotalPriceUsd, PropertyType, Rating);

CREATE INDEX IX_Lodging_Provider_Observed
    ON dbo.LodgingObservation (ProviderCode, ObservedAtUtc);

/* Monthly climate averages computed by us from Open-Meteo daily archive data. One row per destination and month. */
CREATE TABLE dbo.ClimateMonthly
(
    DestinationCode     varchar(10)     NOT NULL CONSTRAINT FK_ClimateMonthly_Destination REFERENCES dbo.Destination (DestinationCode),
    [Month]             tinyint         NOT NULL CONSTRAINT CK_ClimateMonthly_Month CHECK ([Month] BETWEEN 1 AND 12),
    AvgHighF            decimal(5,1)    NOT NULL,
    AvgLowF             decimal(5,1)    NOT NULL,
    AvgPrecipitationIn  decimal(6,2)    NOT NULL,
    AvgRainyDays        decimal(4,1)    NOT NULL,
    RainyDayThresholdIn decimal(4,2)    NOT NULL,
    FirstYear           smallint        NOT NULL,
    LastYear            smallint        NOT NULL,
    YearsCounted        tinyint         NOT NULL,
    ProviderCode        varchar(30)     NOT NULL CONSTRAINT FK_ClimateMonthly_ApiProvider REFERENCES dbo.ApiProvider (ProviderCode),
    ApiRequestLogId     bigint          NULL CONSTRAINT FK_ClimateMonthly_ApiRequestLog REFERENCES dbo.ApiRequestLog (ApiRequestLogId),
    ComputedAtUtc       datetime2(0)    NOT NULL,
    CONSTRAINT PK_ClimateMonthly PRIMARY KEY (DestinationCode, [Month])
);
