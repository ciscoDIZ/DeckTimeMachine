using System.CommandLine;
using MagicDiff.Cards;
using MagicDiff.Cards.Scryfall;
using MagicDiff.Diffing;
using MagicDiff.Importing;
using MagicDiff.Logs;
using MagicDiff.Snapshots;

var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "DeckTimeMachine");
var lookup = new CardLookup(Path.Combine(appData, "card-index.json"), async token =>
{
    Console.Error.WriteLine("Downloading the card index…");
    using var http = new HttpClient();
    return await ScryfallBulkDownloader.DownloadAsync(http, token);
}, TimeProvider.System);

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
list.SetAction((result) => List(query: result.GetValue(deckArgument), path: result.GetValue(repoOption)));

var diff = new Command("diff", "Show what changed between two versions of a deck");
var diffDeckArgument = new Argument<string>("deck")
{
    Description = "Part of the deck's name, or the start of its id"
};
var fromArgument = new Argument<int?>("from")
{
    Description = "The version to start from, by its number in dtm list. By default, the one before the last",
    Arity = ArgumentArity.ZeroOrOne
};
var toArgument = new Argument<int?>("to")
{
    Description = "The version to compare it with. By default, the last one",
    Arity = ArgumentArity.ZeroOrOne
};
diff.Arguments.Add(diffDeckArgument);
diff.Arguments.Add(fromArgument);
diff.Arguments.Add(toArgument);
diff.Options.Add(repoOption);
diff.SetAction((result, ct) => Diff(
    query: result.GetValue(diffDeckArgument)!,
    from: result.GetValue(fromArgument),
    to: result.GetValue(toArgument),
    path: result.GetValue(repoOption),
    ct: ct)
);

var root = new RootCommand("Deck Time Machine");
root.Subcommands.Add(import);
root.Subcommands.Add(list);
root.Subcommands.Add(diff);
return await root.Parse(args).InvokeAsync();


async Task<int> Import(string? log, string? repo, CancellationToken ct)
{
    var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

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
            var saves =
                await LogImporter.ImportAsync(new FileLogSource(file), new SnapshotWriter(repoPath), lookup, ct);
            var commits = saves.Count == 1 ? "commit" : "commits";
            Console.WriteLine($"{Path.GetFileName(file)}: {saves.Count} {commits}");
            if (saves.Count == 0) continue;
            var nameWidth = saves.Max(save => save.Deck.Length);
            foreach (var save in saves)
            {
                Console.WriteLine($"  {save.DeckId.ToString()[..7]} {save.Deck.PadRight(nameWidth)}  {save.Message}");
            }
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
            var result = $"{deckSummary.LastSaved:yyyy-MM-dd HH:mm} " +
                         $"{deckSummary.Name.PadRight(nameWidth)} " +
                         $"{Format(deckSummary).PadRight(formatWidth)} " +
                         $"{deckSummary.Versions,5} {versions}";
            Console.WriteLine(result);
        }

        return 0;
    }

    var deck = FindDeck(history, query);
    if (deck is null)
    {
        return 1;
    }

    Console.WriteLine($"{deck.Name} · {Format(deck)}");
    var deckVersions = history.Versions(deck.DeckId);
    foreach (var version in deckVersions)
    {
        Console.WriteLine($"{version.Number,3} {version.SavedAt:yyyy-MM-dd HH:mm} {version.Sha} {version.Message}");
    }

    return 0;
}

async Task<int> Diff(string query, int? from, int? to, string? path, CancellationToken ct)
{
    var history = new DeckHistory(path ?? Path.Combine(
        appData,
        "decks"));
    var deckSummary = FindDeck(history, query);
    if (deckSummary == null)
    {
        return 1;
    }

    var start = from ?? deckSummary.Versions - 1;
    var end = to ?? deckSummary.Versions;
    var deckFrom = history.DeckAt(deckSummary.DeckId, start);
    var deckTo = history.DeckAt(deckSummary.DeckId, end);
    if (deckFrom == null)
    {
        var message = from is null
            ? $"\"{deckSummary.Name}\" has only one version"
            : $"\"{deckSummary.Name}\" has no version {start}";
        Console
            .Error
            .WriteLine(message);
        return 1;
    }

    if (deckTo == null)
    {
        Console
            .Error
            .WriteLine($"\"{deckSummary.Name}\" has no version {end}");
        return 1;
    }

    Console.WriteLine($"{deckSummary.Name} · {start} → {end}");
    var deckDiff = DeckDiff.Between(deckFrom, deckTo);
    if (deckDiff.IsEmpty)
    {
        Console.WriteLine("No changes.");
        return 0;
    }

    if (deckDiff.OldName != deckDiff.NewName)
        Console.WriteLine($"Renamed {deckDiff.OldName} → {deckDiff.NewName}");
    if (deckDiff.OldFormat != deckDiff.NewFormat)
        Console.WriteLine($"Format {deckDiff.OldFormat ?? "unknown"} → {deckDiff.NewFormat ?? "unknown"}");
    var cardIds = deckDiff.MainDeck
        .Concat(deckDiff.Sideboard)
        .Concat(deckDiff.Commander)
        .Concat(deckDiff.Companion)
        .Select(change => change.CardId);
    var cards = await lookup.ResolveAsync(cardIds, ct);
    var commander = NamedChange.From(deckDiff.Commander, cards);
    var companion = NamedChange.From(deckDiff.Companion, cards);
    var mainDeck = NamedChange.From(deckDiff.MainDeck, cards);
    var sideboard = NamedChange.From(deckDiff.Sideboard, cards);
    var hasNoCardChanges =
                commander.Count == 0
                && companion.Count == 0 && mainDeck.Count == 0
                && sideboard.Count == 0
                && deckDiff.OldName == deckDiff.NewName
                && deckDiff.OldFormat == deckDiff.NewFormat;
    if (hasNoCardChanges)
    {
        Console.WriteLine("Only printings changed.");
        return 0;
    }

    PrintSection("Commander", commander);
    PrintSection("Companion", companion);
    PrintSection("Deck", mainDeck);
    PrintSection("Sideboard", sideboard);
    return 0;

    void PrintSection(string section, IReadOnlyList<NamedChange> changes)
    {
        if (changes.Count == 0) return;
        Console.WriteLine(section);
        foreach (var cardChange in changes)
        {
            Console.WriteLine($"{cardChange.Delta:+0;-0} {cardChange.Card}");
        }
    }
}

DeckSummary? FindDeck(DeckHistory history, string query)
{
    var findResult = history.Find(query: query);
    if (findResult.Count > 1)
    {
        Console.Error.WriteLine($"\"{query}\" matches {findResult.Count} decks. Type more of the name, or use the id:");
        foreach (var deckSummary in findResult)
        {
            Console.Error.WriteLine($"{deckSummary.DeckId.ToString()[.. 7]} {deckSummary.Name}");
        }

        return null;
    }

    if (findResult.Count == 1)
    {
        return findResult[0];
    }

    Console.Error.WriteLine($"No deck matches \"{query}\".");
    return null;
}
