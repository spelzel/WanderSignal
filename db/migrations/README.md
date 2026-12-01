# Database migrations (DbUp)

Versioned, hand-written SQL Server scripts, applied in name order by DbUp (D-004).

- Name scripts `NNNN_Description.sql`, e.g. `0001_ProviderAndRequestLog.sql`. Never edit a script after it has run anywhere; add a new one.
- Plain T-SQL only. Keep each script focused on one change.
- The schema is designed from the real provider payloads saved during the proof of concept (`poc/data/raw/`), not before (ROADMAP Phase 3).

No scripts yet.
