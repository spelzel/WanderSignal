# Database migrations (DbUp)

Versioned, hand-written SQL Server scripts, applied in name order by DbUp (D-004).

- Name scripts `NNNN_Description.sql`, e.g. `0003_SeedDestinations.sql`. **Never edit a script after it has run anywhere; add a new one.** DbUp records applied scripts in `dbo.SchemaVersions`.
- Plain T-SQL only. Keep each script focused on one change. `GO` separates batches (needed before `CREATE VIEW`).
- The schema is designed from the real provider payloads saved during the proof of concept (`poc/data/raw/`).
- The scripts are copied next to the Web and Worker apps at build time (`WanderSignal.Data.csproj`) and applied at startup when `Database:MigrateOnStartup` is `true`. The database is created if it does not exist.

| Script | Contents |
|---|---|
| `0001_ProviderPipeline.sql` | `ApiProvider` (cost estimate, retention rule; seeded), `ApiRequestLog`, `AiRequestLog`, `ResponseCache`, `vw_ProviderSpendThisMonth` |
| `0002_TravelObservations.sql` | `Destination`, `FareObservation`, `FlightOfferObservation`, `FlightPriceInsight`, `LodgingObservation`, `ClimateMonthly` |
| `0003_SeedDestinations.sql` | The 20 POC destinations as the starting curated list (coordinates, flight airport, lodging search text) |

**Changing a provider fact** (for example SearchApi's retention after the owner reads its terms, B1): add a new script with an `UPDATE dbo.ApiProvider ...`. Don't edit `0001`.
