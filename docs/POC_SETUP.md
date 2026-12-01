# Proof-of-Concept Setup: Free Accounts and Keys

*Created 2026-11-30. Phase 2 (D-012). **Free plans only. Do not enter a credit card anywhere except Anthropic, and set a spend limit there.***

## Security rules
- **Do not paste API keys into the chat with Claude.** Store them as Windows user environment variables (below). The proof-of-concept app reads them from there.
- Keys never go into source files or git.
- If a key is ever exposed, rotate it in that provider's dashboard.

## Step 1: Install the .NET 10 SDK
Run this in PowerShell, or download it from https://dotnet.microsoft.com/download/dotnet/10.0:
```powershell
winget install Microsoft.DotNet.SDK.10
```
Verify with `dotnet --list-sdks`; a `10.0.x` line should appear.

## Step 2: Create the free accounts

| # | Provider | Sign up | Where to find the key | Free allowance | Env variable name |
|---|---|---|---|---|---|
| ~~1~~ | ~~Travelpayouts~~ | **Skip.** Aviasales requires 50,000 traffic, and no Data API access was granted (owner-verified 2026-11-30) | — | — | — |
| 2 | **SerpApi** | https://serpapi.com. Choose the **Free** plan | https://serpapi.com/manage-api-key | 250 searches/month | `WS_SERPAPI_KEY` |
| 3 | **SearchApi.io** | https://www.searchapi.io (free trial, no card) | Dashboard → API key | 100 requests (one-time) | `WS_SEARCHAPI_KEY` |
| 4 | **LiteAPI (Nuitee)** | https://liteapi.travel (redirects to Nuitee) | Dashboard → **Sandbox** API key | Free sandbox | `WS_LITEAPI_KEY` |
| 5 | **Ignav** *(optional)* | https://ignav.com | Dashboard → API key | 1,000 requests (one-time) | `WS_IGNAV_KEY` |
| 6 | **Anthropic (Claude API)** | https://platform.claude.com | Console → API Keys. **Also set a monthly spend limit (suggest $10) under Settings → Limits/Billing** | New-user free credits | `MYAPP_ANTHROPIC_API_KEY` |
| — | Open-Meteo | No account needed | — | 10,000/day | — |

**Notes**
- **Ignav:** while logged in, check whether its terms of use are visible (they were blank when researched). If anything looks off, skip it.
- **While signing up:** if any provider's terms forbid storing results or automated or scheduled use, note it for Claude. That answers open questions B1–B6.

## Step 3: Store the keys (PowerShell, once per key)
```powershell
[Environment]::SetEnvironmentVariable("WS_SERPAPI_KEY", "paste-key-here", "User")
```
Repeat for each variable name in the table. Then **close and reopen** VS Code or the terminal (and restart Claude Code) so the new variables are visible.

To confirm which keys are set **without displaying their values**:
```powershell
"WS_SERPAPI_KEY","WS_SEARCHAPI_KEY","WS_LITEAPI_KEY","WS_IGNAV_KEY","MYAPP_ANTHROPIC_API_KEY" |
  ForEach-Object { "{0,-24} {1}" -f $_, ([bool][Environment]::GetEnvironmentVariable($_, "User")) }
```

## Step 4: Tell Claude "keys are set"
Claude will then build the proof-of-concept console app in `poc/`. Every external call will be:
- logged with its provider, endpoint, status and estimated cost;
- capped by a per-provider request limit sized to stay inside each free allowance (e.g., SearchApi ≤ 60 of 100, SerpApi ≤ 50 of 250);
- run only when you explicitly start an experiment. No background jobs run during the proof of concept.

Results go into `docs/POC_RESULTS.md`.
