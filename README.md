# WanderSignal

An AI-assisted personal travel concierge. It watches flights, lodging, weather and award availability from Dallas (DFW/DAL) and brings up exceptional trip opportunities that match your interests, without you having to pick a destination first.

## Status
**Phase 1: research and feasibility. Documentation is complete and awaiting owner review.**
No application code, database or paid integrations exist yet.

**Headline finding:** a personal version is **feasible at about $45/month** (or about $5–30 on a leaner pay-per-use mix). The binding constraints are provider licensing and data quality, not cost. See `docs/API_RESEARCH.md` and `docs/API_COST_ANALYSIS.md`.

## Documentation
| Document | Contents |
|---|---|
| [CLAUDE.md](CLAUDE.md) | Standing project rules for AI-assisted development |
| [docs/PROJECT_VISION.md](docs/PROJECT_VISION.md) | Vision, traveler profile, modules, role of AI |
| [docs/API_RESEARCH.md](docs/API_RESEARCH.md) | Provider-by-provider research (verified 2026-11-30) |
| [docs/API_COMPARISON.csv](docs/API_COMPARISON.csv) | Comparison matrix for Excel |
| [docs/API_COST_ANALYSIS.md](docs/API_COST_ANALYSIS.md) | Cost scenarios and cost-control strategy |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Proposed architecture and stack options |
| [docs/DECISIONS.md](docs/DECISIONS.md) | Decision log |
| [docs/ROADMAP.md](docs/ROADMAP.md) | Phases and proof-of-concept plan |
| [docs/OPEN_QUESTIONS.md](docs/OPEN_QUESTIONS.md) | Unknowns, licensing issues, blockers |

## Repository layout (current)
```
CLAUDE.md, README.md, .gitignore
WanderSignal.slnx                 ← C# solution (.NET 10)
src/                              ← Core, Providers, Data, Ai, Web, Worker
tests/                            ← xUnit test projects
db/migrations/                    ← DbUp SQL migration scripts
config/appsettings.example.json   ← configuration shape, placeholders only
docs/                             ← all research and planning docs
poc/                              ← Phase 2 proof-of-concept console app (reference only)
```

## Setup
No setup yet. When implementation begins:
1. Copy `config/appsettings.example.json` to a git-ignored local file, or use `dotnet user-secrets` / environment variables.
2. **Never commit real API keys.** `.gitignore` already excludes common secret files.
3. Background searches are **disabled by default** (`Search:BackgroundSearchEnabled=false`), and every provider has a monthly cap.

## Principles
- AI interprets, ranks and explains. **It never invents prices or availability.**
- Every external call is logged, priced and budget-capped.
- Providers are swappable behind interfaces.
- Provider data retention and terms are respected.
