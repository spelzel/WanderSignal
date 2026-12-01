# Proof-of-Concept Results (Phase 2)

*Started 2026-12-01. In progress. Raw responses are in `poc/data/` (git-ignored); summaries are in `poc/results/`.*

## Usage so far
| Provider | POC calls (cap) | Free allowance left | Notes |
|---|---|---|---|
| SerpApi | 13 (40) | ~240 of 250 / month | Account lookups are free. **Searches that return "no results" still count** |
| SearchApi | 29 (60) | ~73 of 100 trial | `/me` lookup is free |
| Open-Meteo | 33 (60), 20 succeeded | Free | 13 attempts rejected (HTTP 429, before pacing was added) |
| LiteAPI | 6 (20) | Sandbox | — |
| Anthropic | 4 (20), 3 succeeded | $0.042 spent (cap $1.00) | First attempt rejected: the stored key was not an API key |
| Ignav | 13 (40) | ~987 of 1,000 one-time | All succeeded |

## Account check (2026-12-01)
- **Verified:** SerpApi `account.json` and SearchApi `/me` do not use up searches (the counts stayed at 250 and 100 after two runs).
- **Security finding:** SerpApi's `account.json` response **contains the full API key** in an `api_key` field. `ApiRunner` now masks every known key value in response bodies, URLs and errors before anything is saved, logged or printed. **The production provider pipeline must do the same.**

## P7: climate averages (Open-Meteo archive), answers C9
- All 20 destinations completed: daily data for 2016–2025 reduced to monthly averages (high, low, precipitation, rainy days). Saved in `poc/results/climate.json`.
- **Verified** (https://open-meteo.com/en/pricing, 2026-12-01): free limits are 600 calls/min, 5,000/hour, 10,000/day and 300,000/month. A request covering more than 2 weeks counts as multiple calls.
- **Estimate:** one 10-year request ≈ 260 counted calls, so the whole 20-destination set ≈ 5,200 (about half a day's free allowance). The first run went over the per-minute limit. With 35 s pacing it finished without errors.
- **Answer to C9:** computing averages from the archive works at $0. Because averages barely change, fetch them **once per destination and store them**, never per search. *To confirm:* that Open-Meteo's license allows storing the data, and what attribution it requires.
- **Pipeline lesson:** a rate-limit stop (no more calls to a provider after a 429) is now in `ApiRunner`. It belongs in the production pipeline as well.

## P2: destination discovery (Travel Explore)
5 searches: SerpApi × 4 (DFW+DAL, 2 adults), SearchApi × 1 (DFW only). Results are in `poc/results/explore.json`.

| Search | Destinations | With a price | Cheapest | Median |
|---|---|---|---|---|
| SerpApi anywhere, January, 1-week trips | 85 | 55 | $76 | $406 |
| SerpApi anywhere, January, 2-week trips | 87 | 49 | $76 | $322 |
| SerpApi Europe, next 6 months, 1-week trips | 79 | 47 | $999 | $1,232 |
| SerpApi "outdoors" interest, January, 1-week trips | 86 | 55 | $76 | $586 |
| SearchApi anywhere, next 6 months, 1-week trips | 73 | 72 | $76 | $1,364 |

**Findings**
- **Verified:** SerpApi Explore accepts both origins at once (`departure_id=DFW,DAL`).
- **Verified:** Southwest appears in the Google-sourced results (13 rows), so Southwest fares are not missing entirely. This partly answers C5; P3 tests DAL routes directly.
- **Coverage gap (important):** Explore returns about 85 destinations that Google selects, **not every destination**. January "anywhere" from DFW/DAL did **not** include Cancún, San Juan, Liberia (Costa Rica), Honolulu, Kona or Oaxaca, though all are obvious warm-weather choices. Explore is useful for "surprise me" ideas, but it can't be the only way to find destinations. A **curated list of candidate destinations, checked with flexible-date price-calendar searches (P3)**, is needed alongside it.
- **35–45% of SerpApi rows have no price.** SearchApi priced 72 of 73.
- **Price meaning: settled in P4.** Prices are the **round-trip total for all travelers** (2 adults). An early guess that they were per person was wrong.
- The Europe filter worked, but it returned 11 destinations in **Russia** (3 with prices). The app needs a rule to exclude destinations by country.
- The "outdoors" filter changed about 1/3 of the list. It's a weak signal, and destination preferences are better handled by our own ranking.
- Frontier dominates the cheapest prices (98 rows). Ranking will need the owner's airline and number-of-stops preferences.
- Speed: 2–19 s per search. These calls should run in the background, not while the owner waits on a page.

## P3: flexible-date price calendars (answers C2; C5 still open)
SearchApi `google_flights_calendar`, DFW+DAL, 2 adults, departures Jan 10–23 × returns Jan 17–30 2027, **1 search per route**. Results are in `poc/results/calendar.json`.

| Route | Priced cells | Cheapest | Dates | Best 7–10 nights | Dates |
|---|---|---|---|---|---|
| LAS | 175/175 | $76 | Jan 12–20 | $76 | Jan 12–20 |
| DEN | 175/175 | $76 | Jan 11–20 | $76 | Jan 11–20 |
| SLC | 175/175 | $208 | Jan 12–19 | $208 | Jan 12–19 |
| PHX | 175/175 | $228 | Jan 12–19 | $228 | Jan 12–19 |
| CUN | 175/175 | $573 | Jan 11–17 | $573 | Jan 11–18 |
| HNL | 175/175 | $797 | Jan 18–18 (same day) | $808 | Jan 11–18 |
| SJD | 175/175 | $831 | Jan 18–20 | $978 | Jan 10–20 |
| LIR | 175/175 | $944 | Jan 11–20 | $944 | Jan 11–20 |
| ZRH | 168/175 | $1,064 | Jan 11–19 | $1,064 | Jan 11–19 |
| LIS | 168/175 | $1,068 | Jan 10–18 | $1,068 | Jan 10–18 |

**Findings**
- **Verified: one SearchApi search returns a full 14 × 14 grid of departure and return dates** (175 valid combinations), with nearly every cell priced. A route × month check is therefore about **2 searches** (two 14-day halves). Response times were 6–42 s.
- **C2: SearchApi accepts `DFW,DAL`** (echoed in `search_parameters`). **SerpApi's calendar does not:** both multi-airport searches returned "Google Flights Calendar hasn't returned any results", and **were still counted**. With DFW alone, it worked.
- **SerpApi's calendar is narrower:** one fixed trip length per search (14 cells, 7 nights), compared with SearchApi's full grid.
- **The providers agree:** SerpApi DFW→LAS and SearchApi DFW+DAL→LAS match on **14 of 14** 7-night cells, to the dollar. Both get their data from Google Flights, and the cheapest calendar prices also match the Explore prices ($76).
- **Open (P4):** because SearchApi's DFW+DAL prices equal SerpApi's DFW-only prices exactly, either DAL had nothing cheaper, or DAL was ignored. P4 now records each option's departure airport to settle this.
- Calendar cells contain only dates and a price (no airline or stops). Whether Southwest is included (C5) and the stop count must come from the live verification step (P4).
- The calendar includes same-day and 2-night "round trips" (HNL, SJD). The app must filter by minimum and maximum nights.

## P4: live verification (answers C3, C4, C5, C2 fully)
Live `google_flights` searches on each route's best 7–10-night calendar dates. SearchApi × 8 (DFW+DAL), SerpApi × 3. Results are in `poc/results/verify.json`.

| Route | Dates | Calendar | SearchApi live | SerpApi live | DFW / DAL options | Cheapest |
|---|---|---|---|---|---|---|
| LAS | Jan 12–20 | $76 | $76 | $76 | 13 / 10 | DFW, Frontier, nonstop |
| DEN | Jan 11–20 | $76 | $76 | $76 | 17 / 7 | DFW, Frontier, nonstop |
| PHX | Jan 12–19 | $228 | $228 | $228 | 17 / 8 | DFW, Frontier, 1 stop |
| SLC | Jan 12–19 | $208 | $208 | — | 15 / 2 | DFW, Frontier, 1 stop |
| CUN | Jan 11–18 | $573 | $573 | — | 11 / 1 | DFW, Viva, 1 stop |
| HNL | Jan 11–18 | $808 | $808 | — | 6 / 2 | DFW, United, 1 stop |
| LIR | Jan 11–20 | $944 | $944 | — | 5 / 2 | DFW, Air Canada, 1 stop |
| SJD | Jan 10–20 | $978 | $978 | — | 7 / 3 | DFW, Alaska, 1 stop |

**Findings**
- **C3, calendar vs live:** **0.0% difference on 8 of 8 routes**, and SerpApi matched on 3 of 3. Searches ran minutes apart, so this shows the calendar is accurate *when fresh*. How quickly prices go stale is still unmeasured.
- **C2, fully answered:** `DFW,DAL` returns flights from **both** airports (DAL had 1–10 options per route). DFW was cheapest on every test route.
- **C5, Southwest: included** on all 8 routes (e.g., DAL→LAS nonstop at $325 for 2).
- **C4, round trips:** the first search's price is labeled `"type": "Round trip"`, so it is the full round-trip price. Return-flight *details* need a second search using `departure_token`. Only do that for trips the owner looks at.
- **Price = total for all travelers (verified):** the same LAS search with 1 adult returned **$38**, exactly half of the $76 for 2 adults. Store prices as totals, record the passenger count, and show per-person prices as derived values.
- **Bags matter for ranking:** the cheapest fares are mostly Frontier (bags extra), and Southwest includes bags. Responses include `baggage` data and `price_insights` (`typical_price_range`, `price_level`), which are useful for "is this a good deal" without our own history.
- The cheapest Costa Rica option was Air Canada with 1 stop (probably via Canada); the stop count and connection city must be visible in ranking.

## P6: lodging (answers C6 and C7 in part)
Sedona, Moab, Tamarindo; Jan 17–24 2027 (7 nights), 2 adults. LiteAPI **sandbox** (list + rates = 2 calls per city) and SearchApi Google Hotels (hotel + vacation_rental = 2 searches per city). Results are in `poc/results/hotels.json`.

| City | LiteAPI priced (7-night total) | Google hotels (total) | Google vacation rentals (total) |
|---|---|---|---|
| Sedona | 29 of 30, $492–$5,848 | 18, $605–$5,957 | 18, $720–$2,905 |
| Moab | 25 of 30, $344–$2,362 | **0 (error: "didn't return any results")** | 18, $686–$1,905 |
| Tamarindo | 17 of 30, $482–$11,730 | 20 (15 priced), $620–$2,420 | 18, $614–$14,000 |

**Findings**
- **C7, vacation rentals: available** through Google Hotels with `property_type=vacation_rental` in all 3 areas (18 each), including Moab and Tamarindo. Ratings are present for most; **review breakdowns are not** (hotels only).
- **Google Hotels can come back empty:** the Moab *hotel* search failed even though the rental search with the same wording worked and LiteAPI lists 30 Moab hotels. Production needs a fallback (rephrase the query or use the coordinate-box search, then LiteAPI) and must log it as a gap, not "no lodging".
- **C6, LiteAPI sandbox:** the hotel list for each city is accurate (all Moab results are in Moab), and the response shape is clean. Every rate carries a `taxesAndFees` list with an `included` flag. Sedona had 23 fees marked **not included**, so the app must show the price with all taxes and fees, or clearly say what's missing.
- **The two LiteAPI prices aren't the same thing:** `offerRetailRate` vs `suggestedSellingPrice` (e.g., $1,104 vs $1,337 for the same room). Google's $1,162 for that hotel falls between them.
- **Same hotel, LiteAPI sandbox vs Google (Sedona, 14 matches):** LiteAPI is 0–35% lower (e.g., Bell Rock Inn $492 vs $714; Courtyard $979 vs $1,007). Room type, breakfast and refundability differ between offers. **Unverified:** whether sandbox rates are real market rates. Until LiteAPI confirms this, *treat sandbox prices as test data, not real prices* (they must not be shown as real prices).
- **Licensing still open (B6):** LiteAPI's look-to-book ratio and caching terms for a price tracker that doesn't book.
- **Usage pattern:** 4 calls per city for both sources. Lodging should only be checked for flight opportunities that pass, as planned.

## P8: AI interpret → filter → rank (AI fitness and cost per run)
Sample request: *"somewhere warm in January, 7–10 nights, flights under $1,200 total for two, nonstop nice but not required, hiking and outdoors, avoid rainy places."* Results are in `poc/results/ai.json`; per-call log in `poc/data/ai-requests.jsonl`.

| Step | Model | Tokens in / out | Cost | Time |
|---|---|---|---|---|
| Interpret request → criteria (JSON schema) | Claude Haiku 5.5, effort low | 989 / 203 | $0.0002 | 3.5 s |
| Filter 10 routes on real data | plain C# | — | $0 | — |
| Rank + explain 2 survivors | Claude Sonnet 5.5, effort medium | 1,716 / 759 | $0.0110 | 7.8 s |
| Same, for comparison | Claude Opus 5.5, effort medium | 1,716 / 1,179 | $0.0304 | 12.4 s |
| **Total for one run** (both rankers) | | | **$0.042** | |

**Findings**
- **Interpretation was accurate:** month 1, 7–10 nights, 2 travelers, $1,200 total, 70°F minimum high, at most 6 rainy days, nonstop not required, interests = hiking/outdoors. All nulls were correct (no maximum temperature given).
- **The plain-code filter did the heavy lifting**, as planned: 8 of 10 routes were dropped with a stated reason (too cool, or too rainy: Cancún 13.6 days, Honolulu 7), leaving Liberia ($944) and Los Cabos ($978).
- **No invented facts:** every price, per-person split, date, night count, airline, stop count, nonstop count and temperature in both models' explanations matched our stored data (checked by code, plus a manual check of airlines and nonstop counts). Both models said when a nonstop price was **not in the data** instead of guessing.
- **The two models disagreed on #1, for defensible reasons:** Sonnet ranked Liberia first (cheapest, best for hiking); Opus ranked Los Cabos first (closer to the 70°F target, driest, 4 nonstops) and pointed out that 89°F is well above the target. Opus's reasoning engaged more with the stated criteria. It cost 2.8× as much, but that is still only $0.03.
- **Fact-checker false alarms:** the first version flagged `$1,200` and `70°F` because they came from the *request*, not the travel data. Fixed: numbers the traveler gave are now allowed (not yet re-run).
- **Setup lesson:** the first attempt failed because the stored value wasn't an Anthropic API key (real keys start `sk-ant-api03-`). It's now fixed. The app sets `MaxRetries = 0` so each ledger entry is one real request, and it uses Anthropic's server-side refusal fallback on the Sonnet and Opus calls.
- **Cost model:** at about $0.01–0.03 per ranking run, AI cost is negligible next to data cost. Even daily runs with a dozen requests stay under $1 per month. The $10 monthly AI cap in `appsettings.example.json` is ample.
- **Limitation of this test:** only 2 candidates survived, which is a thin test of *ranking*. A looser request, or more priced routes from Phase 4's broader sweeps, would test ordering among many options.

## P5: Ignav (cheapest dates + round trips)
13 calls of 1,000 free (≈ $0.026 at the paid rate): `/fares/cheapest-dates` for LAS, DEN, PHX, CUN, SJD from DFW and from DAL separately (7-night stays, departures Jan 10–23 2027, 2 adults), plus 3 `/fares/round-trip` from DAL. Results are in `poc/results/ignav.json`.

| Route | DFW cheapest 7-night | DAL cheapest 7-night |
|---|---|---|
| LAS | $76 (Jan 13) | $325 (Jan 13) |
| DEN | $76 (Jan 13) | $217 (Jan 13) |
| PHX | $228 (Jan 12) | $542 (Jan 20) |
| CUN | $573 (Jan 11) | $1,033 (Jan 19) |
| SJD | $988 (Jan 19) | $1,128 (Jan 13) |

**Findings**
- **Ignav's DFW prices equal SearchApi's Google Flights calendar to the dollar on 70 of 70 trips** (5 routes × 14 departure dates, same 7-night trips, fetched about 3 hours apart). **Inferred (not stated by Ignav):** Ignav's fares come from Google Flights, or the same underlying source. So it is **not an independent second opinion** on price. It is a second *channel* to the same data, and a useful backup if SearchApi has an outage.
- **Prices are round-trip totals for all travelers** (2 adults $76 = SearchApi's 2-adult total).
- **Ignav labels every cheapest-dates price `"status": "unverified"`** (140 of 140). That fits Ignav's guidance: treat these as leads and confirm them with a live round-trip search or the booking link before acting.
- **Speed is Ignav's big advantage:** 0.25–0.7 s per cheapest-dates call, compared with SearchApi's calendar at 6–42 s. Round-trip searches took about 7 s.
- **Coverage per call is narrower:** one origin and one stay length per call (14 cells here), compared with SearchApi's single call covering DFW+DAL and every departure/return pair (175 cells). Covering 7–10 nights from both airports takes about 8 Ignav calls (≈ $0.016) versus 1 SearchApi call (≈ $0.004 on the Developer plan). **For broad sweeps SearchApi is cheaper; for fast, targeted re-checks Ignav is cheaper and much faster.**
- **DAL coverage:** DAL round trips list Southwest, Delta and **JSX** (the public-charter airline at Love Field), which never appeared in the Google results. DAL→LAS cheapest 7-night was $325, matching the Southwest $325 seen via Google. DAL was more expensive than DFW on every route tested.
- **B4 provenance:** effectively answered by measurement (matches Google exactly). AI processing and commercial-use terms remain open.

---

# Go / no-go (2026-12-01)

## Recommendation: **GO to Phase 3 (Foundation)**, with three conditions
Exit criteria from `ROADMAP.md` are met:
- ✅ **At least one flight source confirmed for Dallas routes:** SearchApi (calendar + live flights), DFW+DAL in one call, Southwest included, calendar = live price when fresh.
- ✅ **At least one lodging source confirmed:** SearchApi Google Hotels, including vacation rentals in all 3 test areas.
- ✅ **Real request counts within budget:** the measured model below is ~$43/month all-in, inside the $50 target, with room to spare.

**Conditions** (none block starting Phase 3 code; all must be cleared before Phase 4 runs paid sweeps):
1. **SearchApi terms (B1):** the primary provider's terms on storage, caching and automated use have **not been read yet**. They need the same owner read as SerpApi and Ignav.
2. **Paid plan approval:** Phase 4 needs the SearchApi Developer plan ($40/month). The free trial has ~71 searches left, enough for Phase 3 development only.
3. **LiteAPI (B6/C6):** until LiteAPI confirms whether sandbox rates are real and which price field to use, LiteAPI prices are not shown as real prices. Google Hotels carries lodging alone.

## Provider roles

| Role | Provider | Status | Why |
|---|---|---|---|
| **Flight calendar** (Tier 2) | **SearchApi** `google_flights_calendar` | ✅ Primary | 1 call = DFW+DAL × 14 departure × 14 return dates (175 cells), ~100% priced, matched live prices 8/8 |
| **Live verification** (Tier 3) | **SearchApi** `google_flights` | ✅ Primary | ~2 s, airline/stops/origin airport/bags/price insights; first-call price is the full round-trip total |
| **Discovery ideas** (Tier 1) | **SerpApi** Travel Explore (free 250/month) | ✅ Secondary | ~85 destinations per call, but **misses obvious ones** (Cancún, San Juan, Hawaii), so it supplements a curated destination list and never replaces it |
| **Fast re-check / backup** | **Ignav** pay-per-use | ✅ Backup | Same prices as Google (70/70), 0.3–0.7 s, $2/1,000; also lists JSX at DAL. Not an independent price check |
| **Lodging** (Tier 4) | **SearchApi** `google_hotels` (hotel + vacation_rental) | ✅ Primary | 18–20 properties per search with totals and ratings; needs a fallback when a search comes back empty (Moab) |
| Lodging, second source | LiteAPI | ⏸ Pending B6/C6 | Clean data with tax flags; sandbox rates unconfirmed |
| **Climate** | **Open-Meteo** archive | ✅ Primary | Free; compute monthly averages once per destination and store them (~260 counted calls each) |
| **AI** | **Claude** Haiku 5.5 (interpret), Sonnet 5.5 (rank) | ✅ | $0.0002 + $0.011 per run; no invented facts; Opus 5.5 ranked closer to the stated criteria at 2.8× the cost (still $0.03) |
| ~~SerpApi calendar~~ | — | ❌ Not used | Rejects DFW,DAL (charged anyway); one stay length per call |

## Revised monthly cost (measured basis): see `API_COST_ANALYSIS.md` §10
| Configuration | Monthly |
|---|---|
| **Recommended:** SearchApi Developer $40 + SerpApi free + Ignav backup (pennies) + Open-Meteo free + AI ~$2–5 | **≈ $42–45** |
| + Seats.aero (Phase 7, deferred) | ≈ $55–58 |

The measured multi-airport calendar **halves** the flight-call estimate, so every scenario up to 100 destinations checked daily now fits within the Developer plan's 10,000 calls.

## What Phase 3 must build in (lessons from the POC)
1. **Mask secrets in stored responses, not just URLs:** SerpApi echoes the API key in `account.json`.
2. **429 circuit breaker per provider** and **pacing for weighted APIs** (Open-Meteo counts long requests as many calls).
3. **Count "no results" responses as spent:** they are billed (SerpApi calendar).
4. **Store prices as totals with the traveler count, `observed_at`, and a status (indicative vs. live-verified).** Never treat a stored price as current; re-confirm live before alerting (Ignav guidance, matches POC evidence).
5. **Filter trips by minimum and maximum nights:** calendars include same-day and 2-night "round trips".
6. **Bags and stops are part of the real price:** the cheapest fares are mostly Frontier (bags extra); Southwest includes bags.
7. **Country exclusion list** for discovery results (Explore returned destinations in Russia).
8. **Empty lodging search ≠ no lodging:** log it as a gap and retry with a different query or source.
9. **AI sees only pre-filtered candidates with sourced facts, and code fact-checks its output** (prices and temperatures must match stored data; numbers from the request are allowed).
10. **Design the database from the real payloads** saved in `poc/data/raw/` (per ROADMAP Phase 3), within each provider's retention rules.

## Still open (not blocking Phase 3)
- B1 SearchApi terms (condition 1 above) · B6/C6 LiteAPI · Open-Meteo storage and attribution · A7 SMS provider (before Phase 4 alerts) · how fast cached prices go stale (measure in Phase 4).
