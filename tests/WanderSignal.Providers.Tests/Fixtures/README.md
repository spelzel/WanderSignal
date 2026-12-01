# Test fixtures (SYNTHETIC)

These JSON files copy the **shape** (field names, nesting, types) of real provider responses
saved during the POC (`poc/data/raw/`, 2026-12-01), but **every value is made up**: prices,
names, codes, tokens and dates. Real provider data stays out of git (provider terms/retention).

They are test inputs only and must never be loaded into the database or shown as travel data.
When a provider changes its response shape, update the fixture from a fresh real payload,
then replace the values again.
