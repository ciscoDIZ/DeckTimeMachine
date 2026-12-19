using System.CommandLine;
using MagicDiff.Cards;
using MagicDiff.Cards.Scryfall;
using MagicDiff.Importing;
using MagicDiff.Logs;
using MagicDiff.Snapshots;

var logOption = new Option<string?>("--log") { Description = "Path to Player.log" };
var repoOption = new Option<string?>("--repo") { Description = "Where the history is kept" };

var import = new Command("import", "Commit the saves the history does not have yet");
import.Options.Add(logOption);
import.Options.Add(repoOption);
import.SetAction((result, ct) => Import(result.GetValue(logOption), result.GetValue(repoOption), ct));
var deckArgument = new Argument<string?>("deck")
{
    Description = "Part of the deck's name, or the start of its id",
    Arity = ArgumentArity.ZeroOrOne
};

var list = new Command("list", "List the decks, or the versions of one");
list.Arguments.Add(deckArgument);
list.Options.Add(repoOption);
list.SetAction(result => List(query: result.GetValue(deckArgument), path: result.GetValue(repoOption)));

var root = new RootCommand("Deck Time Machine");
root.Subcommands.Add(import);
root.Subcommands.Add(list);
return await root.Parse(args).InvokeAsync();

async Task<int> Import(string? log, string? repo, CancellationToken ct)
{
    var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    var appData = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeckTimeMachine");
    var lookup = new CardLookup(Path.Combine(appData, "card-index.json"), async token =>
    {
        Console.Error.WriteLine("Downloading the card index…");
        using var http = new HttpClient();
        return await ScryfallBulkDownloader.DownloadAsync(http, token);
    }, TimeProvider.System);
    LogPlatform platform = LogPlatform.Windows;
    if (OperatingSystem.IsLinux())
    {
        platform = LogPlatform.Linux;
    }
    else if (OperatingSystem.IsMacOS())
    {
        platform = LogPlatform.MacOs;
    }

    var locator = new LogLocator(
        log,
        home,
        platform,
        Environment.UserName
    );
    var actualLogPath = locator.Locate();
    if (actualLogPath == null)
    {
        Console.Error.WriteLine("Player.log not found. Pass its path with --log.");
        return 1;
    }

    var files = LogFiles.InReadingOrder(actualLogPath);
    var repoPath = repo ?? Path.Combine(
        appData,
        "decks");
    try
    {
        foreach (var file in files)
        {
            var commits =
                await LogImporter.ImportAsync(new FileLogSource(file), new SnapshotWriter(repoPath), lookup, ct);
            Console.WriteLine($"{Path.GetFileName(file)}: {commits} commits");
        }

        if (repo is null)
        {
            Console.WriteLine($"History kept in {repoPath}");
        }

        return 0;
    }
    catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
    {
        Console.Error.WriteLine($"Player.log not found at {actualLogPath}.");
        return 1;
    }
}

static string Format(DeckSummary deck) => deck.Format ?? "unknown";

int List(string? query, string? path)
{
    var appData = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeckTimeMachine");
    var history = new DeckHistory(path ?? Path.Combine(
        appData,
        "decks"));
    
    if (query == null)
    {
        var deckSummaries = history.Decks();
        if (deckSummaries.Count == 0)
        {
            Console.WriteLine("No decks yet. Run dtm import first.");
            return 0;
        }
        var nameWidth = deckSummaries.Max(deck => deck.Name.Length);
        var formatWidth = deckSummaries.Max(deck => Format(deck).Length);
        foreach (var deckSummary in deckSummaries)
        {
            var versions = deckSummary.Versions == 1 ? "version" : "versions";
            var result = $"{deckSummary.LastSaved:yyy-MM-dd HH:mm} " +
                         $"{deckSummary.Name.PadRight(nameWidth)} " +
                         $"{Format(deckSummary).PadRight(formatWidth)} " +
                         $"{deckSummary.Versions, 5} {versions}";
            Console.WriteLine(result);
        }

        return 0;
    }

    var findResult = history.Find(query: query);
    if (findResult.Count > 1)
    {
        Console.Error.WriteLine($"\"{query}\" matches {findResult.Count} decks. Type more of the name, or use the id:");
        foreach (var deckSummary in findResult)
        {
            Console.Error.WriteLine($"{deckSummary.DeckId.ToString()[.. 7]} {deckSummary.Name}");
        }
        return 1;
    }

    if (findResult.Count == 1)
    {
        var deck = findResult[0];
        Console.WriteLine($"{deck.Name} · {deck.Format}");
        var deckVersions = history.Versions(deck.DeckId);
        foreach (var version in deckVersions)
        {
            Console.WriteLine($"{version.Number,3} {version.SavedAt:yyy-MM-dd HH:mm} {version.Sha} {version.Message}");
        }
        return 0;
    }
    Console.Error.WriteLine($"No deck matches \"{query}\".");
    return 1;
}
