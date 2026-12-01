# API Cost Analysis — Preliminary

*Last updated: 2026-12-01. **§10 replaces §3–§5 and §9 with figures based on POC measurements** (`POC_RESULTS.md`). Sections 1–9 are kept as the original pre-POC estimate.*

## 1. Why a naive design is unaffordable

Brute-force searching every route, date and duration:

```
2 origins × 100 destinations × 60 departure dates × 3 trip lengths = 36,000 searches per sweep
Daily sweeps → ~1,080,000 searches/month
```

At SearchApi's $4 per 1,000 that is about **$4,300/month**; at SerpApi it is far more. **Point-by-point searching is not viable.** The design has to rely on (a) calendar and matrix endpoints that return many dates per call, (b) "anywhere" endpoints that return many destinations per call, and (c) a tiered funnel.

## 2. Recommended discovery funnel

> **Revised 2026-11-30:** Travelpayouts was removed (requires 50k traffic, no Data API access). Tier 0 is gone, so SerpApi Travel Explore is now the entry point. Its 250 free calls/month allow about two region sweeps per week (24 calls each, ~208/month). The paid-tier numbers below are unchanged, because Travelpayouts was free and only served as a pre-filter. Without it, Tier 2 routes are chosen from Explore results plus the watchlist instead.

```
Tier 1  FREE    SerpApi Google Travel Explore by region × trip length   (≤250/mo free, ~2 sweeps/week)
                → candidate destinations with indicative prices
Tier 2  PAID    Flight calendar per promising route (SearchApi or Ignav)
                → best date pairs, 200 combos per call
Tier 3  PAID    Live itinerary verification of the top N (google_flights)
                → only before showing / alerting
Tier 4  PAID/   Lodging check for verified opportunities only
        FREE    (LiteAPI free rates + Google Hotels for rentals/unique stays)
Tier 5  CHEAP   AI ranking + explanation over the pre-filtered shortlist (Batch API)
```

## 3. Assumptions

| Item | Assumption |
|---|---|
| Origins | DFW, DAL. The cost model assumes **2 separate calendar calls per route**, because multi-origin support on the calendar engine is unverified. If one call can cover both, the counts below halve |
| Calendar call | Covers one route, one window of about 20 outbound days × 10 return lengths (≤200 combinations) |
| Date windows | 1 window per destination per sweep (rotating months). Use 2 windows to double coverage |
| Tier 1 Explore | 8 regions × 3 durations = 24 calls per sweep, run weekly, so about 104/month (SerpApi free) |
| Tier 3 verification | 5 itineraries/day × 2 calls (round trip) ≈ **300/month** |
| Tier 4 lodging | 10 destinations/week × 2 date windows × 3 calls (list + 2 details) ≈ **260/month** |
| Ignav | 2 duration bands per route per sweep (cheapest-dates, 31 dates per call) |
| Month | 30 days; weekly ≈ 4.33 sweeps |

## 4. Flight calendar volume (Tier 2)

Calls per sweep = destinations × 2 origins × 1 window.

| Destinations | Daily | Every other day | Weekly |
|---|---|---|---|
| 30 | 1,800 | 900 | 260 |
| 50 | 3,000 | 1,500 | 433 |
| 100 | 6,000 | 3,000 | 867 |

Total monthly paid calls, adding Tier 3 (300) and Tier 4 Google Hotels (260):

| Destinations | Daily | Every other day | Weekly |
|---|---|---|---|
| 30 | 2,360 | 1,460 | 820 |
| 50 | 3,560 | 2,060 | 993 |
| 100 | 6,560 | 3,560 | 1,427 |

## 5. Monthly cost by scenario

### Option A: SearchApi Developer plan (flat $40 for 10,000 calls) ⭐ simplest
Every scenario above fits inside 10,000 calls/month, so the data cost is **a flat $40**. The 100-destination daily scenario with 2 windows (12,560) would **not** fit.

| Scenario | Flight + hotel data | AI | **Total** | + Seats.aero (optional) |
|---|---|---|---|---|
| 30 destinations, weekly | $40 *(or $25 on SerpApi Starter, since it is under 1k)* | $2–5 | **$27–45** | $40–58 |
| 50 destinations, every other day | $40 | $2–5 | **$42–45** | $55–58 |
| 100 destinations, daily | $40 | $3–6 | **$43–46** | $56–59 |

### Option B: Pay-per-use mix (Ignav + SerpApi free + LiteAPI free) ⭐ cheapest
Ignav calls per sweep = destinations × 2 origins × 2 duration bands, at $2 per 1,000. Add 300 verification calls ($0.60). Hotels use LiteAPI (free) and SerpApi Google Hotels (free tier, 250/month).

| Destinations | Daily | Every other day | Weekly |
|---|---|---|---|
| 30 | 3,600 calls → $7.80 | 1,800 → $4.20 | 520 → $1.64 |
| 50 | 6,000 → $12.60 | 3,000 → $6.60 | 867 → $2.33 |
| 100 | 12,000 → $24.60 | 6,000 → $12.60 | 1,733 → $4.07 |

Add AI ($2–6) → **total about $4–31/month** without awards, or about **$17–44** with Seats.aero.
⚠️ This option depends on Ignav's data provenance and accuracy, which are not verified yet. *(Its storage and caching guidance was confirmed by the owner on 2026-12-01: caching for hours and a personal price history are fine, as long as stored prices are re-confirmed live before acting.)*

### Option C: Free-only prototype
SerpApi free (250/month: Explore plus a few verifications) + LiteAPI free + Open-Meteo, with AI at about $1–2. **About $1–2/month.** This suits a proof of concept, but with Travelpayouts gone it covers only about 2 discovery sweeps per week and cannot verify fares at volume.

## 6. AI cost model (Anthropic, verified pricing 2026-11-30)

| Task | Model | Volume/month | Tokens (in / out) | Est. cost |
|---|---|---|---|---|
| Daily ranking + explanations of ~20 pre-filtered candidates | Sonnet 5.5 via **Batch** ($1 / $5 per MTok) | 30 runs | ~35k / 4k per run | ~$1.65 |
| Natural-language query → JSON criteria | Haiku 5.5 ($0.10 / $0.50) | 50 | 3k / 0.5k | ~$0.03 |
| Interactive "why this?" / comparisons | Sonnet 5.5 ($2 / $10) | 60 | 6k / 1k | ~$1.32 |
| Review / description summaries (only where licensing permits) | Haiku 5.5 Batch | 200 | 8k / 0.4k | ~$0.10 |
| Itinerary drafts | Opus 5.5 ($4 / $20) | 4 | 12k / 4k | ~$0.51 |
| **Total** | | | | **≈ $3.60** |

Newer Claude models' tokenizer produces about 30% more tokens for the same text, and the estimates include that. Prompt caching of the fixed traveler profile and system prompt (cache reads at 0.05–0.1× the input price) lowers costs further. **Recommended AI cap: $10/month.**

## 7. Fixed / optional costs

| Item | Cost |
|---|---|
| Seats.aero Pro (award flights + hotel awards API) | ~$12.99/month or $109.99/year (~$9.17/month) [secondary source] |
| Hosting | $0 on the owner's own Windows/IIS machine; ~$5–15/month for a small VPS or cloud host if needed later |
| SQL Server Express / LocalDB | $0 |
| Weather, geo, advisories, FX, NPS | $0 |

## 8. Cost-control strategies (to be built in)

1. **Use "anywhere" and calendar endpoints first.** One call should return many destinations or many dates.
2. **Funnel tiers.** Paid calls only run on routes that the free Tier 0 and Tier 1 flagged as promising, or that are on the watchlist.
3. **Adaptive frequency.** A route's check interval depends on its "heat":
   - hot (recent anomaly, upcoming travel window): daily
   - warm: every 3 days
   - cold: weekly or bi-weekly
   - out of season: monthly
4. **Seasonality pruning.** Skip routes whose destination climate fails the traveler's criteria for that month (Open-Meteo normals, free).
5. **De-duplication and response cache.** Keep a request fingerprint (provider + normalized parameters). Within the provider's cache window, reuse stored results. SerpApi does not bill cache hits.
6. **Verify only when needed.** Make a live verification call only before alerting or showing an opportunity, and only if the indicative price beats the threshold.
7. **Budget guard.** Set a global cap and per-provider caps, alert at 80%, hard-stop at 100%. The planner reads the remaining budget and scales sweep breadth down automatically.
8. **Pre-filter before AI.** Code applies the hard filters (price, dates, climate, stops). AI only sees about 20 candidates, never raw result sets.
9. **Batch API for background AI** (50% off); interactive calls only on user action.
10. **Log everything.** Every request goes to `APIRequestLog` / `AIRequestLog` with an estimated cost, so actual spend is measurable from day one.

## 9. Conclusion

| Configuration | Expected monthly cost |
|---|---|
| Recommended (Option A: SearchApi $40 + free tiers + AI) | **~$43–46** |
| + Seats.aero | ~$56–59 |
| Lean (Option B), if Ignav checks out | **~$5–30** |

**The $50/month target is achievable**, even at 100 monitored destinations. The binding constraint is **licensing and data quality, not cost**.

## 10. Revised model after the POC (2026-12-01)

### What the POC changed
| Assumption (pre-POC) | Measured | Effect |
|---|---|---|
| DFW and DAL need 2 calendar calls per route | **1 SearchApi call covers both** (C2) | Tier 2 calls **halve** |
| Calendar window ≈ 20 × 10 dates | 14 departure × 14 return days = 175 valid cells per call | Same order of magnitude |
| Verification = 2 calls (round trip) | **First call's price is the full round-trip total** (C4); return-flight details only on demand | Tier 3 ≈ 1 call per check |
| Lodging = list + 2 detail calls | **2 searches** per destination per date window (hotel + vacation_rental) | Tier 4 smaller |
| Ignav = independent cheaper source | **Same prices as Google (70/70)**; 1 origin × 1 stay length per call | Backup, not a replacement (see Option B) |
| AI ranking ≈ $0.055/run (Batch) | **$0.011/run** (Sonnet, 2 candidates, standard price). Estimate ~$0.04 for 20 candidates | AI stays ≈ $2–5/month |

### Assumptions (revised)
| Item | Value |
|---|---|
| Tier 1 Explore | SerpApi free: 8 regions × 3 trip lengths = 24 calls weekly ≈ **104/month** ($0) |
| Tier 2 calendar | **destinations × 1 call** per sweep (1 rotating 14-day window, DFW+DAL together) |
| Tier 3 verification | 5/day × 1 call ≈ 150 + ~50 return-detail calls ≈ **200/month** |
| Tier 4 lodging | 10 destinations/week × 2 date windows × 2 searches ≈ **173/month** |
| Climate | One-time: ~260 counted Open-Meteo calls per destination, then stored ($0) |

### Monthly SearchApi calls (Tiers 2 + 3 + 4)
| Destinations | Daily | Every other day | Weekly |
|---|---|---|---|
| 30 | 900 + 373 = **1,273** | 450 + 373 = **823** | 130 + 373 = **503** |
| 50 | 1,500 + 373 = **1,873** | 750 + 373 = **1,123** | 217 + 373 = **590** |
| 100 | 3,000 + 373 = **3,373** | 1,500 + 373 = **1,873** | 433 + 373 = **806** |

**Every scenario fits the Developer plan (10,000 calls for $40/month) with room for 2–3 date windows per destination.** Exceeding it would take 100 destinations × 3+ windows checked daily, which adaptive frequency (§8) avoids anyway.

### Option A (recommended): SearchApi Developer + free tiers
| Item | Monthly |
|---|---|
| SearchApi Developer | $40.00 |
| SerpApi Explore (free tier) | $0 |
| Ignav backup / fast re-checks (~500 calls) | ~$1.00 |
| Open-Meteo | $0 |
| AI (Haiku interpret, Sonnet rank, Batch for background) | ~$2–5 |
| **Total** | **≈ $43–46** |

### Option B (revised): Ignav as the main calendar
Covering 7–10-night stays from both airports takes ~8 Ignav calls per route per sweep (4 stay lengths × 2 origins) at $2/1,000:

| Destinations | Daily | Every other day | Weekly |
|---|---|---|---|
| 30 | 7,200 → $14.40 | 3,600 → $7.20 | 1,040 → $2.08 |
| 50 | 12,000 → $24.00 | 6,000 → $12.00 | 1,733 → $3.47 |
| 100 | 24,000 → $48.00 | 12,000 → $24.00 | 3,467 → $6.93 |

Cheaper only at small or weekly scale, and it **still needs a lodging source**. SerpApi's free 250 is mostly used by Explore, and LiteAPI is pending, so Option B is not a complete setup on its own. It is the same Google data, so it carries no less licensing risk. **Keep Ignav as backup and for fast targeted re-checks.**

### Conclusion (revised)
| Configuration | Expected monthly cost |
|---|---|
| **Recommended (Option A)** | **≈ $43–46** |
| + Seats.aero (Phase 7, deferred) | ≈ $56–59 |
| Ignav-led (Option B), weekly sweeps, lodging unresolved | ≈ $5–15 + lodging |

All figures are estimates [E] based on verified plan prices and POC-measured call counts.
