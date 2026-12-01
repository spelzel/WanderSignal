# API Research — Flight, Lodging and Supporting Data

*Research date: **2026-11-30**. Sources: official provider pages read on that date via web fetch, unless labeled otherwise. No accounts were created and no API calls were made.*

## How to read this document

| Label | Meaning |
|---|---|
| **[V]** | Verified: read directly on the cited official page on 2026-11-30 |
| **[V-s]** | Seen only in a search-engine snippet of the official page (the site blocked automated fetching). Probably accurate, but re-check |
| **[M]** | Provider marketing claim |
| **[E]** | Our estimate |
| **[U]** | Unverified (secondary source, or not found) |
| **[C]** | Requires contacting the provider |

The structured matrix is in `API_COMPARISON.csv`. The cost model is in `API_COST_ANALYSIS.md`.

---

## Executive summary

1. **The big travel APIs are effectively closed to a personal project.** Specifically:
   - **Amadeus Self-Service** was decommissioned (shutdown reported 2026-07-17); only contract-based Enterprise access remains.
   - **Skyscanner** requires an established business with more than 100k monthly traffic and explicitly excludes individuals.
   - **Kiwi Tequila** is invitation-only (since May 2024).
   - **Booking.com Demand**, **Expedia Rapid** and **Airbnb** all require partner contracts.
   - **Travelpayouts' Hotellook** hotel API was shut down (October 2025).
2. **Feasible self-serve options exist, and the strongest ones are Google Flights/Hotels data delivered through SERP-API intermediaries (SearchApi.io, SerpApi).** These cover low-cost carriers (likely including Southwest at DAL), flexible-date calendars, "anywhere" exploration, and hotels plus vacation rentals. **The trade-off: the intermediaries scrape Google, so Google's terms create a legal grey area.** It is low-risk for personal use but must be revisited before commercialization.
3. ~~Travelpayouts' Aviasales Data API is free~~. **Update: the owner's signup found that it requires 50,000 traffic, and no Data API access was granted.** It is removed from the plan, and "anywhere" discovery now relies on SerpApi Google Travel Explore.
4. **Hotels:** **LiteAPI (Nuitee)** offers free live wholesale hotel rates and a free sandbox. Google Hotels via SearchApi/SerpApi covers vacation rentals and cabins as well as hotels.
5. **Supporting data can be almost entirely free:** Open-Meteo, OurAirports, GeoNames, Wikidata, the State Dept advisories feed, Frankfurter FX and the NPS API.
6. **Points and miles:** **Seats.aero Pro** (about $12.99/month, price per secondary source) includes API access for award **flights** and, via Rooms.aero, **hotel** awards, at 1,000 calls/day each, for personal non-commercial use.
7. **AI is cheap at this scale:** about $1–5/month with Claude Haiku 5.5 and Sonnet 5.5 using the Batch API.
8. **There is a real licensing constraint on AI review analysis.** Tripadvisor explicitly prohibits AI/ML use. Google Places forbids storing reviews and creating "derived content". Booking.com reportedly requires written approval for AI use. Review summarization must rely on sources whose terms allow it, or be scoped down.
9. **Bottom line:** the project is **technically and financially feasible for personal use at about $45–60/month**, or **about $10–25/month** on a leaner pay-per-use mix. The main risks are licensing and provider longevity, not cost.

---

## Part A: Flight data providers

### A1. SearchApi.io: Google Flights, Flights Calendar, Travel Explore ⭐ Top pick
- **Website:** https://www.searchapi.io
- **Docs:** https://www.searchapi.io/docs/google-flights-api, https://www.searchapi.io/docs/google-flights-calendar-api
- **Pricing:** https://www.searchapi.io/pricing
- **Data source:** real-time scraping of Google Flights [V]
- **Key endpoints:**
  - `google_flights` (itineraries)
  - `google_flights_calendar`:
    - takes outbound and return date ranges
    - returns **up to 200 round-trip date combinations or 200 one-way days per call**
    - covers a booking window of today to +330 days
    - flags `is_lowest_price` [V]
  - The docs navigation also lists Google Travel Explore, Explore Destination, Flights Deals and Flights Location Search [V, nav only; parameters not reviewed]
- **Personal-use eligibility:** self-serve signup; no business required [V]
- **Free tier:** 100 free requests (one-time trial, no card) [V]
- **Plans:** Developer **$40/month for 10,000 searches**; Production $100/month for 35,000 [V]
- **Overage:** not stated [C]
- **Billing:** only HTTP 200 responses are billed [V]
- **Rate limit:** at most 20% of plan credits per hour [V]
- **Auth:** `api_key` parameter; REST GET; JSON
- **Requests per search:** 1 calendar call covers a whole date matrix for one route. Whether one call can take multiple origins (DFW,DAL) is **[U]**, so the cost model assumes it cannot.
- **Live vs cached:** live. The docs warn that **calendar prices can differ from regular flight results**, so shortlisted fares need verifying with a `google_flights` call [V]
- **Historical pricing:** none; we build our own history
- **Terms:** storage, AI and automation terms **not reviewed [C]**
- **Legal cover:** "Legal protection" only from the Production tier ($100) [V]
- **Booking and deep links:** no booking; links point to Google/airline booking options; no affiliate program
- **Sandbox:** none beyond the free trial
- **.NET:** plain `HttpClient` + `System.Text.Json`
- **Pros:**
  - best price per search found among Google-data providers ($4 per 1,000)
  - the 200-combination calendar directly solves the flexible-date and flexible-duration problem
- **Cons:**
  - Google ToS grey area
  - no legal cover at $40
  - terms not yet read
- **Suitability: HIGH**

### A2. SerpApi: Google Flights, Flights Calendar, **Google Travel Explore**
- **Website:** https://serpapi.com
- **Docs:** https://serpapi.com/google-flights-api, https://serpapi.com/google-flights-calendar-api, https://serpapi.com/google-travel-explore-api
- **Pricing:** https://serpapi.com/pricing
- **Legal:** https://serpapi.com/legal
- **Data source:** real-time scraping of Google Flights and Google Travel Explore [V]
- **Endpoints:**
  - `google_flights`: one-way, round trip or multi-city; comma-separated multiple origins accepted, e.g. `DFW,DAL`
    - round trips need a second call with `departure_token` to get return options
    - `booking_token` returns booking options
    - includes a `price_insights` block (lowest price, typical range, price history; schema undocumented) [V]
  - `google_flights_calendar`: date range plus `round_trip_days` [V]
  - **`google_travel_explore`: the "anywhere" search** [V]
    - `departure_id` (comma list allowed) plus `arrival_area_id` (region or country)
    - `month` (0 = next 6 months)
    - `travel_duration` (weekend, 1 week, 2 weeks)
    - `max_price`
    - **returns many destinations with prices in one call**
- **Plans:**

  | Plan | Price/month | Searches/month | Throughput/hour | Legal Shield |
  |---|---|---|---|---|
  | Free | $0 | 250 | 50 | No |
  | Starter | $25 | 1,000 | 200 | No |
  | Developer | $75 | 5,000 | 1,000 | No |
  | Production | $150 | 15,000 | 3,000 | Yes |

  [V]
- **Billing:** cached, errored and failed searches are not billed [V]. No per-search overage; you upgrade instead [V]
  - **POC observation (2026-12-01):** a search that returns HTTP 200 with `"error": "Google Flights Calendar hasn't returned any results"` **was counted** (searches_left dropped). So "errored" means request failures, not empty results.
- **Caching:** SerpApi's own cache lasts about 1 hour; `no_cache=true` forces a fresh fetch [V]
- **Terms** (https://serpapi.com/legal):
  - **No limit on how long we keep data received from the API.** The 31-day figure is only how long *SerpApi* keeps searches on its side. *(Owner-verified 2026-12-01.)*
  - **No resale:** we may not reproduce, copy, sell or resell any part of the *Service* without SerpApi's written permission. *(Owner-verified 2026-12-01.)* This allows personal use and storing our own price history. A commercial product would need a reading of whether showing stored results to paying users counts as "reselling the Service". Ask SerpApi before commercializing.
  - silent on AI processing and automation [V]
  - Legal Shield covers *collection* only, not downstream use [V]
- **Requests per search:** Explore is 1 call for many destinations; a round-trip itinerary may take 2 calls
- **Auth:** `api_key` parameter
- **.NET:** REST/JSON
- **Pros:**
  - **Travel Explore is the best "flexible destination" tool found**
  - generous ongoing free tier (250/month)
  - cached calls are free
- **Cons:**
  - expensive per search above the free tier
  - Google ToS grey area
- **Suitability: HIGH** (Explore, on the free tier)

### A3. Travelpayouts / Aviasales Data API: ❌ NOT AVAILABLE (owner-verified 2026-11-30)
> **Update 2026-11-30 (owner's direct signup test):** the Aviasales program on Travelpayouts requires **50,000 traffic** for the search API, and the owner's account received **no access to the Data API**. The research notes below, from public docs, are kept for reference, but this provider is **removed from the plan**. Revisit only if the project gains real web traffic.
- **Website:** https://www.travelpayouts.com
- **Docs:** https://support.travelpayouts.com/hc/en-us/articles/203956163 (blocks bots, so [V-s]) and https://travelpayouts.github.io/slate/ [V]
- **Data source:** **cache of prices found by Aviasales users**, retained 2–7 days depending on query type [V-s]. Not live.
- **Endpoints:**
  - v3: `prices_for_dates` (cheapest tickets in the last 48 hours), `grouped_prices` (minimum by month or day), `get_latest_prices` [V-s]
  - legacy v1/v2 [V]:
    - `month-matrix`, `week-matrix`, `nearest-places-matrix`
    - `/v1/prices/cheap` with destination `-` returns **all destinations from an origin**
    - `/v1/city-directions` (popular destinations)
    - `/v2/prices/latest`
- **Eligibility:** free; join the Travelpayouts affiliate program and connect to the Aviasales program [V-s]
- **Rate limits:** 600/min for `prices_for_dates` and `grouped_prices`; 300/min for `get_latest_prices` [V-s]
- **Caching:** Travelpayouts recommends caching on your side for 24 hours [V-s]
- **Real-time Flight Search API:** a separate product that requires **50,000 MAU**; searches must be user-initiated and automated collection is prohibited [V-s, V]. **Not usable.**
- **Auth:** `X-Access-Token` header
- **Coverage:** Aviasales metasearch; depth on US domestic and Southwest routes **[U], test needed**
- **Currency:** legacy endpoints default to RUB; v3 has a currency parameter [V-s]
- **Historical pricing:** none (recent cache only)
- **Storage and AI terms:** not readable [C]
- **Booking:** none; affiliate deep links earn commission (a future monetization path)
- **Pros:**
  - free, with high limits
  - "anywhere" and month-matrix endpoints fit discovery well
- **Cons:**
  - cached and possibly sparse for US routes
  - every hit must be verified live before alerting
- **Suitability: HIGH** (as the free first-pass discovery feed)

### A4. Ignav (found during research)
- **Website:** https://ignav.com
- **Docs:** https://ignav.com/docs (OpenAPI spec at `/api/openapi.json`)
- **Pricing:** https://ignav.com/pricing
- **Endpoints:** `POST /api/fares/one-way`, `/round-trip`, `/search` (multi-city), **`/cheapest-dates` (up to 31 departure dates per call)**, `/booking-links`; `GET /api/airports` [V]
- **Pricing:** **$2 per 1,000 successful requests; 1,000 free one-time requests; no monthly minimum; "no rate limits"** [V]
- **Auth:** `X-Api-Key`
- **Data source:** undisclosed [C]. Responses include `observed_at` and a price status [V]. **POC 2026-12-01:** cheapest-dates prices matched Google Flights (via SearchApi) to the dollar on 70 of 70 trips, so the data is Google-derived or from the same source [Estimate, from measurement]. All cheapest-dates prices are labeled `"status": "unverified"` [V]
- **Terms:** the terms page rendered empty during research [C]. **Owner-verified 2026-12-01 (Ignav's guidance, read while logged in):**
  - caching results for an hour or a few hours to avoid repeat requests fits their guidance
  - keeping a **personal price history in a database** fits too; Ignav's own example uses that pattern
  - **a stored price must not be treated as current:** confirm it with a live search or the booking link before acting on it
- **Pros:**
  - cheapest per search found
  - pay-per-use fits a variable budget
- **Cons:**
  - small, unknown company
  - data provenance unknown (storage and caching guidance is now known, see Terms)
- **Suitability: MEDIUM** (promising; storage and caching fit our design; still a secondary source until its data is compared with Google's in P5 and its provenance is known)

### A5. Ktemia (user-listed; confirmed to exist)
- **Website:** https://www.ktemia.com
- **Docs:** https://www.ktemia.com/docs/api/
- **Pricing:** https://www.ktemia.com/pricing
- **Terms:** https://www.ktemia.com/terms
- **What it is:** flight, hotel and car search; no booking. It returns a `providerUrl` valid for 1 hour [V]
- **Operator:** per the terms, an individual entrepreneur; payments go through Paddle [V]
- **Endpoints:**
  - `POST /flights/search` returns a searchToken valid for 60 minutes; results come from `GET /flights/results` (20 per page) [V]
  - **No flexible-date or "anywhere" search is documented** [V]
  - 74 airlines listed on its providers page [V]
- **Plans:**

  | Plan | Price/month | Requests/month | Rate limit |
  |---|---|---|---|
  | Free | $0 | 100 | 2/s |
  | **Pro** | **$29.99** | **20,000** | 20/s |
  | Business | $359 | 750,000 | 100/s |

  No overage: requests return QUOTA_EXCEEDED [V]
- **Requests per search:** at least 2 [E]
- **Terms:** licensed for "your own travel"; automated use allowed via the API within plan limits; no key sharing or resale; silent on caching [V]
- **Data source:** undisclosed (looks like a metasearch wrapper [U])
- **Suitability: MEDIUM-LOW** for flights (no flexible search); worth a free-tier test

### A6. Duffel
- **Website:** https://duffel.com
- **Docs:** https://duffel.com/docs/api/offer-requests
- **Pricing:** https://duffel.com/pricing
- **Agreement:** https://duffel.com/services-agreement
- **Data source:** direct airline connections (NDC/GDS) built for **booking**
- **Flexibility:** each slice takes a single date; **no flexible-date or "anywhere" search** [V]
- **Pricing:** $3 per order + 1% + $2 per ancillary; **excess search fee $0.005 per search above a 1500:1 search-to-book ratio** [V]
- **Restrictions:**
  - clause 2.5(d) **prohibits use "for metasearch purposes"** [V]
  - content must be refreshed at least weekly [V]
  - going live requires business/KYC verification [V-s]
- **Test mode:** free, with the fake "Duffel Airways" and unrealistic prices [V-s]
- **Coverage:** Southwest not listed [U]
- **Suitability: LOW** for discovery (ToS conflict). Reconsider only if in-app booking is ever added.

### A7. Skyscanner Travel API
- **Docs:** https://developers.skyscanner.net/docs/intro (Live Prices, Indicative Prices) [V]
- **Acceptance criteria:**
  - established businesses with **more than 100k monthly traffic**
  - access is **not granted to "students and other individuals working on a non-commercial basis"** [V: Skyscanner partner support, acceptance-criteria article]
- **Suitability: LOW** (ineligible). Unofficial RapidAPI scrapers ("Sky-Scrapper") carry ToS risk [U].

### A8. Amadeus (Self-Service and Enterprise)
- **Self-Service:** decommissioned. Shutdown reported on 2026-07-17; the GitHub organization was archived; registrations had been paused since about February 2026 [V-s: PhocusWire, Skift 2026-09-03, ignav.com]
- **Amadeus statement:** Enterprise APIs "remain fully available" [V: https://amadeus.com/en/industry-messaging/statement-regarding-amadeus-for-developers-portal]
- **Enterprise:** contract only; no public pricing [C]
- **Suitability: LOW**

### A9. Kiwi.com Tequila
- **Status:** public access ended; new partnerships are invitation-only [V: media.kiwi.com, 2024-05-30 article]
- **Suitability: LOW**

### A10. Sabre Dev Studio
- **Test access:** free test credentials for the certification environment only [V-s]
- **Production:** needs an agency/customer contract; Bargain Finder Max needs a signed amendment [V-s]
- **Suitability: LOW**

### A11. Travelport
- **Access:** credentials only after a company contract; the Universal API has a 30-day trial [V-s]
- **Suitability: LOW**

### A12. KAYAK Affiliate: Flights Price Insights API
- **Docs:** https://developers.kayak.com/flights-price-insights-api
- **Endpoints:** routes (cheapest price per origin and destination over flexible ranges of up to 30 days) and calendar (daily prices for 2 months, or monthly for 12) [V]
- **Data:** cached from KAYAK user searches or predicted (flagged `predicted:true`) [V]
- **Access:** through the KAYAK Affiliate Network ("get in touch"); approval for a personal app is unlikely [U/C]
- **Suitability: MEDIUM if accepted.** Ideal data; worth one inquiry.

### A13. Apify (Google Flights actors)
- **Pricing:** Free plan includes $5/month of usage; Starter is $19/month [V: apify.com/pricing]
- **Actors:** community-built; about $0.15–$2 per 1,000 results [V-s]
- **Data source:** scraped
- **Risks:** brittle; quality varies by actor; ToS risk
- **Suitability: MEDIUM-LOW** (fallback only)

### A14. FlightAPI.io
- **Pricing:** Lite $49/month for 30k credits (2 credits per search); 20 free calls [V: flightapi.io/pricing]
- **Data source:** not stated (likely scraped [U])
- **Flexibility:** no flexible-date or "anywhere" support found [U]
- **Suitability: MEDIUM-LOW** (Lite alone consumes the whole budget)

### A15. Dead, irrelevant or not recommended
- **Google QPX Express:** shut down April 2018 [V-s]
- **fast-flights and similar Python libraries:** unofficial Google scrapers; Python-only; break when Google changes pages; violate Google ToS [V-s]. **Not recommended.**
- **AeroDataBox, FlightAware, AirLabs:** schedules and flight status only; no fares

---

## Part B: Lodging data providers

### B1. LiteAPI (Nuitee) ⭐
- **Website:** https://liteapi.travel (redirects to nuitee.com)
- **Docs:** https://docs.nuitee.com
- **Pricing:** https://docs.nuitee.com/reference/api-pricing-usage-costs
- **Data source:** wholesale/B2B rate aggregation (bookable rates)
- **Eligibility:** self-serve signup; **free sandbox key without a credit card** [V-s]. Requirements for going live are not stated [C]
- **Endpoint `POST /v3.0/hotels/rates`** [V]:
  - accepts `hotelIds[]`, city plus country, lat/long plus radius, `placeId`, `iataCode` or `aiSearch`
  - **200 hotels per call by default, up to 5,000**
  - `retailRate.total` is what the end user pays; `taxesAndFees[].included` flags extras paid on top
  - one date pair per call
- **Pricing** [V]:
  - **rates, prebook and book are free**, within a **5000:1 search-to-book ratio** and the ToS
  - content endpoints are free
  - price-index endpoints cost $0.05/request; places endpoints cost $0.01/request
- **Rate limits:** none stated; Nuitee "may apply limits" for abusive usage [V]
- **Auth:** `X-API-Key`; the same base URL serves sandbox and live, and the key selects the environment [V]
- **Caching and AI terms:** not documented [C]
- **Vacation rentals:** coverage unclear [C]
- **Pros:**
  - free live rates, many hotels per call
  - tax-aware totals
  - self-serve
- **Cons:**
  - a non-booking tracker may strain the look-to-book ratio or fair use [C]
  - skews toward conventional hotels
- **Suitability: HIGH** (if Nuitee accepts non-booking use)

### B2. SearchApi.io: Google Hotels ⭐
- **Docs:** https://www.searchapi.io/docs/google-hotels-api
- **Parameters:**
  - `property_type=hotel|vacation_rental`, plus bedrooms and bathrooms for rentals
  - amenities, rating, price bounds, free-cancellation filter [V]
- **Price fields:** `price_per_night` and `total_price`, each with `price` and `price_before_taxes` [V]
- **Reviews:** rating, review histogram, category breakdown [V]
- **Plans:** same plans as A1 (the $40 plan's 10,000 searches are shared across all engines)
- **Flexibility:** one date pair per request
- **Suitability: HIGH**: covers **cabins, villas and rentals** as well as hotels

### B3. SerpApi: Google Hotels
- **Docs:** https://serpapi.com/google-hotels-api
- **Parameters and data:**
  - `vacation_rentals=true` switches to rentals
  - `property_token` returns property detail with a per-OTA `prices[]` array
  - `rate_per_night` and `total_rate`, each with `lowest` and `before_taxes_fees`
  - ratings and amenities [V]
- **Plans:** same as A2 (Free 250/month)
- **Suitability: HIGH** (free tier for low volume)

### B4. Ktemia: Stays
- **Endpoints:** `/hotels/locations`, search (returns a token frozen for 60 minutes), `/hotels/results` (30 per page), `/hotels/details`, `/hotels/reviews` [V]
- **Plans:** same as A5 ($29.99 for 20k requests)
- **Unknowns:** provenance, tax handling, caching and AI terms [C]
- **Suitability: MEDIUM** (cheap high volume; due diligence needed)

### B5. Hotelbeds APItude (HBX Group)
- **Docs:** https://developer.hotelbeds.com/documentation
- **Evaluation key:** free, **50 requests/day**, against a test environment "identical to production" [V]
- **Production:** certification plus a commercial (B2B travel) agreement; mTLS [V-s]
- **Auth:** `Api-key` + `X-Signature` = SHA256(key + secret + timestamp) [V]
- **Pricing:** net rates; taxes vary by rate, some "payable on arrival" [V]
- **Suitability: LOW/MEDIUM** (testing only)

### B6. Booking.com Demand API
- **Docs:** https://developers.booking.com/demand
- **Eligibility:** requires **Managed Affiliate Partner** status and a signed contract [V: prerequisites page]
- **Sandbox:** 7 mock properties; needs partner credentials [V]
- **AI terms:** partner terms reportedly require **written approval for AI use** and prohibit training on Booking materials [U]
- **Suitability: LOW** (now); MEDIUM if the project becomes commercial

### B7. Expedia Group Rapid API (includes Vrbo)
- **Pages:** https://partner.expediagroup.com/en-us/join-us/rapid-api, https://developers.expediagroup.com/rapid
- **Access:** partner applications "reviewed case by case"; launch reviews required [V]
- **Vrbo content:** comes with heavy display rules [V]
- **Suitability: LOW** (now)

### B8. Amadeus Hotel APIs
- Same status as A8 (Self-Service shut down). **LOW**

### B9. Airbnb
- **Access:** partner/program only (NDA plus security review); **scraping and static copies prohibited** [V: https://www.airbnb.com/terms/api]
- **New requests:** reportedly not being accepted [U]
- **Suitability: LOW**

### B10. Travelpayouts Hotellook
- **Status:** discontinued 2025-10-20; the API is disabled [V-s]
- **Suitability: LOW / dead**

### B11. Xotelo
- **Website:** https://xotelo.com
- **What it is:** free, TripAdvisor-derived rates, with a `/heatmap` endpoint (cheap, average and high days) [V]
- **Risks:** single developer, donation-funded; no ToS or rate limits published [V]
- **Suitability: MEDIUM** as a secondary signal only

### B12. Makcorps
- **Pricing page:** unreadable (404) [C]
- **Secondary sources:** paid plans from about $350/month [U]
- **Suitability: LOW**

### B13. RapidAPI Booking.com wrappers and Apify hotel actors
- **What they are:** unofficial scrapers; ToS risk; providers vanish often
- **Apify Google Hotels actor:** about $2 per 1,000 hotels [V: apify.com/rowfeed/google-hotels-api]
- **Suitability: LOW/MEDIUM** (prototyping only)

### B14. Google Places API (New): ratings and place data
- **Pricing:** https://developers.google.com/maps/billing-and-pricing/pricing [V]
  - per-SKU free monthly caps: Details Essentials 10k, Pro 5k, Enterprise 1k; Text Search Pro 5k
  - after the cap: $5–$35 per 1,000
- **Policies:** https://developers.google.com/maps/documentation/places/web-service/policies [V]
  - **place IDs may be stored indefinitely**; lat/long for at most **30 days**
  - **no storing reviews**; no "derived content"
  - attribution required
  - Places content **must not be used with a non-Google map** (Service Specific Terms, May 2024 archive; check the current version [U])
- **Suitability:** MEDIUM for on-demand ratings; **LOW for AI review analysis**

### B15. Tripadvisor Content API, now "Terra"
- **Docs:** https://docs.terra.tripadvisor.com
- **Plans:** 1,000 free calls/month on the DISCOVER tier [V]
- **Master Terms:**
  - **no transforming or derivative works**
  - **no aggregating reviews into a new system**
  - **no AI/ML licence** (RAG only for internal, non-commercial testing) [V]
- **Suitability: LOW** for this project's AI goals

---

## Part C: Supporting data

| Provider | Key facts | Cost | Suitability |
|---|---|---|---|
| **Open-Meteo** (open-meteo.com/en/pricing, /en/terms) | Forecast, Historical archive and Climate APIs. Free tier: 10k/day, 300k/month, no key. **Personal apps without subscriptions or ads count as non-commercial** [V]. CC BY 4.0 attribution. Commercial plan with historical data last seen at $99/month (2023) [U] | $0 | **HIGH** |
| OpenWeather (openweathermap.org/price) | One Call: 1,000 free calls/day, then $0.0015/call; needs a card on file [V] | $0 | MEDIUM |
| WeatherAPI.com | Free 100k/month but history of 1 day only; Pro+ $25/month [V] | $0 | MEDIUM (forecast) |
| Visual Crossing | 1,000 free records/day; 50+ years of history; attribution required on free [V] | $0 | MEDIUM (backup) |
| **OurAirports** (ourairports.com/data) | Public-domain CSV, updated nightly [V] | $0 | **HIGH** |
| **GeoNames** (geonames.org/export) | 10k credits/day; CC BY; free dump files [V] | $0 | **HIGH** |
| **Wikidata** SPARQL | CC0. 60-second query timeout; User-Agent required [V] | $0 | **HIGH** |
| OSM Nominatim | Max 1 request/second; scripts max **4/min**; no systematic queries [V] | $0 | LOW (occasional use only) |
| Overpass | About 10k/day theoretical; servers overloaded [V] | $0 | LOW–MEDIUM |
| **NPS API** (nps.gov/subjects/developer) | Key required; 1,000 requests/hour [V]; free [U] | $0 | MEDIUM–HIGH |
| Recreation.gov RIDB | Free key; facility metadata (not campsite availability) [U] | $0 | MEDIUM |
| **US State Dept advisories** | `https://cadataapi.state.gov/api/TravelAdvisories` returns JSON; no key; live data seen [V] | $0 | **HIGH** |
| **Frankfurter** (frankfurter.dev) | Free FX rates (ECB plus other central banks), commercial use OK, no key [V] | $0 | **HIGH** |
| exchangerate.host | Free tier is now only 100/month [V] | — | LOW |
| **Viator Partner API** | Affiliate signup gives **Basic Access** right away [V]. Search plus product detail allowed; **cache max 1 hour** for products; no reviews at basic tier [V]. Website requirement unclear [C] | $0 | MEDIUM–HIGH |
| GetYourGuide Partner API | Access by contact and at GetYourGuide's discretion; "do not scrape the API to cache its output" [V] | $0 | LOW–MEDIUM |

### Points and miles
| Provider | Key facts | Suitability |
|---|---|---|
| **Seats.aero Pro + API** (developers.seats.aero) | **1,000 API calls/day**, non-commercial, at seats.aero's discretion [V]. 25 programs including AAdvantage, United, Delta, Aeroplan, Flying Blue, Alaska and Virgin Atlantic [V]. **Cached data**: the `/live` endpoint is not available to Pro keys [V]. Attribution required [V]. **Rooms.aero hotel awards** (Hilton, Hyatt, IHG, Marriott, Choice, Wyndham, I Prefer) with a separate 1,000 calls/day [V]. Price **$12.99/month or $109.99/year** since 2026-11-09 [U: secondary source; the official page returned 403] | **HIGH** |
| point.me, AwardTool, Roame | No public developer API found [U/C] | LOW |

### AI / LLM providers
| Provider | Key facts (per 1M tokens) | Suitability |
|---|---|---|
| **Anthropic Claude** (platform.claude.com/docs/en/about-claude/pricing) [V] | Haiku 5.5: $0.10 in / $0.50 out (prompts ≤100k tokens). Sonnet 5.5: $2 / $10. Opus 5.5: $4 / $20. **Batch API: 50% off.** Prompt caching: cache reads at 0.05–0.1× input. Official `Anthropic` NuGet SDK targets **.NET Standard 2.0**, so it works on both .NET Framework 4.8 and modern .NET [V] | **HIGH** |
| OpenAI (developers.openai.com/api/docs/pricing) [V, per research agent] | Comparable price points; e.g. a small model at $0.10 / $0.50; Batch about 50% off. API data not used for training by default [V] | HIGH |

*Recommendation: build behind an `ILlmClient` interface so the provider can be swapped. Both vendors cost less than $5/month at this volume.*

---

## Part D: Answers to the assignment questions

### Providers supporting flexible destinations and dates
| Capability | Providers |
|---|---|
| **Flexible destination ("anywhere")** | SerpApi Google Travel Explore; SearchApi Travel Explore [nav only]; ~~Travelpayouts~~ (not available: 50k traffic requirement) |
| **Flexible dates (many dates per call)** | SearchApi Calendar (200 combinations); SerpApi Calendar; Ignav `/cheapest-dates` (31 dates); Travelpayouts month and week matrices; KAYAK Price Insights (partner only) |
| **Multi-origin in one call** | SerpApi Google Flights and Explore (comma list) [V]; others [U] |
| **Lodging, multiple dates per call** | None found. Xotelo's heatmap is the only "cheap days" signal |
| **Lodging, many properties per call** | LiteAPI (up to 5,000 hotels); Google Hotels results (paged) |

### Top 3 flight providers *(revised 2026-11-30 after Travelpayouts was found unavailable)*
1. **SearchApi.io** (Google Flights Calendar + Flights): flexible-date calendars at $4 per 1,000; live data
2. **SerpApi Google Travel Explore** (free, 250/month): now the primary **"anywhere" discovery layer**
3. **Ignav** (1,000 free, then $2 per 1,000): cheapest live pay-per-use option, with a cheapest-dates endpoint; terms must be verified
- ~~Travelpayouts Data API~~: access denied; requires 50k traffic (owner-verified)

### Top 3 hotel providers
1. **SearchApi.io / SerpApi Google Hotels**: hotels **and vacation rentals**, multi-OTA prices, tax-aware totals
2. **LiteAPI (Nuitee)**: free live wholesale rates for many hotels per call; free sandbox
3. **Ktemia Stays**: cheap high-volume option with a reviews endpoint; needs due diligence. (Alternative third: Google Places, for ratings and place IDs only)

### Free testing / sandbox access
| Provider | Free testing |
|---|---|
| SerpApi | 250/month, ongoing |
| SearchApi | 100 one-time |
| Ignav | 1,000 one-time |
| Ktemia | 100/month |
| Travelpayouts Data API | Free |
| LiteAPI | Free sandbox (live rates also free) |
| Hotelbeds | 50/day evaluation key |
| Duffel | Test mode with fake airline |
| Sabre | Certification test credentials |
| Tripadvisor Terra | 1,000/month |
| Apify | $5/month credit |
| FlightAPI | 20 calls |
| Anthropic | Free credits for new users |
| Supporting data | Free: Open-Meteo, NPS, GeoNames, Wikidata, State Dept, Frankfurter, OurAirports |

---

## Part E: Coverage limits (what we will and won't see)

**The free or cheap tiers limit how *many* searches we can make, not the *quality* of each result.** A SearchApi or SerpApi call returns what Google Flights shows a consumer. Google Flights (built on ITA Software) is among the most complete fare sources available, and the partner-only APIs (Skyscanner, KAYAK, Amadeus) would not be meaningfully more complete.

**Known gaps:**
| Gap | Cause | Mitigation |
|---|---|---|
| Deals that appear and vanish between sweeps (especially mistake fares, often live for only hours) | Sampling frequency is limited by budget | Adaptive frequency (hot routes checked more often); optional external deal-alert service as an extra input |
| Calendar and Explore prices can be stale or differ from bookable prices | Google's own indicative data | Live verification before alerting |
| Southwest (dominant at DAL) | Southwest historically limits third-party distribution; whether its fares appear via these APIs is **unverified** | Proof-of-concept test C5. If missing, Southwest may need a separate legitimate source or a manual check |
| Award / points fares | Not in cash-fare data | Seats.aero (deferred, D-010) |
| Opaque, hidden-city, self-transfer (virtual interlining), package, promo-code and member-only fares | Not sold through Google Flights | Out of scope; accepted gap |
| Some small foreign low-cost carriers | Partial Google coverage | Accepted gap |

## Sources (read 2026-11-30)
**Flights:** serpapi.com/pricing, /google-flights-api, /google-flights-calendar-api, /google-travel-explore-api, /legal · searchapi.io/pricing, /docs/google-flights-calendar-api · travelpayouts.github.io/slate · support.travelpayouts.com (snippets) · ignav.com/docs, /pricing · ktemia.com, /docs/api/, /pricing, /terms, /providers · duffel.com/pricing, /services-agreement, /docs/api/offer-requests · developers.skyscanner.net/docs/intro · Skyscanner acceptance criteria (skyscannerpartnersupport.zendesk.com) · amadeus.com statement · skift.com 2026-09-03 · media.kiwi.com (Tequila) · developers.kayak.com/flights-price-insights-api · apify.com/pricing · flightapi.io/pricing

**Lodging:** docs.nuitee.com (pricing, hotels/rates) · searchapi.io/docs/google-hotels-api · serpapi.com/google-hotels-api · developers.booking.com/demand (prerequisites, sandbox, v3.2) · partner.expediagroup.com · developers.expediagroup.com/rapid · developer.hotelbeds.com · airbnb.com/terms/api · xotelo.com · apify.com/rowfeed/google-hotels-api · developers.google.com/maps (pricing, policies) · docs.terra.tripadvisor.com (master terms, rate limits)

**Supporting:** open-meteo.com/en/pricing, /en/terms · openweathermap.org/price · weatherapi.com/pricing.aspx · visualcrossing.com · operations.osmfoundation.org/policies/nominatim · wiki.openstreetmap.org/wiki/Overpass_API · geonames.org/export · mediawiki.org (WDQS manual) · developers.seats.aero · seats.aero/terms · cadataapi.state.gov/api/TravelAdvisories · frankfurter.dev · exchangerate.host · nps.gov/subjects/developer · ourairports.com/data · partnerresources.viator.com · github.com/getyourguide/partner-api-spec · platform.claude.com/docs/en/about-claude/pricing · platform.claude.com/docs/en/cli-sdks-libraries/sdks/csharp · developers.openai.com/api/docs/pricing
