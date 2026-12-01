# WanderSignal

An AI-assisted personal travel concierge. It watches flights, lodging, weather and award availability from Dallas (DFW/DAL) and brings up exceptional trip opportunities that match your interests, without you having to pick a destination first.

## Status
**Phase 3: Foundation, in progress** (see `docs/ROADMAP.md`). The provider pipeline (budget caps, cache, retries, circuit breaker, cost log), the SQL Server schema, the provider adapters, the AI client (Anthropic) and the tests are built, and each adapter has passed a live test on free allowances. All providers and AI are **disabled** in configuration, and no scheduled searches exist yet. Paid sweeps wait for Phase 4 approval.

**Headline finding:** a personal version is **feasible at about $45/month** (or about $5–30 on a leaner pay-per-use mix). The binding constraints are provider licensing and data quality, not cost. See `docs/API_RESEARCH.md` and `docs/API_COST_ANALYSIS.md`.

## Documentation
| Document | Contents |
|---|---|
| [CLAUDE.md](CLAUDE.md) | Standing project rules for AI-assisted development |
| [docs/PROJECT_VISION.md](docs/PROJECT_VISION.md) | Vision, traveler profile, modules, role of AI |
| [docs/API_RESEARCH.md](docs/API_RESEARCH.md) | Provider-by-provider research (verified 2026-11-30) |
| [docs/API_COMPARISON.csv](docs/API_COMPARISON.csv) | Comparison matrix for Excel |
| [docs/API_COST_ANALYSIS.md](docs/API_COST_ANALYSIS.md) | Cost scenarios and cost-control strategy |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Proposed architecture and stack options |
| [docs/DECISIONS.md](docs/DECISIONS.md) | Decision log |
| [docs/ROADMAP.md](docs/ROADMAP.md) | Phases and proof-of-concept plan |
| [docs/OPEN_QUESTIONS.md](docs/OPEN_QUESTIONS.md) | Unknowns, licensing issues, blockers |

## Repository layout (current)
```
CLAUDE.md, README.md, .gitignore
WanderSignal.slnx                 ← C# solution (.NET 10)
src/                              ← Core, Providers, Data, Ai, Web, Worker
tests/                            ← xUnit test projects
db/migrations/                    ← DbUp SQL migration scripts
config/appsettings.example.json   ← configuration shape, placeholders only
docs/                             ← all research and planning docs
poc/                              ← Phase 2 proof-of-concept console app (reference only)
```

## Setup
Requirements: .NET 10 SDK and SQL Server (the default connection string uses `localhost` with Windows authentication).

1. **API keys** are environment variables, never config files. Run `tools\Set-WanderSignalKeys.ps1` once. Config holds only the variable *names*.
2. **Settings:** shared defaults are in `src/appsettings.Shared.json`. For personal overrides, put only the changed settings in `appsettings.Local.json` next to the app (git-ignored). `config/appsettings.example.json` documents every setting.
3. **Database:** starting the Web app or the Worker creates the `WanderSignal` database and applies `db/migrations/*.sql` (`Database:MigrateOnStartup`).
4. **Build and test:** `dotnet build WanderSignal.slnx`, then `dotnet test WanderSignal.slnx`. The SQL Server tests are skipped unless `WS_TEST_SQL` is set to a connection string for a database whose name ends in `_Test`. That database is dropped and rebuilt on each run.
5. **Run:** `dotnet run --project src/WanderSignal.Web`, then open **API usage** for month-to-date calls and estimated cost per provider.
6. Providers are **disabled by default** (`Providers:<Name>:Enabled`). There is a global kill switch (`Budget:KillSwitchAllProviders`), and every provider has caps. Background searches are off (`Search:BackgroundSearchEnabled=false`).
7. **Live smoke test (makes real calls, free allowances only; ask before running):** `dotnet run --project tools/WanderSignal.SmokeTest -- --confirm`. It makes one call per adapter through the normal pipeline, so each call is logged and capped.

## Principles
- AI interprets, ranks and explains. **It never invents prices or availability.**
- Every external call is logged, priced and budget-capped.
- Providers are swappable behind interfaces.
- Provider data retention and terms are respected.
