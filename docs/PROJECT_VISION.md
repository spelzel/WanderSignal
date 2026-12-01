# WanderSignal — Project Vision

*Last updated: 2026-11-30*

## 1. What this is

WanderSignal is an AI-assisted **personal travel concierge**. It is not another search box. It is meant to keep looking for unusually good travel opportunities that fit the owner's interests, availability and budget, and to bring them up **without being asked about a specific destination first**.

- **Phase 1 user:** the owner (plus spouse), departing from DFW and DAL.
- **Long-term:** the architecture should allow commercialization (multi-user, provider licensing that permits commercial use) without a rewrite.

### Guiding principles

1. **Discovery over search.** The system brings opportunities up on its own. The user does not have to start from a destination.
2. **Value over cheapest.** The system rates total trip value: price compared with typical price, scenery, uniqueness, weather fit and points leverage.
3. **Facts come from providers; judgment comes from AI.** Every price, availability figure and historical statistic must come from an identifiable data provider (or from our own stored history of that provider's data). AI interprets, ranks, explains and personalizes. It never invents numbers.
4. **Conventional code for deterministic work.** Filtering, calculations, price comparisons and database work use ordinary application logic.
5. **Cost-aware by design.** Every external call is logged, priced and budget-capped from day one.
6. **Replaceable providers.** Data providers sit behind interfaces. Losing one (which happens often in this industry) must not force a rewrite.

## 2. Traveler profile (initial defaults, to become configurable)

| Area | Preference |
|---|---|
| Origins | DFW (primary), DAL |
| Party | 2 adults |
| Dates | Flexible; open to last-minute trips |
| Trip length | Several days to several weeks |
| Scope | Domestic and international |
| Interests | Hiking, cycling, national parks, natural attractions, scenery, authentic and off-the-beaten-path places |
| Lodging | Boutique hotels, cabins, villas, unique stays, views; private pool or hot tub preferred; **reliable Wi-Fi required** (remote work) |
| Seasonality | Warm-weather destinations in winter |
| Payment | Cash, credit card points and airline miles; looking for good redemption value |

All of these become rows in `TravelProfile`, `TravelPreference` and `TravelInterest`-style configuration, not constants in code.

## 3. Module roadmap (long-term)

### 3.1 Flight discovery
- Inexpensive fares from preferred origins to many destinations (domestic and international)
- Flexible departure and return dates, flexible trip lengths
- Detection of unusually low fares and mistake fares, compared with our own stored price history
- Economy, premium economy, business and first class
- Price history and trends (where provider terms permit storage)
- Nonstop vs. connecting comparison
- Direct booking or deep links

### 3.2 Accommodation discovery
- Hotels, resorts, cabins, villas, vacation rentals
- Discounts and last-minute deals, price monitoring and cross-provider comparison
- Amenity, location, rating and preference filters
- Identification of unique properties
- AI review analysis (where permitted)
- Total-cost comparison including taxes and fees

### 3.3 Destination discovery
- Recommendations without a destination input
- Interest-, season- and weather-aware
- Lesser-known alternatives
- Transportation, accessibility and total trip cost

### 3.4 Weather
- Historical monthly temperature and precipitation (climate normals)
- Seasonal patterns, current conditions, forecasts
- Weather-based filtering and identification of good travel seasons

### 3.5 Points and miles
- Award flight availability; hotel award availability (data access is limited, see API research)
- Cash vs. points comparison, cents-per-point valuation
- Transfer-partner opportunities from credit card programs
- Award availability monitoring

### 3.6 Future modules
Rental cars, cruises, tours, activities and excursions, travel advisories, currency conversion, post-booking price monitoring, calendar integration, itineraries, travel history, wishlists.

## 4. Role of AI

AI is a core component, not a chatbot bolted onto search.

| AI does | AI does not |
|---|---|
| Turn natural-language requests into structured search criteria | Invent prices, availability, savings or history |
| Recommend destinations from preferences, season and history | Do arithmetic that code can do deterministically |
| Rank and explain opportunities ("why this is good") | Decide on its own to spend money on paid API calls |
| Summarize reviews and spot unique experiences (where licensing allows) | See raw bulk data; code pre-filters first |
| Compare alternatives and draft itineraries | |
| Learn from saved, dismissed and visited destinations | |

**Example request:**
> "Find somewhere warm where two adults can spend 7–10 days in January. We enjoy hiking, cycling, beautiful scenery and unique experiences. Find exceptional flight and accommodation deals departing from Dallas. We are flexible about the exact dates and destination."

Expected pipeline: LLM → structured criteria (JSON) → candidate destinations (curated list + climate filter) → cached/indicative fare scan → shortlist → live price verification → lodging check → deterministic scoring → LLM explanation → user.

## 5. Success criteria for Phase 1 (feasibility)

Phase 1 succeeds if we can show that:
1. At least one **legitimately obtainable** flight data source can feed broad, flexible-destination discovery from DFW/DAL for about $50/month or less.
2. At least one legitimate lodging data source can return priced, bookable results for a shortlisted destination.
3. Weather and destination enrichment can be done with free or near-free sources.
4. AI usage for ranking and explanation fits comfortably inside the budget.
5. Provider terms permit the storage and background automation the product relies on, or we have a documented workaround.
