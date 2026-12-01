# Roadmap

*Last updated: 2026-12-01*

| Phase | Status | Goal |
|---|---|---|
| **1. Research and feasibility** | ✅ Complete (2026-11-30) | Prove that data is obtainable and affordable |
| **2. Proof of concept (free tiers)** | ✅ Complete (2026-12-01). **GO approved** (D-013). See `docs/POC_RESULTS.md` | Measure real data quality and request counts |
| **3. Foundation** | ▶ Approved 2026-12-01 (D-013) | Solution skeleton, config, DB, provider pipeline, budget guard |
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
- Solution structure: Web, Worker, Core (domain), Providers, Data, Tests
- Secrets via user-secrets / environment; example config
- `APIProvider`, `APIRequestLog`, `AIRequestLog`, budget tables; retention metadata per provider
- Provider pipeline: rate limiter, retry with backoff, circuit breaker, de-dup cache, cost meter
- Database schema designed from real POC payloads (not before)

## Dependencies
- Phase 2 → owner approval of free accounts ✅
- Phase 3 → POC results ✅ and GO decision (D-013 ✅); stack decided (D-004 ✅)
- Phase 4 paid sweeps → owner reads SearchApi terms (B1) and approves the SearchApi Developer plan ($40/month)
- Phase 4 → D-007 data-risk decision
- Phase 4 alerts → SMS provider choice (OPEN_QUESTIONS A7)
- Phase 7 → Seats.aero subscription approval (deferred, D-010)
