using System.CommandLine;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using MagicDiff.Cards;
using MagicDiff.Cards.Scryfall;
using MagicDiff.Cards.SeventeenLands;
using MagicDiff.Diffing;
using MagicDiff.Exporting;
using MagicDiff.Importing;
using MagicDiff.Logs;
using MagicDiff.Snapshots;

// The Windows console defaults to a legacy code page, which has no → or ….
if (OperatingSystem.IsWindows()) Console.OutputEncoding = Encoding.UTF8;

var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "DeckTimeMachine");
var lookup = new CardLookup(Path.Combine(appData, "card-index.json"), async token =>
{
    Console.Error.WriteLine("Downloading the card index…");
    using var http = new HttpClient();
    var scryfallCards = await ScryfallBulkDownloader.DownloadAsync(http, token);
    var seventeenLandsCards = await SeventeenLandsDownloader.DownloadAsync(http, token);
    return CardIndex.Complete(scryfallCards, seventeenLandsCards);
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
var queryArgument = new Argument<string>("deck")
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
diff.Arguments.Add(queryArgument);
diff.Arguments.Add(fromArgument);
diff.Arguments.Add(toArgument);
diff.Options.Add(repoOption);
diff.SetAction((result, ct) => Diff(
    query: result.GetValue(queryArgument)!,
    from: result.GetValue(fromArgument),
    to: result.GetValue(toArgument),
    path: result.GetValue(repoOption),
    ct: ct)
);
var export = new Command("export", "Copy a version of a deck to the clipboard, to import it in Arena");
var versionArgument = new Argument<int?>("version")
{
    Description = "The version to export. By default, the last one",
    Arity = ArgumentArity.ZeroOrOne
};
var printOption = new Option<bool>("--print")
{
    Description = "Print the deck instead of copying it to the clipboard"
};
export.Arguments.Add(queryArgument);
export.Arguments.Add(versionArgument);
export.Options.Add(printOption);
export.Options.Add(repoOption);
export.SetAction((result, ct) => Export(query: result.GetValue(queryArgument), version: result.GetValue(versionArgument), print: result.GetValue(printOption), path: result.GetValue(repoOption), ct));
var root = new RootCommand("Deck Time Machine");
root.Subcommands.Add(import);
root.Subcommands.Add(list);
root.Subcommands.Add(diff);
root.Subcommands.Add(export);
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

    Section("Commander", deckDiff.Commander);
    Section("Companion", deckDiff.Companion);
    Section("Deck", deckDiff.MainDeck);
    Section("Sideboard", deckDiff.Sideboard);
    return 0;

    void Section(string section, IReadOnlyList<CardChange> changes)
    {
        var namedChanges = NamedChange.From(changes, cards);
        var printingChanges = PrintingChange.From(changes, cards);
        if (namedChanges.Count == 0 && printingChanges.Count == 0) return;
        Console.WriteLine(section);
        foreach (var namedChange in namedChanges)
        {
            Console.WriteLine($"{namedChange.Delta:+0;-0} {namedChange.Card}");
        }

        foreach (var printingChange in printingChanges)
        {
            Console.WriteLine(printingChange.Describe());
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

async Task<int> Export(string? query, int? version, bool print, string? path, CancellationToken ct)
{
    if (query == null)
    {
        return 1;
    }
    var history = new DeckHistory(path ?? Path.Combine(
        appData,
        "decks"));
    var deck = FindDeck(history, query);
    if (deck == null)
    {
        return 1;
    }

    var deckVersion = version ?? deck.Versions;
    var currentDeck = history.DeckAt(deck.DeckId, deckVersion);
    if (currentDeck == null)
    {
        Console.Error.WriteLine($"\"{deck.Name}\" has no version {deckVersion}");
        return 1;
    }

    var number = deckVersion;
    var currentVersion = history.Versions(currentDeck.DeckId).FirstOrDefault(v => v.Number == number);
    if (currentVersion == null)
    {
        return 1;
    }

    var deckIds = currentDeck
        .Commander
        .Concat(currentDeck.Companion)
        .Concat(currentDeck.MainDeck)
        .Concat(currentDeck.Sideboard)
        .Select(card => card.CardId);
    var cards = await lookup.ResolveAsync(deckIds, ct);
    string result;
    try
    {
        result = ArenaExport.Render(currentDeck, $"[{currentDeck.DeckId.ToString()[.. 7]}.{currentVersion.Sha}]", cards);
    }
    catch (UnknownCardsException e)
    {
        Console.Error.WriteLine($"\"{currentDeck.Name}\" cannot be exported. Unknown cards:");
        foreach (var cardId in e.CardIds)
        {
            Console.Error.WriteLine($"[arena:{cardId}]");
        }

        return 1;
    }

    if (print)
    {
        Console.WriteLine(result);
        return 0;
    }

    if (!await CopyToClipboard(result))
    {
        Console.Error.WriteLine("Could not copy to the clipboard. Use --print to write the deck instead.");
        return 1;
    }

    Console.Error.WriteLine($"Copied {currentDeck.Name} (version {deckVersion} of {deck.Versions}) to the clipboard.");
    return 0;

    async Task<bool> CopyToClipboard(string text)
    {
        var (command, arguments) = ClipboardCommand();
        // clip.exe only recognises Unicode as UTF-16 with its byte order mark.
        byte[] bytes = OperatingSystem.IsWindows()
            ? [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text)]
            : Encoding.UTF8.GetBytes(text);
        try
        {
            // Only stdin is redirected: wl-copy leaves a process behind that would keep the others open.
            using var process = Process.Start(new ProcessStartInfo(command, arguments)
            {
                RedirectStandardInput = true
            })!;
            await process.StandardInput.BaseStream.WriteAsync(bytes, ct);
            process.StandardInput.Close();
            await process.WaitForExitAsync(ct);
            return process.ExitCode == 0;
        }
        catch (Exception e) when (e is Win32Exception or IOException)
        {
            return false;
        }
    }

    (string Command, string[] Arguments) ClipboardCommand()
    {
        if (OperatingSystem.IsWindows()) return ("clip.exe", []);
        if (OperatingSystem.IsMacOS()) return ("pbcopy", []);
        return string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))
            ? ("xclip", ["-selection", "clipboard"])
            : ("wl-copy", []);
    }
}
