# Roadmap

*Last updated: 2026-12-01*

| Phase | Status | Goal |
|---|---|---|
| **1. Research and feasibility** | ✅ Complete (2026-11-30) | Prove that data is obtainable and affordable |
| **2. Proof of concept (free tiers)** | ✅ Complete (2026-12-01). **GO approved** (D-013). See `docs/POC_RESULTS.md` | Measure real data quality and request counts |
| **3. Foundation** | ▶ In progress: pipeline, database, adapters and tests built 2026-12-01 (D-014); AI client and destination seed next | Solution skeleton, config, DB, provider pipeline, budget guard |
| 4. Flight discovery MVP | ⏸ | Funnel Tiers 0–3, price history, opportunity detection, dashboard |
| 5. Lodging + weather | ⏸ | Lodging checks for opportunities; climate filters |
| 6. AI layer | ⏸ | NL queries, ranking explanations, preference learning |
| 7. Points and miles | ⏸ | Seats.aero / Rooms.aero, cents-per-point valuation |
| 8. Extras | ⏸ | Activities, advisories, FX, alerts, itineraries, history |
| 9. Commercial readiness | ⏸ | Licensed providers, multi-user, legal review |

---

## Phase 2: Proof of concept (recommended next step)

**Scope:** a throwaway console app. It is not the real application.

**Budget:** $0 for data (free tiers only), plus about $1–5 in AI credits.

**Language:** a C# .NET 10 console app (the stack is decided, D-004), so the provider adapter code can carry over into Phase 3.

**Approval needed:** creating the free accounts.

**Experiments**
| # | Experiment | Provider | Free allowance used | Answers |
|---|---|---|---|---|
| ~~P1~~ | ~~"Anywhere" sweep via Travelpayouts~~ | Dropped: access denied (50k traffic requirement) | — | — |
| P2 | Explore by region × 1-week and 2-week trips | SerpApi Travel Explore | ~20 of 250 | Destination discovery quality |
| P3 | Calendar for 10 routes (incl. DAL–Southwest routes) | SearchApi trial | ~20 of 100 | C2, C5 |
| P4 | Verify the 10 cheapest calendar results with live itinerary calls | SearchApi / SerpApi | ~20 | C3, C4 |
| P5 | Cheapest-dates for the same 10 routes | Ignav (if terms are OK) | ~20 of 1,000 | Price agreement with Google data |
| P6 | Hotel rates for 3 destinations × 2 date pairs | LiteAPI sandbox + SearchApi Google Hotels | ~12 | C6, C7 |
| P7 | Climate normals for 20 destinations | Open-Meteo | Free | C9 |
| P8 | NL request → JSON criteria; rank 20 candidates with explanations | Claude Haiku 5.5 / Sonnet 5.5 | <$1 | AI fitness and cost per run |

**Deliverable:** `docs/POC_RESULTS.md`, covering measured request counts, price agreement between sources, coverage gaps, and a revised cost model. It ends with a go/no-go on the provider mix.

**Exit criteria:** at least one flight source and one lodging source confirmed usable for Dallas routes, and real request counts within the budget model.

## Phase 3: Foundation (after stack approval)
**Progress 2026-12-01** (D-014). Every provider is disabled in config; the only live calls so far are the free smoke test below.
- ✅ Solution structure: Web, Worker, Core (domain), Providers, Data, Ai, Tests (Core, Providers, Data)
- ✅ Secrets via environment variables (names in config, values never); shared settings in `src/appsettings.Shared.json`; `config/appsettings.example.json` in sync
- ✅ `ApiProvider` (cost estimate + retention rule per provider), `ApiRequestLog`, `AiRequestLog`, `ResponseCache`, `vw_ProviderSpendThisMonth` (`db/migrations/0001`)
- ✅ Provider pipeline (`ProviderGateway`): kill switch, de-dup cache, 429 breaker shared across processes via the log, repeated-failure breaker, provider + global $ caps, daily/monthly request caps, pacing, retries with backoff + jitter (5xx/408/timeouts only), secret masking of URLs **and bodies**, every attempt logged with estimated cost, "no results" billed
- ✅ Database schema from real POC payloads: `Destination`, `FareObservation`, `FlightOfferObservation`, `FlightPriceInsight`, `LodgingObservation`, `ClimateMonthly` (`db/migrations/0002`)
- ✅ Adapters: SearchApi (calendar, live flights, Google Hotels), Ignav (cheapest dates), SerpApi (Explore), Open-Meteo (archive)
- ✅ Worker: migrations at startup + nightly retention purge (no searches). Web: **API usage** page
- ✅ Tests: 42 unit tests (parsers on synthetic fixtures, gateway behavior, rules, AI client) + 8 SQL Server tests (`WS_TEST_SQL`)
- ✅ **Ai project:** `ILlmClient` (official Anthropic SDK; Haiku 5.5 default, Sonnet 5.5 reasoning) writing `AiRequestLog` with verified prices, AI and global caps, disabled by default (D-015). 13 unit tests with a fake sender; **no live AI call made yet**
- ✅ Curated `Destination` list seeded with the POC's 20 destinations (`db/migrations/0003`); add or change destinations with new scripts
- ✅ Live smoke test (owner OK, 2026-12-01): `tools/WanderSignal.SmokeTest` made 7 free calls through the gateway (4 SearchApi trial, 1 Ignav, 1 SerpApi, 1 Open-Meteo); every adapter parsed and saved real data, the repeated calendar call was a cache hit, and no key reached the database. SearchApi trial now ≈ 67 searches left
- ⬜ Run the Worker as a Windows Service and the Web app under IIS (D-011)
- ⏸ LiteAPI adapter: waits for B6/C6

## Dependencies
- Phase 2 → owner approval of free accounts ✅
- Phase 3 → POC results ✅ and GO decision (D-013 ✅); stack decided (D-004 ✅)
- Phase 4 paid sweeps → owner reads SearchApi terms (B1) and approves the SearchApi Developer plan ($40/month)
- Phase 4 → D-007 data-risk decision
- Phase 4 alerts → SMS provider choice (OPEN_QUESTIONS A7)
- Phase 7 → Seats.aero subscription approval (deferred, D-010)
