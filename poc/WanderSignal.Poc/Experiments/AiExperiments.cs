using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Anthropic;
using Anthropic.Models.Beta;
using Anthropic.Models.Beta.Messages;
using WanderSignal.Poc.Infrastructure;
using static WanderSignal.Poc.Destinations;

namespace WanderSignal.Poc.Experiments;

/// <summary>
/// P8: AI fitness and cost per run (see docs/ROADMAP.md).
///
/// Follows the CLAUDE.md rule: AI interprets, ranks and explains. It never supplies travel data.
///   Step 1  Claude Haiku 5.5   plain-English request  -> structured criteria (JSON schema)
///   Step 2  plain C#           criteria + OUR stored provider data -> filtered candidates
///   Step 3  Claude Sonnet 5.5  rank + explain the candidates (and Claude Opus 5.5 for comparison)
///   Step 4  plain C#           fact-check: every $ amount / temperature in the text must match our data
///
/// Every call: cap check (UsageLedger "anthropic": 20 calls, $1.00), token usage and cost logged
/// to data/ai-requests.jsonl, raw response text saved under data/raw/anthropic/.
/// </summary>
public sealed class AiExperiments(UsageLedger ledger, string dataDir, string resultsDir)
{
    public const string DefaultRequest =
        "My partner and I want somewhere warm in January for about a week, 7 to 10 nights. " +
        "We'd like to keep flights under $1,200 total for the two of us. Nonstop is nice but not required. " +
        "We like hiking and being outdoors, and we'd rather avoid places that are rainy that time of year.";

    // USD per million tokens (input, output). Source: Claude API skill model table (cached 2026-11-03).
    // Thinking tokens are billed as output tokens.
    private static readonly Dictionary<string, (decimal In, decimal Out)> Prices = new()
    {
        ["claude-haiku-5-5"] = (0.10m, 0.50m),
        ["claude-sonnet-5-5"] = (2.00m, 10.00m),
        ["claude-opus-5-5"] = (4.00m, 20.00m),
    };

    private const string ParseModel = "claude-haiku-5-5";
    private static readonly string[] RankModels = ["claude-sonnet-5-5", "claude-opus-5-5"];

    private readonly AnthropicClient _client = new()
    {
        // The owner's variable name (not the SDK default ANTHROPIC_API_KEY), so pass it explicitly.
        ApiKey = Keys.Require(Keys.Anthropic),
        // No automatic retries: one ledger entry = one real request, matching ApiRunner.
        MaxRetries = 0,
    };

    public async Task RunAsync(string request)
    {
        Console.WriteLine($"  Request: \"{request}\"");

        // ---------- Step 1: interpret ----------
        var criteriaJson = await CallAsync(ParseModel, "parse", Effort.Low, ParseSystem, request, CriteriaSchema(), useFallbacks: false);
        if (criteriaJson is null) return;
        var c = JsonNode.Parse(criteriaJson)!;
        Console.WriteLine($"  Criteria: {criteriaJson}");

        // ---------- Step 2: filter real data in C# ----------
        var month = c["travelMonth"]?.GetValue<int>() ?? 1;
        var maxTotal = c["maxFlightTotalUsd"]?.GetValue<decimal>();
        var minHigh = c["minAvgHighF"]?.GetValue<double>();
        var maxRainy = c["maxRainyDays"]?.GetValue<double>();
        var travelers = c["travelers"]?.GetValue<int>() ?? Adults;

        if (travelers != Adults)
            Console.WriteLine($"  NOTE: request is for {travelers} traveler(s); stored prices are for {Adults}. Not re-priced in the POC.");
        if (month != 1)
            Console.WriteLine($"  NOTE: stored flight prices are for January 2027 only; month {month} uses climate data only.");

        var all = LoadCandidates(month);
        var kept = new List<Candidate>();
        foreach (var cand in all)
        {
            var reasons = new List<string>();
            if (maxTotal is decimal mt && cand.FlightTotalUsd > mt) reasons.Add($"flights ${cand.FlightTotalUsd:0} > ${mt:0}");
            if (minHigh is double mh && cand.AvgHighF < mh) reasons.Add($"avg high {cand.AvgHighF}F < {mh}F");
            if (maxRainy is double mr && cand.RainyDays > mr) reasons.Add($"{cand.RainyDays} rainy days > {mr}");
            if (reasons.Count == 0) kept.Add(cand);
            else Console.WriteLine($"    filtered out {cand.Code,-4} {cand.Name}: {string.Join("; ", reasons)}");
        }
        Console.WriteLine($"  {kept.Count} of {all.Count} destinations passed the filter: {string.Join(", ", kept.Select(k => k.Code))}");
        if (kept.Count == 0) { Console.WriteLine("  Nothing to rank."); return; }

        // ---------- Step 3: rank + explain, Step 4: fact-check ----------
        var candidatesJson = JsonSerializer.Serialize(kept, new JsonSerializerOptions { WriteIndented = true });
        var rankPrompt =
            $"Traveler request:\n{request}\n\nInterpreted criteria:\n{criteriaJson}\n\n" +
            $"Candidates (these passed our filters; all values come from stored provider data):\n{candidatesJson}";

        // Numbers the traveler gave (budget, temperature targets) may be quoted back; they are not travel data.
        decimal[] requestMoney = maxTotal is decimal b ? [b] : [];
        double[] requestTemps = new[] { minHigh, c["maxAvgHighF"]?.GetValue<double>() }.OfType<double>().ToArray();

        var output = new List<object>();
        foreach (var model in RankModels)
        {
            var rankingJson = await CallAsync(model, "rank", Effort.Medium, RankSystem, rankPrompt, RankingSchema(), useFallbacks: true);
            if (rankingJson is null) continue;
            var ranking = JsonNode.Parse(rankingJson)!;

            Console.WriteLine($"  --- Ranking by {model} ---");
            var problems = new List<string>();
            foreach (var item in ranking["ranked"]!.AsArray())
            {
                var code = item!["code"]!.GetValue<string>();
                var cand = kept.FirstOrDefault(k => k.Code == code);
                Console.WriteLine($"    {item["rank"]}. {code} (fit {item["fitScore"]}): {item["headline"]}");
                Console.WriteLine($"       {item["explanation"]}");
                foreach (var concern in item["concerns"]!.AsArray())
                    Console.WriteLine($"       - concern: {concern}");
                if (cand is null) { problems.Add($"{code}: not one of the candidates"); continue; }
                problems.AddRange(FactCheck(cand, requestMoney, requestTemps, string.Join(" ", item["headline"], item["explanation"],
                    string.Join(" ", item["concerns"]!.AsArray().Select(x => x!.ToString())))));
            }
            Console.WriteLine(problems.Count == 0
                ? "    Fact-check: every $ amount and temperature matches our data."
                : "    Fact-check FLAGS:\n      " + string.Join("\n      ", problems));
            output.Add(new { model, ranking, factCheckProblems = problems });
        }

        Json.Save(Path.Combine(resultsDir, "ai.json"), new { request, criteria = c, candidates = kept, rankings = output });
    }

    // ---------------- data (all from earlier experiments, nothing invented) ----------------

    private sealed record Candidate(
        string Code, string Name,
        decimal FlightTotalUsd, int Travelers, decimal FlightPerPersonUsd,
        string Depart, string Return, int Nights,
        string? CheapestAirline, int? CheapestStops, int? NonstopOptions, List<string> AirlinesSeen,
        double AvgHighF, double AvgLowF, double PrecipIn, double RainyDays,
        string Sources);

    private List<Candidate> LoadCandidates(int month)
    {
        var calendar = JsonSerializer.Deserialize<List<CalendarRoute>>(File.ReadAllText(Path.Combine(resultsDir, "calendar.json")))!;
        var climate = JsonNode.Parse(File.ReadAllText(Path.Combine(resultsDir, "climate.json")))!.AsArray();
        var verifyPath = Path.Combine(resultsDir, "verify.json");
        var verify = File.Exists(verifyPath) ? JsonNode.Parse(File.ReadAllText(verifyPath))!.AsArray() : new JsonArray();

        var list = new List<Candidate>();
        foreach (var r in calendar.Where(r => r.BestStayPrice != null))
        {
            var dest = Destinations.All.First(d => d.Code == r.Code);
            var m = climate.FirstOrDefault(x => x!["Code"]!.GetValue<string>() == r.Code)?["months"]?.AsArray()
                .FirstOrDefault(x => x!["month"]!.GetValue<int>() == month);
            if (m is null) continue;
            var v = verify.FirstOrDefault(x => x!["Code"]!.GetValue<string>() == r.Code)?["searchApi"];
            var nights = DateOnly.Parse(r.BestStayRet!).DayNumber - DateOnly.Parse(r.BestStayDep!).DayNumber;

            list.Add(new Candidate(
                r.Code, dest.Name,
                r.BestStayPrice!.Value, Adults, Math.Round(r.BestStayPrice.Value / Adults, 0),
                r.BestStayDep!, r.BestStayRet!, nights,
                v?["CheapestAirline"]?.GetValue<string>(), v?["CheapestStops"]?.GetValue<int>(), v?["NonstopOptions"]?.GetValue<int>(),
                v?["Airlines"]?.AsArray().Select(a => a!.GetValue<string>()).ToList() ?? [],
                m["avgHighF"]!.GetValue<double>(), m["avgLowF"]!.GetValue<double>(),
                m["avgPrecipIn"]!.GetValue<double>(), m["rainyDaysPerMonth"]!.GetValue<double>(),
                "Flights: SearchApi Google Flights calendar + live check, 2026-12-01, round-trip total for all travelers, DFW/DAL. " +
                "Climate: Open-Meteo archive 2016-2025 averages."));
        }
        return list;
    }

    // ---------------- fact-check (plain code) ----------------

    private static IEnumerable<string> FactCheck(Candidate c, decimal[] requestMoney, double[] requestTemps, string text)
    {
        decimal[] money = [c.FlightTotalUsd, c.FlightPerPersonUsd, .. requestMoney];
        foreach (Match m in Regex.Matches(text, @"\$\s?([\d,]+(?:\.\d+)?)"))
        {
            var v = decimal.Parse(m.Groups[1].Value.Replace(",", ""), CultureInfo.InvariantCulture);
            if (!money.Any(x => Math.Abs(x - v) <= 1m))
                yield return $"{c.Code}: amount {m.Value} is not in our data (total ${c.FlightTotalUsd:0}, per person ${c.FlightPerPersonUsd:0})";
        }
        double[] temps = [c.AvgHighF, c.AvgLowF, .. requestTemps];
        foreach (Match m in Regex.Matches(text, @"(\d{2,3}(?:\.\d)?)\s?°?\s?F\b"))
        {
            var v = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            if (!temps.Any(x => Math.Abs(x - v) <= 1.0))
                yield return $"{c.Code}: temperature {m.Value} is not in our data (high {c.AvgHighF}F, low {c.AvgLowF}F)";
        }
    }

    // ---------------- one Claude call: caps, logging, cost ----------------

    private async Task<string?> CallAsync(string model, string purpose, Effort effort, string system, string user,
        Dictionary<string, JsonElement> schema, bool useFallbacks)
    {
        ledger.EnsureCanCall("anthropic");
        var sw = Stopwatch.StartNew();
        BetaMessage? resp = null;
        string? error = null;
        try
        {
            var p = new MessageCreateParams
            {
                Model = model,
                MaxTokens = 16000,
                System = system,
                OutputConfig = new BetaOutputConfig
                {
                    Effort = effort,
                    Format = new BetaJsonOutputFormat { Schema = schema },
                },
                Messages = [new BetaUserMessageParam { Content = user }],
            };
            if (useFallbacks)
            {
                // Server-side refusal fallback: if a safety classifier declines, the API re-serves the
                // request on a fallback model inside the same call (billed at that model's rates).
                p = p with
                {
                    Betas = [AnthropicBeta.ServerSideFallback2026_07_01],
                    Fallbacks = new Default(),
                };
            }
            resp = await _client.Beta.Messages.Create(p);
        }
        catch (Exception ex)
        {
            error = Keys.MaskSecrets(ex.GetType().Name + ": " + ex.Message);
        }
        sw.Stop();

        var text = resp == null ? null
            : string.Concat(resp.Content.Select(b => b.TryPickText(out var t) ? t.Text : ""));
        // The SDK's enum-like wrappers print with JSON quotes ("claude-haiku-5-5"); strip them.
        var servedModel = resp?.Model.ToString().Trim('"') ?? model;
        long inTok = resp?.Usage.InputTokens ?? 0, outTok = resp?.Usage.OutputTokens ?? 0;
        var price = Prices.TryGetValue(servedModel, out var pr) ? pr : Prices[model];
        var cost = (inTok * price.In + outTok * price.Out) / 1_000_000m;
        var stop = resp?.StopReason?.ToString().Trim('"');
        var ok = resp != null && stop != "refusal" && stop != "max_tokens" && !string.IsNullOrEmpty(text);

        ledger.Record("anthropic", ok, cost);

        var rawDir = Directory.CreateDirectory(Path.Combine(dataDir, "raw", "anthropic")).FullName;
        var rawFile = Path.Combine(rawDir, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{purpose}-{model}.json");
        await File.WriteAllTextAsync(rawFile, Keys.MaskSecrets(text ?? error ?? ""));

        var log = JsonSerializer.Serialize(new
        {
            utc = DateTime.UtcNow, purpose, requestedModel = model, servedModel, effort = effort.ToString(),
            inputTokens = inTok, outputTokens = outTok, estCostUsd = cost, ms = sw.ElapsedMilliseconds,
            stopReason = stop, error, rawFile = Path.GetRelativePath(dataDir, rawFile),
        });
        await File.AppendAllTextAsync(Path.Combine(dataDir, "ai-requests.jsonl"), log + Environment.NewLine);

        Console.WriteLine($"  [anthropic] {purpose} {model}" + (servedModel != model ? $" (served by {servedModel})" : "") +
                          $": {inTok} in / {outTok} out tokens, ${cost:0.0000}, {sw.ElapsedMilliseconds} ms, stop={stop}" +
                          (error != null ? $"  !! {error}" : ""));
        if (stop == "refusal") Console.WriteLine("  !! Request was declined (refusal); no result used.");
        return ok ? text : null;
    }

    // ---------------- prompts and schemas ----------------

    private const string ParseSystem =
        "You convert a traveler's plain-English trip request into search criteria for a flight and lodging " +
        "discovery tool. The travelers fly from Dallas (DFW or DAL). Extract only what the request states or " +
        "clearly implies; use null when something is not specified. Money is US dollars. maxFlightTotalUsd is " +
        "the round-trip flight budget for ALL travelers combined. Translate 'warm' into minAvgHighF (a " +
        "reasonable reading is about 70). Translate wanting to avoid rain into maxRainyDays (days per month " +
        "with measurable rain; a reasonable reading is about 6). Put activities and likes in interests, and " +
        "things to avoid in avoid. Use notes for anything that does not fit a field.";

    private const string RankSystem =
        "You rank travel destinations for a traveler and explain the ranking in plain, friendly language. " +
        "Rules: (1) Use ONLY the facts in the candidate data provided. Never state a price, date, airline, " +
        "temperature, or other fact that is not in that data, and never estimate missing data. (2) Prices are " +
        "round-trip flight totals for all travelers unless labeled per person; say which one you mean. " +
        "(3) You may use general, widely known knowledge about a destination's character (for example, that " +
        "an area is known for hiking) but keep it brief, and do not present it as data. (4) In concerns, name " +
        "real trade-offs visible in the data, such as stops, budget airlines whose fares exclude bags, cool " +
        "evenings, or rain. (5) Rank every candidate. fitScore is 0 to 100.";

    private static Dictionary<string, JsonElement> CriteriaSchema() => Schema(new
    {
        type = "object",
        additionalProperties = false,
        required = new[] { "travelMonth", "minNights", "maxNights", "travelers", "maxFlightTotalUsd",
                           "minAvgHighF", "maxAvgHighF", "maxRainyDays", "preferNonstop", "interests", "avoid", "notes" },
        properties = new Dictionary<string, object>
        {
            ["travelMonth"] = new { type = new[] { "integer", "null" }, description = "1-12" },
            ["minNights"] = new { type = new[] { "integer", "null" } },
            ["maxNights"] = new { type = new[] { "integer", "null" } },
            ["travelers"] = new { type = "integer" },
            ["maxFlightTotalUsd"] = new { type = new[] { "number", "null" } },
            ["minAvgHighF"] = new { type = new[] { "number", "null" } },
            ["maxAvgHighF"] = new { type = new[] { "number", "null" } },
            ["maxRainyDays"] = new { type = new[] { "number", "null" } },
            ["preferNonstop"] = new { type = "boolean" },
            ["interests"] = new { type = "array", items = new { type = "string" } },
            ["avoid"] = new { type = "array", items = new { type = "string" } },
            ["notes"] = new { type = "string" },
        },
    });

    private static Dictionary<string, JsonElement> RankingSchema() => Schema(new
    {
        type = "object",
        additionalProperties = false,
        required = new[] { "ranked" },
        properties = new
        {
            ranked = new
            {
                type = "array",
                items = new
                {
                    type = "object",
                    additionalProperties = false,
                    required = new[] { "code", "rank", "fitScore", "headline", "explanation", "concerns" },
                    properties = new
                    {
                        code = new { type = "string" },
                        rank = new { type = "integer" },
                        fitScore = new { type = "integer" },
                        headline = new { type = "string" },
                        explanation = new { type = "string" },
                        concerns = new { type = "array", items = new { type = "string" } },
                    },
                },
            },
        },
    });

    private static Dictionary<string, JsonElement> Schema(object o) =>
        JsonSerializer.SerializeToElement(o).EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
}
