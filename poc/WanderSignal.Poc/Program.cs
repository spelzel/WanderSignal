using WanderSignal.Poc.Experiments;
using WanderSignal.Poc.Infrastructure;

// WanderSignal proof of concept (Phase 2). Throwaway console app.
// Nothing runs automatically: each experiment is started explicitly, either
//   dotnet run -- <command>      (one experiment, then exit)
//   dotnet run                   (interactive menu)
// Every HTTP call goes through ApiRunner, which enforces the per-provider caps in UsageLedger.

var pocRoot = FindPocRoot();
var dataDir = Path.Combine(pocRoot, "data");        // usage.json, requests.jsonl, raw responses (git-ignored)
var resultsDir = Path.Combine(pocRoot, "results");  // summaries used to write docs/POC_RESULTS.md
Directory.CreateDirectory(dataDir);
Directory.CreateDirectory(resultsDir);

var ledger = new UsageLedger(dataDir);
var api = new ApiRunner(ledger, dataDir);
var flights = new FlightExperiments(api, resultsDir);
var lodging = new LodgingClimateExperiments(api, resultsDir);

// command -> (description, action). Order here is the menu order.
var commands = new List<(string Name, string Description, Func<Task> Run)>
{
    ("keys",     "Show which API keys are set (values are never shown)", () => { ShowKeys(); return Task.CompletedTask; }),
    ("usage",    "Show calls used per provider against the POC caps",      () => { ledger.Print(); return Task.CompletedTask; }),
    ("account",  "Check SerpApi / SearchApi remaining allowance",           flights.AccountAsync),
    ("explore",  "P2  SerpApi Travel Explore (destination discovery)",      flights.ExploreAsync),
    ("calendar", "P3  SearchApi price calendar for test routes",            flights.CalendarAsync),
    ("serpcal",  "P3b SerpApi calendar, DFW only -> LAS (1 search)",      () => flights.SerpCalendarAsync("DFW", "LAS")),
    ("verify",   "P4  Verify cheapest calendar cells with live searches",   () => flights.VerifyAsync()),
    ("paxcheck", "P4b Per-person vs total price: LAS with 1 adult (1 search)", flights.PassengerCheckAsync),
    ("ignav",    "P5  Ignav cheapest dates for the same routes",            flights.IgnavAsync),
    ("hotels",   "P6  LiteAPI sandbox + Google Hotels rates",               lodging.HotelsAsync),
    ("climate",  "P7  Open-Meteo climate normals",                          lodging.ClimateAsync),
    ("ai",       "P8  AI: request -> criteria -> filter -> rank (3 Claude calls)",
                 () => new AiExperiments(ledger, dataDir, resultsDir).RunAsync(args.Length > 1 ? args[1] : AiExperiments.DefaultRequest)),
};

if (args.Length > 0)
    return await RunCommand(args[0]) ? 0 : 1;

while (true)
{
    Console.WriteLine();
    Console.WriteLine("WanderSignal POC. Each experiment uses free-tier requests; see 'usage'.");
    for (var i = 0; i < commands.Count; i++)
        Console.WriteLine($"  {i + 1,2}. {commands[i].Name,-9} {commands[i].Description}");
    Console.WriteLine("   q. quit");
    Console.Write("> ");

    var input = Console.ReadLine()?.Trim();
    if (input is null || input.Equals("q", StringComparison.OrdinalIgnoreCase))
        return 0;
    if (int.TryParse(input, out var n) && n >= 1 && n <= commands.Count)
        input = commands[n - 1].Name;
    await RunCommand(input);
}

async Task<bool> RunCommand(string name)
{
    var cmd = commands.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    if (cmd.Run is null)
    {
        Console.WriteLine($"Unknown command '{name}'. Commands: {string.Join(", ", commands.Select(c => c.Name))}");
        return false;
    }

    Console.WriteLine($"=== {cmd.Name}: {cmd.Description} ===");
    try
    {
        await cmd.Run();
        return true;
    }
    catch (CapReachedException ex)
    {
        Console.WriteLine($"STOPPED (cap): {ex.Message}");
    }
    catch (RateLimitedException ex)
    {
        Console.WriteLine($"STOPPED (429): {ex.Message}");
    }
    catch (InvalidOperationException ex) when (ex.Message.Contains("Environment variable"))
    {
        Console.WriteLine($"STOPPED (key): {ex.Message}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"FAILED: {ex.GetType().Name}: {ex.Message}");
    }
    finally
    {
        // After any experiment, show what it used. (Skip for the two offline commands.)
        if (cmd.Name is not ("keys" or "usage"))
        {
            Console.WriteLine();
            ledger.Print();
        }
    }
    return false;
}

static void ShowKeys()
{
    foreach (var name in new[] { Keys.SerpApi, Keys.SearchApi, Keys.LiteApi, Keys.Ignav, Keys.Anthropic })
        Console.WriteLine($"  {name,-24} {(Keys.Get(name) is null ? "missing" : "set")}");
}

// Walk up from bin/Debug/net10.0 to the folder holding the .csproj, then use its parent (poc/).
static string FindPocRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir != null && dir.GetFiles("*.csproj").Length == 0)
        dir = dir.Parent;
    return dir?.Parent?.FullName ?? Directory.GetCurrentDirectory();
}
