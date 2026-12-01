# CLAUDE.md — WanderSignal

Persistent instructions for Claude Code sessions on this project.

## What this project is
WanderSignal is an AI-assisted personal travel concierge. It discovers exceptional flight and lodging opportunities from DFW/DAL using the owner's preferences, flexible dates and budget, so the owner does not need to name a destination first. It is personal use first, and the architecture must leave room for commercialization later. See `docs/PROJECT_VISION.md`.

## Current phase
**Phase 3: Foundation** (approved 2026-12-01, D-013). Build the C# solution skeleton, configuration, provider pipeline (rate limiting, retries, 429 circuit breaker, de-dup cache, cost logging, budget caps) and the database, with the schema designed from the real POC payloads in `poc/data/raw/`. **Do not run paid sweeps or start Phase 4** until the owner has read SearchApi's terms (B1) and approved the SearchApi Developer plan ($40/month). Provider roles and lessons learned are in `docs/POC_RESULTS.md` (go/no-go section). Current status lives in `docs/ROADMAP.md`. Open items live in `docs/OPEN_QUESTIONS.md`.

## Hard rules
- **Never invent travel data.** Prices, availability, savings and history must come from an identifiable provider, or from our own stored provider data. AI is for interpretation, ranking, explanation and personalization only.
- **Never invent API facts.** Endpoints, pricing, limits and licensing must be verified against official sources. Label each fact Verified / Marketing claim / Estimate / Unverified / Contact provider, with source URL and date.
- **No paid API requests, paid accounts or subscriptions without the owner's explicit approval.**
- **No scraping in violation of a site's terms of service.** Unofficial Google Flights/Booking scrapers are not acceptable as primary data sources.
- **Never hardcode or commit secrets.** Use environment variables / .NET user secrets. Keep `config/appsettings.example.json` (placeholders only) in sync with the real config shape.
- **A stored price is never "current".** Store prices as totals with traveler count, `observed_at` and a status (indicative vs. live-verified). Re-confirm with a live search or the booking link before alerting or recommending action.
- **Respect provider retention limits.** Never store provider data beyond its permitted cache/retention period. Record the retention rule per provider.
- **Track cost from day one.** Every external call is logged (`APIRequestLog` / `AIRequestLog` concept) with estimated cost. Configurable monthly spending caps must block calls once reached.
- **No uncontrolled background jobs.** Every scheduled search has a frequency, a cap and a kill switch.
- Use conventional code for filtering, math, comparisons and DB work. Pre-filter before sending anything to an LLM.
- Avoid unnecessary architectural complexity. Record significant decisions in `docs/DECISIONS.md`.

## Technology stack (decided, D-004)
The owner delegated stack choice to Claude, and Claude does the development:
- C# on .NET 10 LTS
- ASP.NET Core Razor Pages + Bootstrap 5
- Worker Service for background jobs
- SQL Server with **Dapper + hand-written SQL**, and **DbUp** migration scripts
- xUnit tests

Keep the code readable for an experienced VB.NET / SQL Server developer:
- prefer explicit, conventional code over clever abstractions
- keep SQL in plain view
- briefly explain any modern .NET idioms in PR or commit summaries

Solution layout: see `docs/ARCHITECTURE.md` §0.

## Engineering standards (for when implementation begins)
- Providers behind interfaces (e.g., `IFlightPriceProvider`, `ILodgingProvider`, `IWeatherProvider`, `ILlmClient`) and normalized into provider-neutral models.
- Rate limiting per provider; retries with exponential backoff and jitter for transient errors only (429/5xx/timeouts); circuit breaker on repeated failures.
- Request de-duplication: identical queries within a provider's cache window return stored results.
- Structured logging of API usage and failures.

## Owner background
Experienced in VB.NET, ASP.NET Web Forms, .NET Framework 4.8, SQL Server, REST, JavaScript/jQuery, Bootstrap 5, VS 2022, IIS, SQL Server Agent. Open to modern .NET if the benefits are meaningful. Explain trade-offs clearly; don't assume knowledge of newer .NET idioms without a brief explanation.

## Repository notes
- **The C# solution is `WanderSignal.slnx`** (.NET 10 solution format): `src/` (Core, Providers, Data, Ai, Web, Worker), `tests/` (Core.Tests, Providers.Tests, Data.Tests), `db/migrations/`.
- **Every external call goes through `ProviderGateway`** (`src/WanderSignal.Providers/Pipeline/`); never call a provider with a raw HttpClient. Design: D-014. Shared non-secret settings: `src/appsettings.Shared.json` (linked into Web and Worker, with `src/SharedHostSetup.cs`); keep `config/appsettings.example.json` in sync.
- **Every AI call goes through `ILlmClient`** (`src/WanderSignal.Ai/`, D-015): it checks `Ai:Enabled`, the kill switch, a configured price and the caps, then logs to `AiRequestLog`. Never construct an `AnthropicClient` elsewhere. Model prices live in `Ai:Models`; update them from the official pricing page when models change.
- **`tools/WanderSignal.SmokeTest` makes LIVE provider calls** (one per adapter, free allowances, enabled in memory only). Run it only with the owner's OK; it spends SearchApi trial searches.
- **Tests make no live calls.** Provider fixtures in `tests/WanderSignal.Providers.Tests/Fixtures/` are synthetic (real shape, fake values); never commit real provider payloads. SQL Server tests run only when `WS_TEST_SQL` points at a `*_Test` database (it is dropped and rebuilt). Local dev database: `WanderSignal` on `localhost` (SQL Server 2022 Developer); the owner's other databases on that instance must not be touched. Build with `dotnet build WanderSignal.slnx` (or just `dotnet build` from the root). In Visual Studio, open `WanderSignal.slnx` (needs a version that supports .NET 10).
- The empty VB.NET Web Forms template that originally sat in the root was removed on 2026-12-01 (it had no application code).
- `poc/WanderSignal.Poc/` is the throwaway Phase 2 console app (kept for reference and re-runs; its `poc/data/` is git-ignored and holds raw provider responses).
- **Git:** local repository, branch `main` (initialized 2026-12-01; first commit pushed to `origin` = github.com/spelzel/WanderSignal on 2026-12-01). **Use the owner's personal git identity, set locally in this repo, never the global `jrmdevelopment` / JRM identity**, and push only to the owner's personal remote. `.gitignore` excludes secrets, `bin/`, `obj/`, `.vs/`, `packages/`, `poc/data/` and `poc/results/` (provider data).

## Documentation map
| File | Purpose |
|---|---|
| `README.md` | Overview, status, setup |
| `docs/PROJECT_VISION.md` | Vision and long-term functionality |
| `docs/API_RESEARCH.md` | Provider research findings |
| `docs/API_COMPARISON.csv` | Provider comparison matrix (Excel) |
| `docs/API_COST_ANALYSIS.md` | Cost model and optimization |
| `docs/ARCHITECTURE.md` | Proposed architecture and stack options |
| `docs/DECISIONS.md` | Decision log |
| `docs/ROADMAP.md` | Phases and milestones |
| `docs/OPEN_QUESTIONS.md` | Unknowns, licensing concerns, blockers |

Keep these updated as the project progresses.
