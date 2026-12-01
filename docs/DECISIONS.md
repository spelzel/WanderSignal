# Decision Log

Format: ID · Date · Status (Accepted / Proposed — awaiting owner / Superseded) · Decision · Alternatives · Rationale.

---

## D-001 · 2026-11-30 · Accepted
**Research and validate data acquisition before building the application.**
- *Alternatives:* build the UI and database first, then plug in data.
- *Rationale:* data availability and licensing determine feasibility and the data model. The research confirmed this: several "obvious" providers (Amadeus Self-Service, Skyscanner, Kiwi, Hotellook) turned out to be unavailable.

## D-002 · 2026-11-30 · Accepted
**AI never produces factual travel data. All prices and availability come from identifiable providers.**
- *Rationale:* owner requirement; it also avoids hallucinated deals. Every opportunity shown records the provider and time it came from.

## D-003 · 2026-11-30 · Accepted
**All external providers sit behind interfaces and normalized models (provider abstraction).**
- *Rationale:* turnover in this market is high. Amadeus Self-Service, Hotellook and Tequila public access all closed within about two years. Replacing a provider must be a localized change.

## D-004 · 2026-11-30 · **Accepted**
**Technology stack.** The owner delegated this choice to Claude, which will do the development. Chosen stack:

| Layer | Choice |
|---|---|
| Language / runtime | **C# on .NET 10 LTS** |
| Web UI | **ASP.NET Core Razor Pages + Bootstrap 5** (light JS; htmx only if needed) |
| Background processing | **.NET Worker Service** (`BackgroundService`) running as a Windows Service, with a DB-backed job/schedule table. No Hangfire or Quartz until it is needed |
| Data access | **Dapper + hand-written SQL** |
| Schema changes | **Versioned `.sql` migration scripts (DbUp)** |
| Database | **SQL Server** (Express / LocalDB for dev) |
| HTTP resilience | `HttpClientFactory` + `Microsoft.Extensions.Http.Resilience` (Polly): retry, circuit breaker, timeouts |
| Configuration and secrets | `appsettings.json` + user-secrets (dev) + environment variables (prod) |
| AI | Official `Anthropic` NuGet SDK behind `ILlmClient` |
| Tests | xUnit, with recorded JSON fixtures for provider adapters (no live calls in tests) |
| Hosting | Owner's Windows machine: IIS (web) + Windows Service (worker). Linux or cloud remain possible later |

- *Alternatives rejected:*
  - **VB.NET Web Forms / .NET Framework 4.8:** legacy and cannot move to modern .NET; poor fit for background services.
  - **Blazor:** extra paradigm and complexity the UI doesn't need.
  - **EF Core:** viable, but Dapper keeps the SQL explicit and reviewable for an owner who is an experienced SQL Server developer.
  - **VB class libraries + C# host:** splits the codebase across two languages.
- *Rationale:*
  - The system's core is scheduled data collection and provider integration, which modern .NET does much better.
  - C# reads naturally for a VB.NET developer.
  - Razor Pages is page-based like Web Forms, so it is easy to follow.
  - Dapper and plain SQL match the owner's strongest skill, so the owner can review and maintain the data layer.
  - Everything runs on the IIS / Windows setup the owner already knows.
- *Impact:* when implementation begins, the empty VB.NET Web Forms template (`WanderSignal.sln`, `.vbproj`, `Web*.config`, `My Project/`, `bin/`, `obj/`, `packages/`) will be replaced by the new solution. It contains no application code. *(Done 2026-12-01: template removed; `WanderSignal.slnx` is the only solution.)*

## D-005 · 2026-11-30 · Proposed
**Exclude these providers from Phase 2.**

| Provider | Reason |
|---|---|
| Amadeus Self-Service | Decommissioned |
| Skyscanner | Individuals and low-traffic sites are ineligible |
| Kiwi Tequila | Invitation-only |
| Sabre / Travelport | Contracts required |
| Duffel | Its ToS forbids metasearch use; built around bookings |
| Booking.com Demand / Expedia Rapid / Airbnb | Partner contracts required |
| Hotellook | Discontinued |
| Travelpayouts / Aviasales Data and Search APIs | **Owner signup 2026-11-30:** requires 50,000 traffic; no Data API access |
| Tripadvisor Content | Prohibits AI/ML use and derivative works |
| Unofficial Python Google scrapers and RapidAPI Booking wrappers | Terms-of-service violations; brittle |

Revisit Booking.com, Expedia and Skyscanner only if the project becomes commercial with real traffic.

## D-006 · 2026-11-30 · Proposed
**Tiered discovery funnel:** "anywhere" exploration (SerpApi Travel Explore) → calendar per promising route → live verification → lodging → AI ranking. *(Revised 2026-11-30: the free Travelpayouts cached tier was removed because access was denied.)*
- *Alternatives:* brute-force point searches. That costs about $4,000+/month (see the cost analysis).
- *Rationale:* it is the only design that covers 30–100 destinations within about $50/month.

## D-007 · 2026-11-30 · **Accepted (Option 1)**. The owner confirmed that Google-sourced data is fine for the personal phase.
**Risk posture on Google-sourced data (SearchApi / SerpApi).** These intermediaries scrape Google Flights and Google Hotels, which Google offers no API for.
- *Option 1 (recommended for the personal phase):* accept it for personal, non-commercial use, behind the provider abstraction. Before any commercialization, re-evaluate and plan to migrate to licensed sources (Booking, Expedia, Skyscanner or KAYAK partner programs, or paid legal-shield tiers).
- *Option 2:* avoid them. Use only Travelpayouts (cached) + Ignav/Ktemia (terms unknown) + LiteAPI. This gives lower coverage and confidence, and Ignav and Ktemia have unclear provenance anyway.
- *Note:* the owner prohibited scraping that violates a site's terms. These intermediaries do the scraping as a commercial service, and their legal posture is their own. Whether that is acceptable is the owner's call.

## D-008 · 2026-11-30 · Proposed
**LLM provider: Anthropic Claude as primary, behind an `ILlmClient` interface** (OpenAI as an alternative).
- *Rationale:*
  - Comparable prices.
  - The official C# SDK targets .NET Standard 2.0, so it works on any stack option.
  - The Batch API and prompt caching fit the background workloads.
  - Haiku 5.5 is very cheap ($0.10 / $0.50 per MTok) for extraction; Sonnet 5.5 handles ranking and explanations.
- *Default models:* Haiku 5.5 (parsing and extraction), Sonnet 5.5 (ranking and explanation), Opus 5.5 (occasional itineraries).

## D-010 · 2026-11-30 · Accepted
**Seats.aero (points and miles) is deferred.** The owner decided not to subscribe yet. The points and miles module stays on the roadmap as Phase 7, with no spend until it is approved.

## D-011 · 2026-11-30 · Accepted
**Hosting and notifications.**
- The app runs on the **owner's Windows PC**: IIS for the web dashboard, plus a Windows Service for the worker.
- Notifications go out by **text message (SMS) and the dashboard**.
- The SMS provider is still to be chosen (OPEN_QUESTIONS A7). Because the PC may be off or asleep, the worker must catch up on missed schedules at startup, and it must never run a "burst" of searches that exceeds the budget.

## D-012 · 2026-11-30 · Accepted
**Phase 2 proof of concept is approved, using free accounts only.** The owner creates the accounts themselves and stores the keys as user environment variables. Keys are never pasted into chat or committed. See `docs/POC_SETUP.md`.

## D-013 · 2026-12-01 · **Accepted** (owner approved 2026-12-01)
**Phase 2 go/no-go: GO to Phase 3, with SearchApi as the primary flight and lodging source.** Based on `POC_RESULTS.md`.
- **Roles:** SearchApi (calendar, live flights, Google Hotels) primary · SerpApi Explore (free) for discovery ideas alongside a curated destination list · Ignav as backup and for fast re-checks · Open-Meteo for climate (computed once, stored) · Claude Haiku 5.5 to interpret / Sonnet 5.5 to rank · LiteAPI pending B6/C6.
- **Not used:** SerpApi's calendar (rejects multi-airport searches, one stay length per call).
- **Expected cost:** ≈ $43–46/month (`API_COST_ANALYSIS.md` §10).
- **Conditions before Phase 4 paid sweeps:** owner reads SearchApi's terms (B1); owner approves the SearchApi Developer plan ($40/month); LiteAPI prices are not shown as real prices until B6/C6 are answered.

## D-014 · 2026-12-01 · Accepted (Claude, under D-004's delegation)
**Phase 3 provider pipeline and storage design.**
- *One gateway for every external call* (`ProviderGateway`), in this order: kill switch / enabled / key present → de-dup cache → circuit breaker → budget guard → pacing → send with retries → mask → log → cache. **Cache comes before the budget check** (a cache hit is free and makes no external call); ARCHITECTURE.md's list had budget first.
- *Where settings live:* provider **facts** (cost estimate, retention rule and its status) are rows in `dbo.ApiProvider`, seeded by migration, so SQL can join on them (purge, usage view). **Operational limits** (enabled, caps, pacing, cache window, retries, timeouts) are in `appsettings.Shared.json` so the owner can change them without SQL.
- *Keys:* config holds only the **name** of each environment variable (`WS_SEARCHAPI_KEY`, …), never the value. The key is added only to the outgoing request; cache keys and logs are built from the key-free request, and every URL, body and error is masked before storage.
- *Billing rule:* any 2xx response is billable, including "no results" bodies (POC P3/P6). Retries happen only for 5xx/408/timeouts/network errors. A 429 is never retried. It pauses the provider for `RateLimitCooldownMinutes`, and because the pause is also read from `ApiRequestLog`, a 429 seen by the Worker pauses the Web app too.
- *Months are UTC calendar months* for all caps and the usage page.
- *SearchApi retention is provisional at 31 days* until the owner reads its terms (B1); the purge enforces it. SerpApi and Ignav have no limit for personal use (owner read their terms). Open-Meteo is marked Unverified, and only our computed monthly averages are stored.
- *Test fixtures are synthetic* (real shape, fake values), because real provider payloads stay out of git.
- *Migrations:* DbUp applies `db/migrations/*.sql` at Web/Worker startup when `Database:MigrateOnStartup` is true. SQL Server tests rebuild a `*_Test` database from the same scripts.

## D-015 · 2026-12-01 · Accepted (Claude, under D-004's delegation)
**AI client (`ILlmClient`, Anthropic).**
- *Official Anthropic C# SDK* (NuGet `Anthropic` 13.16.0), wrapped behind `IAnthropicSender` so budget and logging logic is unit-tested without live calls. All app code uses `ILlmClient` only.
- *Two tiers:* Default = Claude Haiku 5.5 at effort `low`; Reasoning = Claude Sonnet 5.5 at effort `medium` (models per D-013; effort is configurable). Thinking is left at the model default (adaptive); effort controls how much it thinks.
- *Off by default* (`Ai:Enabled = false`), and the global kill switch also stops AI.
- *Cost:* prices per model are in config (`Ai:Models`), verified 2026-12-01 against the official pricing page, including Haiku 5.5's 5× price for prompts over 100K tokens. A model with no configured price is **blocked**, because its cost couldn't be measured. Cost is computed from the token counts the API reports and written to `dbo.AiRequestLog` with every call, blocked and failed ones included. Prompt and answer text are **not** stored.
- *Caps:* `Ai:MonthlyCapUsd` and the global `Budget:MonthlyCapUsd` both count this call's worst-case output cost before sending. **The global cap now counts AI + provider spend** in both the AI client and `ProviderGateway`.
- *Retries:* the SDK's own (`Ai:MaxRetries`, default 2) for 429/5xx/connection errors, honoring `retry-after`. This differs from the provider gateway's never-retry-429 rule, because Anthropic's SDK and docs recommend it. One log row per logical call.
- *Refusals* (`stop_reason = refusal`) return no text and are logged as `Refused`. Server-side refusal fallbacks (a beta feature) are **not** enabled. The prompts here are travel planning, so this is unlikely to matter; revisit if refusals appear in the log.

## D-009 · 2026-11-30 · Proposed
**AI review analysis is limited to sources whose terms allow it.**
- Tripadvisor's terms prohibit AI use.
- Google Places prohibits storing reviews and creating derived content.
- Booking.com reportedly needs written approval.
- In the meantime, rely on aggregate ratings and category breakdowns, plus property descriptions whose terms permit processing (to be confirmed per provider).
