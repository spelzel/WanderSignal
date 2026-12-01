# Architecture — Proposed (not finalized)

*Last updated: 2026-11-30. Status: **stack accepted (D-004)**: C# / .NET 10 LTS, ASP.NET Core Razor Pages, Worker Service, SQL Server with Dapper + DbUp, Bootstrap 5. §2 keeps the options analysis for the record.*

## 0. Planned solution layout
```
src/
  WanderSignal.Web/          Razor Pages UI (IIS)
  WanderSignal.Worker/       Background collectors and scheduler (Windows Service)
  WanderSignal.Core/         Domain models, interfaces, scoring, opportunity detection (no I/O)
  WanderSignal.Providers/    One adapter per external API + resilience/cost pipeline
  WanderSignal.Data/         Dapper repositories
  WanderSignal.Ai/           ILlmClient (Anthropic), prompts, structured outputs
db/migrations/               Versioned .sql scripts (DbUp)
tests/
  WanderSignal.Core.Tests/
  WanderSignal.Providers.Tests/   Recorded JSON fixtures, no live calls
```

## 1. Logical architecture

The modules are the same whichever language or UI framework is chosen.

```
                 ┌──────────────────────────────────────────────┐
                 │                 Web UI                       │
                 │  dashboard · opportunities · prefs · NL query│
                 └───────────────┬──────────────────────────────┘
                                 │
                 ┌───────────────▼──────────────────────────────┐
                 │          Application services                │
                 │  Opportunity detection · Scoring · Prefs     │
                 │  Notifications · Budget guard                │
                 └──┬──────────────┬───────────────┬────────────┘
                    │              │               │
     ┌──────────────▼───┐  ┌───────▼────────┐  ┌───▼──────────────┐
     │ Data collection  │  │  AI services   │  │  Persistence     │
     │ (scheduled jobs) │  │ NL→criteria,   │  │ SQL Server       │
     │ planner + queue  │  │ rank, explain, │  │ + retention      │
     └──────┬───────────┘  │ review summary │  │   purge job      │
            │              └───────┬────────┘  └──────────────────┘
     ┌──────▼──────────────────────▼────────────────────────────┐
     │        Provider adapters (one per external API)          │
     │  IFlightPriceProvider · ILodgingProvider · IWeather...   │
     │  ILlmClient · IAwardProvider · IPoiProvider              │
     │  ── wrapped by: rate limiter · retry/backoff · circuit   │
     │     breaker · request log · cost meter · response cache  │
     └──────────────────────────────────────────────────────────┘
```

### Key components
| Component | Responsibility |
|---|---|
| **Provider adapters** | One class per API. Map provider JSON to **normalized models** (`FareQuote`, `LodgingOffer`, `ClimateNormal`, …). They hold no business logic. |
| **Provider pipeline** (`ProviderGateway`, built 2026-12-01, D-014) | Applied to every outbound call: kill switch / enabled → de-dup cache → circuit breaker → budget check → pacing → call → retry with backoff (transient errors only) → mask secrets → log request with cost → cache. Stored data follows the provider's retention rule (`ApiProvider.RetentionDays`, nightly purge). |
| **Search planner** | Decides *what* to query and *when*. It uses adaptive frequency (hot routes daily, cold routes weekly), seasonality windows and budget left. This component keeps costs predictable. |
| **Opportunity detector** | Deterministic: compares each quote with our stored history (percentile, z-score, % below median) and with absolute thresholds. Emits candidate `TravelOpportunity` rows. |
| **Scoring** | Deterministic weighted score (price anomaly, weather fit, interest match, lodging quality, points value). AI adds a qualitative layer and a short explanation on top. |
| **Verifier** | Before an opportunity is shown, re-prices it live (a paid call, rationed). |
| **AI services** | NL→JSON criteria (structured output), destination ideation, ranking explanations, review summaries. Batch API is used for non-urgent jobs. Prompts are versioned. |
| **Budget guard** | Per-provider and global monthly caps. A hard stop blocks calls when a cap is reached. Alerts at 80%. |
| **Retention purge** | A nightly job deletes or aggregates provider data that is past its permitted retention period. |

## 2. Technology options

### Option A: VB.NET + ASP.NET Web Forms on .NET Framework 4.8 (the existing template)
| Pros | Cons |
|---|---|
| The owner is fluent in it, so progress is fast at first | Web Forms is **legacy**: maintained on .NET Framework 4.8 but has no future feature development, and **cannot move to modern .NET** |
| Hosts on IIS as-is; SQL Server Agent can run jobs | Background work inside IIS is unreliable (app-pool recycles). It needs a separate Windows Service / console app plus Task Scheduler |
| The official Anthropic C# SDK targets .NET Standard 2.0, so it works on 4.8 | Many current SDKs and libraries (e.g., Polly v8 resiliency, newer HTTP tooling) target modern .NET first |
| | Hurts commercialization: harder to host cheaply on Linux/containers, a smaller hiring pool, and harder multi-tenant auth |

### Option B: C# + ASP.NET Core (Razor Pages or MVC) on .NET 10 LTS + Worker Service
| Pros | Cons |
|---|---|
| Current, supported LTS platform; runs on IIS **or** Linux/containers | Learning curve: dependency injection, `appsettings`/user-secrets, async everywhere, C# syntax |
| **Worker Service / `BackgroundService`** is the built-in model for scheduled collectors, separate from the web app | Razor Pages differs from Web Forms (no ViewState or server controls) |
| First-class `HttpClientFactory`, resilience (Polly), user-secrets, logging and configuration | |
| Razor Pages + Bootstrap 5 + a little JS is close to the owner's existing skills | |
| Best path to commercialization (identity, multi-tenant, cloud) | |

### Option C: Blazor (Server or Web App) on .NET 10
| Pros | Cons |
|---|---|
| Rich interactive UI in C# with minimal JavaScript; component model | Adds a second new paradigm (components, render modes, SignalR circuits) on top of ASP.NET Core |
| Good for dashboards and filters | More than this project's UI needs in Phase 2 |
| | **No VB.NET support for Razor/Blazor** |

### Option D: Hybrid, VB.NET class libraries + C# ASP.NET Core host
Modern .NET still compiles VB.NET class libraries, so the owner *could* write provider adapters and business logic in VB and keep the web layer in C#. This is possible, but it splits the codebase across two languages, and VB receives no new language features. It is useful only as a transitional crutch.

### Database
**SQL Server** fits on every option (owner expertise; Express or LocalDB is free for personal use). Use EF Core *or* Dapper. Dapper with hand-written SQL may suit an experienced SQL Server developer better. Decide this in Phase 2.

### Scheduling
- Options B/C: `BackgroundService` Worker (Windows Service), optionally with **Hangfire** (SQL Server storage, dashboard) or **Quartz.NET**.
- Option A: a separate console app run by Windows Task Scheduler / SQL Server Agent.

### UI
Bootstrap 5 remains a good fit (owner expertise, responsive). Add htmx or Alpine.js only if needed.

## 3. Preliminary recommendation (needs owner approval)

**Option B: C# + ASP.NET Core Razor Pages on .NET 10 LTS, plus a separate Worker Service, SQL Server, Bootstrap 5.**

Reasoning: the core of this system is **background data collection and provider integration**, and modern .NET is much better at that (Worker Service, HttpClientFactory, resilience, user-secrets, DI-friendly provider swapping). Razor Pages keeps the UI model simple and close to page-based Web Forms thinking, which avoids the extra learning load of Blazor. It also avoids a dead end if the project is commercialized.

Consequence: the empty Web Forms template in the repo root would be retired. It contains no code, so nothing is lost.

## 4. Cross-cutting requirements (all options)
- Secrets via user-secrets / environment variables; `config/appsettings.example.json` documents the shape.
- Per-provider rate limiter, retry with exponential backoff and jitter (429/5xx only), and circuit breaker.
- `APIRequestLog` and `AIRequestLog` written for **every** call, with estimated cost.
- Global and per-provider monthly caps with a hard stop; background search off by default.
- Provider-specific retention metadata drives the purge job.
- All provider adapters are behind interfaces and covered by contract tests using recorded fixtures (no live calls in tests).
