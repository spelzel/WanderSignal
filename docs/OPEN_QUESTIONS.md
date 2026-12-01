# Open Questions, Licensing Concerns and Blockers

*Last updated: 2026-11-30. [C] = must contact the provider. [T] = can be answered by a free-tier test.*

## A. Decisions needed from the owner
1. ~~Tech stack~~: **resolved 2026-11-30**. The owner delegated the choice to Claude; see D-004.
2. ~~Google-sourced data~~: **acceptable for personal use** (D-007).
3. ~~Seats.aero~~: **deferred** (D-010).
4. ~~Free accounts~~: **approved** (D-012).
5. ~~Hosting~~: **the owner's Windows PC** (D-011).
6. ~~Notifications~~: **SMS + dashboard** (D-011).
7. **SMS provider (open):**
   - Commercial SMS APIs (e.g., Twilio) generally require US carrier registration (10DLC or toll-free verification) and charge per message plus a phone-number fee. Some carriers' free email-to-text gateways have reportedly been discontinued.
   - Needs research before Phase 4, and the owner's approval of any cost.

## B. Licensing and terms questions
| # | Provider | Question | How to resolve |
|---|---|---|---|
| B1 | SearchApi.io | Terms on client-side storage or caching duration, AI processing, automated scheduled use | Read the ToS [C] |
| ~~B2~~ | SerpApi | **Resolved for personal use 2026-12-01 (owner read the terms):** no limit on how long we keep data received from the API (the 31-day limit is SerpApi's own retention), so storing price history is OK. Resale of any part of the Service needs written permission. **Before commercializing:** ask SerpApi whether showing stored results to paying users counts as resale. AI processing: terms are silent | Revisit in Phase 9 [C] |
| ~~B3~~ | Travelpayouts | **Resolved 2026-11-30:** not available (requires 50k traffic, no Data API access) | — |
| B4 | Ignav | **Storage and caching answered 2026-12-01 (owner read Ignav's guidance):** caching for hours is OK, a personal price history database is OK, and a stored price must never be treated as current (confirm by live search or booking link before acting). **Provenance, answered by measurement in P5:** prices match Google Flights (via SearchApi) to the dollar on 70 of 70 trips, so the data is Google-derived or comes from the same source. **Still open:** AI processing and commercial use | Email [C] before commercializing |
| B5 | Ktemia | Data provenance, tax handling, caching and AI terms; business continuity (sole-proprietor operator) | Email [C] |
| B6 | LiteAPI | Is a non-booking price tracker acceptable under the 5000:1 look-to-book ratio and fair use? Caching terms? Vacation-rental coverage? | Email [C] |
| B7 | Open-Meteo | Would future affiliate links make the app "commercial" (paid plan, historical data last seen at ~$99/month)? | Email [C] |
| B8 | Seats.aero | Confirm the current price (the official page returned 403); API key issuance is discretionary | Check the site manually |
| B9 | Viator | Does Basic Access need a public website? Rate limits? | Signup flow [C] |
| B10 | Google Places | Current Service Specific Terms on use with non-Google maps (only the 2024 archive was readable) | Manual read |
| B11 | Booking.com | Exact AI clause in the partner terms (relevant only if commercial) | Future |

## C. Technical unknowns (answerable by free tests)
| # | Question | Test |
|---|---|---|
| ~~C1~~ | Travelpayouts coverage: moot (provider unavailable) | — |
| ~~C2~~ | **Answered 2026-12-01:** SearchApi's calendar and the regular flight search accept `DFW,DAL` and return flights from both airports. SerpApi's *calendar* does not (no results, still counted) | — |
| ~~C3~~ | **Answered 2026-12-01:** calendar = live price on 8 of 8 routes when searched minutes apart. How fast prices go stale is still unmeasured | — |
| ~~C4~~ | **Answered 2026-12-01:** first-search price is the full round-trip total for all travelers; return-flight details need a second search (`departure_token`) | — |
| ~~C5~~ | **Answered 2026-12-01:** yes, Southwest appears (DAL routes) | — |
| C6 | LiteAPI sandbox: response shape ✅ clean; taxes ✅ itemized with an `included` flag. **Still open:** are sandbox rates real market rates? (0–35% below Google for the same hotels.) Which price field (`offerRetailRate` vs `suggestedSellingPrice`) is fair to compare? | [C] Ask LiteAPI, together with B6 |
| ~~C7~~ | **Answered 2026-12-01:** Google Hotels via SearchApi returns 18 vacation rentals each for Sedona, Moab and Tamarindo. Note: the Moab *hotel* search returned no results once, so a fallback is needed | — |
| C8 | Exactly how many requests does one "search" take per provider? | [T] Log during the proof of concept |
| C9 | Open-Meteo climate normals: compute from the archive vs. use the Climate API? | [T] |

## D. Blockers / risks
| Risk | Severity | Mitigation |
|---|---|---|
| Google-scraped data's legal grey area | Medium (personal) / High (commercial) | Provider abstraction; re-evaluate before commercializing (D-007) |
| Small, young providers (Ignav, Ktemia, Xotelo) may disappear | Medium | Treat as secondary sources; never the only source |
| Licensed big-brand APIs need business status and traffic | High for commercialization | Phase the commercialization plan; affiliate traffic first |
| AI review analysis restricted by Tripadvisor, Google and Booking terms | Medium | D-009; aggregate ratings only |
| Cached data (Travelpayouts, Seats.aero) may be stale | Low–Medium | Live verification step before alerts |
| Mistake fares disappear within hours; daily sweeps may miss them | Low | Accept, or add a free fare-alert feed later |
| SearchApi data retention unknown until B1 is read | Medium | `ApiProvider.RetentionDays = 31` (Provisional) and the nightly purge enforces it; after B1, add a migration that updates the row (D-014) |
| A Windows Service running under another account won't see the owner's *user* environment variables (API keys) | Medium (Phase 4) | When the Worker becomes a service: run it as the owner's account, or move the keys to machine-level variables / per-account user-secrets |
| Budget caps are checked per call, not reserved; Web and Worker calling at the same instant could overshoot a cap by one request | Low | Accept (one request ≈ $0.004; an AI call is capped by its worst-case output, ≈ $0.04 on Sonnet at 4,000 tokens); revisit only if many processes call providers |
| Provider price changes | Medium | Budget guard plus a monthly cost review |
| No lodging API offers multi-date search | Low | Search lodging only for verified flight windows |
