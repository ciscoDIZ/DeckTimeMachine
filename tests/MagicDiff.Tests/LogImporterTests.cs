using System.Globalization;
using LibGit2Sharp;
using MagicDiff.Cards;
using MagicDiff.Cards.Scryfall;
using MagicDiff.Importing;
using MagicDiff.Logs;
using MagicDiff.Snapshots;

namespace MagicDiff.Tests;

/// <summary>
/// The log and the card index's download are faked, the repository is not. The importer's job is
/// deciding which saves reach git and what each commit says, so every test reads the answer back
/// from a real repository in a fresh directory. See docs/architecture.md, under "A save is dated by
/// Arena, not by the moment it is read" and "The commit message".
/// </summary>
public sealed class LogImporterTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "dtm-tests", Guid.NewGuid().ToString("N"));

    private string RepositoryPath => Path.Combine(_root, "decks");

    /// <summary>A log that is a fixed list of lines, as if read from a file.</summary>
    private sealed class FakeLogSource(params string[] lines) : ILogSource
    {
        public IEnumerable<string> ReadLines() => lines;
    }

    private static readonly CardPrinting First = new(91482, "First Card", "tst", "1");
    private static readonly CardPrinting Third = new(82116, "Third Card", "tst", "3");

    private int _downloads;

    private Task<IReadOnlyDictionary<int, CardPrinting>> DownloadIndex(CancellationToken cancellationToken)
    {
        _downloads++;
        return Task.FromResult<IReadOnlyDictionary<int, CardPrinting>>(
            new[] { First, Third }.ToDictionary(card => card.ArenaId));
    }

    private Task<IReadOnlyList<ImportedSave>> Import(params string[] log) => Import(DownloadIndex, log);

    private Task<IReadOnlyList<ImportedSave>> Import(
        Func<CancellationToken, Task<IReadOnlyDictionary<int, CardPrinting>>> download, params string[] log) =>
        LogImporter.ImportAsync(
            new FakeLogSource(log),
            new SnapshotWriter(RepositoryPath),
            new CardLookup(Path.Combine(_root, "card-index.json"), download, TimeProvider.System));

    // --- Building saves -------------------------------------------------------------------------

    private static readonly Guid JeskaiId = Guid.Parse("b0c3a886-3994-429c-8c3f-d63d3d78fa3c");
    private static readonly Guid OtherId = Guid.Parse("0f1e2d3c-4b5a-4968-8776-655443322110");

    private const string FixtureDate = "2026-09-07T10:39:42.576882+01:00";
    private const string FirstCard = """{\"cardId\":91482,\"quantity\":4},""";

    /// <summary>The fixture's own LastUpdated. Like every date Arena writes, it has a fraction.</summary>
    private static readonly DateTimeOffset Saved = DateTimeOffset.Parse(FixtureDate, CultureInfo.InvariantCulture);

    /// <summary>
    /// The one real save line from deck-upsert-v3.log, with its date, deck or contents varied.
    /// Unlike the parser's edge cases these are not built by deletion alone: the parser is not
    /// under test here, and a session of several saves needs dates and ids the fixture does not
    /// hold. Only the values change; the structure is still the bytes Arena wrote. A fragment it
    /// cannot find fails the test, rather than leaving the line untouched and proving nothing.
    /// </summary>
    private static string SaveLine(
        DateTimeOffset? at = null, Guid? deckId = null, bool withoutFirstCard = false, bool withoutDate = false)
    {
        var line = File.ReadLines(Path.Combine("Fixtures", "deck-upsert-v3.log"))
            .Single(l => l.StartsWith("[UnityCrossThreadLogger]==> DeckUpsertDeckV3 ", StringComparison.Ordinal));

        line = withoutDate
            ? ReplaceOrFail(line, $$"""
                              ,{\"name\":\"LastUpdated\",\"value\":\"\\\"{{FixtureDate}}\\\"\"}
                              """, "")
            : ReplaceOrFail(line, FixtureDate,
                (at ?? Saved).ToString("yyyy-MM-ddTHH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture));
        if (deckId is { } id) line = ReplaceOrFail(line, JeskaiId.ToString(), id.ToString());
        if (withoutFirstCard) line = ReplaceOrFail(line, FirstCard, "");
        return line;
    }

    private static string WithCopies(string line, CardPrinting card, int from, int to) =>
        ReplaceOrFail(line, Entry(card, from), Entry(card, to));

    private static string Renamed(string line, string name) =>
        ReplaceOrFail(line, """\"Name\":\"Jeskai Stella-Copy\",""", $$"""\"Name\":\"{{name}}\",""");

    private static string WithFormat(string line, string format) =>
        ReplaceOrFail(line,
            """{\"name\":\"Format\",\"value\":\"Timeless\"}""",
            $$"""{\"name\":\"Format\",\"value\":\"{{format}}\"}""");

    private static string WithCommander(string line, CardPrinting card) =>
        ReplaceOrFail(line, """\"CommandZone\":[]""", $$"""\"CommandZone\":[{{Entry(card, 1)}}]""");

    private static string WithCompanion(string line, CardPrinting card) =>
        ReplaceOrFail(line, """\"Companions\":[]""", $$"""\"Companions\":[{{Entry(card, 1)}}]""");

    private static string Entry(CardPrinting card, int copies) =>
        $$"""{\"cardId\":{{card.ArenaId}},\"quantity\":{{copies}}}""";

    private static string ReplaceOrFail(string line, string fragment, string with)
    {
        Assert.Contains(fragment, line);
        return line.Replace(fragment, with);
    }

    // --- Reading the result back ----------------------------------------------------------------

    private T InRepository<T>(Func<Repository, T> query)
    {
        using var repo = new Repository(RepositoryPath);
        return query(repo);
    }

    private int CommitCount() => InRepository(repo => repo.Commits.Count());

    /// <summary>
    /// Walked in topological order, not by date. Commits are dated by Arena, so a child can be
    /// older than its parent, and LibGit2Sharp 0.32's date-ordered file history then misses
    /// commits or throws <see cref="KeyNotFoundException"/>. See docs/architecture.md.
    /// </summary>
    private int CommitsTouching(Guid deckId) =>
        InRepository(repo => repo.Commits.QueryBy(
            $"{deckId}.txt", new CommitFilter { SortBy = CommitSortStrategies.Topological }).Count());

    private List<string> MessagesOldestFirst() =>
        InRepository(repo => repo.Commits
            .QueryBy(new CommitFilter { SortBy = CommitSortStrategies.Topological | CommitSortStrategies.Reverse })
            .Select(commit => commit.Message.TrimEnd('\n'))
            .ToList());

    /// <summary>The deck's snapshot as committed at HEAD, not as it sits on disk.</summary>
    private string CommittedSnapshot(Guid deckId) =>
        InRepository(repo => ((Blob)repo.Head.Tip[$"{deckId}.txt"].Target).GetContentText());

    /// <summary>
    /// Git writes its object files read-only, and Windows refuses to delete a read-only file.
    /// </summary>
    public void Dispose()
    {
        if (!Directory.Exists(_root)) return;

        MakeEveryFileWritable();
        Directory.Delete(_root, recursive: true);

        void MakeEveryFileWritable()
        {
            foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
        }
    }

    // --- A first read ---------------------------------------------------------------------------

    [Fact]
    public async Task Commits_every_save_in_the_log()
    {
        string[] twoSaves =
        [
            SaveLine(at: Saved),
            SaveLine(at: Saved.AddMinutes(5), withoutFirstCard: true),
        ];

        var made = await Import(twoSaves);

        Assert.Equal(2, made.Count);
        Assert.Equal(2, CommitCount());
    }

    [Fact]
    public async Task The_latest_save_is_what_the_history_ends_on()
    {
        string[] twoSaves =
        [
            SaveLine(at: Saved),
            SaveLine(at: Saved.AddMinutes(5), withoutFirstCard: true),
        ];

        await Import(twoSaves);

        Assert.DoesNotContain("91482", CommittedSnapshot(JeskaiId));
    }

    [Fact]
    public async Task Ignores_everything_in_the_log_that_is_not_a_save()
    {
        var wholeFixture = File.ReadLines(Path.Combine("Fixtures", "deck-upsert-v3.log")).ToArray();

        var made = await Import(wholeFixture);

        Assert.Single(made);
    }

    // --- Reading the same log again -------------------------------------------------------------

    [Fact]
    public async Task Reading_the_same_log_again_commits_nothing()
    {
        string[] v1ThenV2 =
        [
            SaveLine(at: Saved),
            SaveLine(at: Saved.AddMinutes(5), withoutFirstCard: true),
        ];
        await Import(v1ThenV2);

        var made = await Import(v1ThenV2);

        Assert.Empty(made);
        Assert.Equal(2, CommitCount());
    }

    [Fact]
    public async Task Commits_only_the_saves_made_since_the_last_read()
    {
        await Import(SaveLine(at: Saved));
        string[] sameLogGrown =
        [
            SaveLine(at: Saved),
            SaveLine(at: Saved.AddMinutes(5), withoutFirstCard: true),
        ];

        var made = await Import(sameLogGrown);

        Assert.Single(made);
        Assert.Equal(2, CommitCount());
        Assert.DoesNotContain("91482", CommittedSnapshot(JeskaiId));
    }

    [Fact]
    public async Task A_save_later_in_the_same_minute_as_the_last_commit_is_new()
    {
        await Import(SaveLine(at: Saved));
        var fifteenSecondsLater = SaveLine(at: Saved.AddSeconds(15), withoutFirstCard: true);

        var made = await Import(fifteenSecondsLater);

        Assert.Single(made);
        Assert.DoesNotContain("91482", CommittedSnapshot(JeskaiId));
    }

    // --- Changes that keep the date -------------------------------------------------------------

    /// <summary>
    /// Arena does not move <c>LastUpdated</c> when only the name changes:
    /// <code>
    /// login   LastUpdated 2026-12-03T10:15:32.7763498Z   DTM import test
    /// save    LastUpdated 2026-12-03T10:15:32.7763498Z   DTM import test (name changes)
    /// </code>
    /// </summary>
    [Fact]
    public async Task Commits_a_rename_that_keeps_the_date()
    {
        await Import(SaveLine(at: Saved));
        var renamed = Renamed(SaveLine(at: Saved), "Jeskai Prowess");

        var made = await Import(renamed);

        Assert.Equal([new ImportedSave(JeskaiId, "Jeskai Prowess", "Renamed Jeskai Stella-Copy → Jeskai Prowess")], made);
    }

    [Fact]
    public async Task Commits_a_change_of_format_that_keeps_the_date()
    {
        await Import(SaveLine(at: Saved));
        var otherFormat = WithFormat(SaveLine(at: Saved), "Historic");

        var made = await Import(otherFormat);

        Assert.Equal([new ImportedSave(JeskaiId, "Jeskai Stella-Copy", "Format Timeless → Historic")], made);
    }

    /// <summary>
    /// Both versions have the same date, so the date alone cannot tell that the old name is
    /// already in the history. Compared only with the last commit, every read would add two:
    /// one back to the old name and one to the new.
    /// </summary>
    [Fact]
    public async Task Reading_a_rename_that_keeps_the_date_again_commits_nothing()
    {
        string[] oldNameThenNew =
        [
            SaveLine(at: Saved),
            Renamed(SaveLine(at: Saved), "Jeskai Prowess"),
        ];
        await Import(oldNameThenNew);

        var made = await Import(oldNameThenNew);

        Assert.Empty(made);
        Assert.Equal(2, CommitCount());
    }

    /// <summary>
    /// The same instant can be written with another offset: <c>10:39:42+01:00</c> is
    /// <c>09:39:42+00:00</c>.
    /// </summary>
    [Fact]
    public async Task Recognises_a_version_whose_date_comes_with_another_offset()
    {
        await Import(SaveLine(at: Saved), Renamed(SaveLine(at: Saved), "Jeskai Prowess"));
        var oldNameInUtc = SaveLine(at: Saved.ToUniversalTime());

        var made = await Import(oldNameInUtc);

        Assert.Empty(made);
    }

    [Fact]
    public async Task Skips_an_older_save_even_if_the_name_is_different()
    {
        await Import(SaveLine(at: Saved));
        var olderWithOtherName = Renamed(SaveLine(at: Saved.AddMinutes(-5)), "Jeskai Prowess");

        var made = await Import(olderWithOtherName);

        Assert.Empty(made);
    }

    // --- Commander and companion ----------------------------------------------------------------

    [Fact]
    public async Task Keeps_the_commander_of_a_save()
    {
        var brawl = WithCommander(WithFormat(SaveLine(), "Brawl"), First);

        await Import(brawl);

        Assert.Contains("\nCommander\n1 91482\n", CommittedSnapshot(JeskaiId));
    }

    [Fact]
    public async Task Names_a_commander_that_comes_in()
    {
        await Import(WithFormat(SaveLine(at: Saved, withoutFirstCard: true), "Brawl"));
        var withCommander = WithCommander(WithFormat(SaveLine(at: Saved.AddMinutes(1), withoutFirstCard: true), "Brawl"), First);

        var made = await Import(withCommander);

        Assert.Equal([new ImportedSave(JeskaiId, "Jeskai Stella-Copy", "+1 First Card (commander)")], made);
    }

    /// <summary>
    /// What the first import after this change finds: a deck already in the history, read again
    /// with the same date and, now, its companion. The companion is also among the sideboard's
    /// cards, so only its role is new.
    /// </summary>
    [Fact]
    public async Task Adds_the_companion_to_a_deck_already_in_the_history()
    {
        await Import(SaveLine(at: Saved));
        var withCompanion = WithCompanion(SaveLine(at: Saved), Third);

        var made = await Import(withCompanion);
        var again = await Import(SaveLine(at: Saved), withCompanion);

        Assert.Equal([new ImportedSave(JeskaiId, "Jeskai Stella-Copy", "+1 Third Card (companion)")], made);
        Assert.Empty(again);
    }

    // --- One history per deck -------------------------------------------------------------------

    [Fact]
    public async Task Each_deck_is_compared_with_its_own_history()
    {
        await Import(SaveLine(at: Saved.AddHours(1)));
        var otherDeckSavedEarlier = SaveLine(at: Saved, deckId: OtherId);

        var made = await Import(otherDeckSavedEarlier);

        Assert.Single(made);
        Assert.Equal(1, CommitsTouching(OtherId));
    }

    [Fact]
    public async Task Reading_again_after_commits_dated_out_of_order_commits_nothing()
    {
        string[] childOlderThanParent =
        [
            SaveLine(at: Saved.AddHours(1)),
            SaveLine(at: Saved, deckId: OtherId),
            SaveLine(at: Saved.AddMinutes(5), deckId: OtherId, withoutFirstCard: true),
        ];
        await Import(childOlderThanParent);

        var made = await Import(childOlderThanParent);

        Assert.Empty(made);
        Assert.Equal(3, CommitCount());
    }

    // --- Saves without a date -------------------------------------------------------------------

    [Fact]
    public async Task Commits_a_changed_deck_saved_without_a_date()
    {
        await Import(SaveLine(at: Saved));
        var changedWithoutDate = SaveLine(withoutDate: true, withoutFirstCard: true);

        var made = await Import(changedWithoutDate);

        Assert.Single(made);
    }

    [Fact]
    public async Task Does_not_commit_an_unchanged_deck_saved_without_a_date()
    {
        await Import(SaveLine(at: Saved));
        var unchangedWithoutDate = SaveLine(withoutDate: true);

        var made = await Import(unchangedWithoutDate);

        Assert.Empty(made);
    }

    // --- What each commit says ------------------------------------------------------------------

    [Fact]
    public async Task Announces_the_first_save_of_a_deck_as_created()
    {
        var firstSave = SaveLine();

        await Import(firstSave);

        Assert.Equal(["Created Jeskai Stella-Copy (60 + 15)"], MessagesOldestFirst());
        Assert.Equal(0, _downloads);
    }

    [Fact]
    public async Task Describes_each_change_in_its_commit_message()
    {
        var twoMoreThirds = WithCopies(SaveLine(at: Saved.AddMinutes(5)), Third, from: 2, to: 4);
        var oneMoreFirstAndOneLessThird = WithCopies(
            WithCopies(SaveLine(at: Saved.AddMinutes(10)), Third, from: 2, to: 3), First, from: 4, to: 5);

        await Import(SaveLine(at: Saved), twoMoreThirds, oneMoreFirstAndOneLessThird);

        Assert.Equal(
            ["Created Jeskai Stella-Copy (60 + 15)", "+2 Third Card", "+1 First Card, -1 Third Card"],
            MessagesOldestFirst());
    }

    [Fact]
    public async Task Commits_with_raw_ids_when_the_index_cannot_be_downloaded()
    {
        string[] twoSaves =
        [
            SaveLine(at: Saved),
            SaveLine(at: Saved.AddMinutes(5), withoutFirstCard: true),
        ];

        var made = await Import(_ => throw new ScryfallDownloadException("Scryfall is down"), twoSaves);

        Assert.Equal(2, made.Count);
        Assert.Equal(["Created Jeskai Stella-Copy (60 + 15)", "-4 [arena:91482]"], MessagesOldestFirst());
    }

    [Fact]
    public async Task Skips_a_save_that_changes_nothing()
    {
        await Import(SaveLine(at: Saved));
        var sameDeckLater = SaveLine(at: Saved.AddMinutes(5));

        var made = await Import(sameDeckLater);

        Assert.Empty(made);
        Assert.Equal(1, CommitCount());
        Assert.Equal(0, _downloads);
    }

    // --- What the import reports ----------------------------------------------------------------

    /// <summary>Both decks have the fixture's name, so only the id tells them apart.</summary>
    [Fact]
    public async Task Reports_the_deck_and_the_message_of_each_commit_in_order()
    {
        string[] threeSaves =
        [
            SaveLine(at: Saved),
            SaveLine(at: Saved.AddMinutes(5), deckId: OtherId),
            SaveLine(at: Saved.AddMinutes(10), withoutFirstCard: true),
        ];

        var made = await Import(threeSaves);

        Assert.Equal(
            [
                new ImportedSave(JeskaiId, "Jeskai Stella-Copy", "Created Jeskai Stella-Copy (60 + 15)"),
                new ImportedSave(OtherId, "Jeskai Stella-Copy", "Created Jeskai Stella-Copy (60 + 15)"),
                new ImportedSave(JeskaiId, "Jeskai Stella-Copy", "-4 First Card"),
            ],
            made);
    }

    /// <summary>
    /// Two changes whose names do not fit in 72 characters, so the commit's message has a body:
    /// <code>
    /// 2 changes: +1 Asmoranomardicadaistinaculdacar, …
    ///
    /// +1 Asmoranomardicadaistinaculdacar
    /// +1 Jötun Grunt, Keeper of a Very Long Name
    /// </code>
    /// </summary>
    [Fact]
    public async Task Reports_only_the_first_line_of_a_long_message()
    {
        IReadOnlyDictionary<int, CardPrinting> longNames = new Dictionary<int, CardPrinting>
        {
            [First.ArenaId] = First with { Name = "Asmoranomardicadaistinaculdacar" },
            [Third.ArenaId] = Third with { Name = "Jötun Grunt, Keeper of a Very Long Name" },
        };
        var oneMoreOfEach = WithCopies(
            WithCopies(SaveLine(at: Saved.AddMinutes(5)), Third, from: 2, to: 3), First, from: 4, to: 5);

        var made = await Import(_ => Task.FromResult(longNames), SaveLine(at: Saved), oneMoreOfEach);

        Assert.Equal("2 changes: +1 Asmoranomardicadaistinaculdacar, …", made.LastOrDefault()?.Message);
    }

    // --- The login ------------------------------------------------------------------------------

    private static readonly Guid RaphAndMike = Guid.Parse("de9da4ad-2f7c-428f-95e3-256cc4881930");
    private static readonly Guid Precon = Guid.Parse("6af86d5a-8797-4762-b90b-fa77f8b1b0f8");

    /// <summary>
    /// A whole session in four lines: the login's <c>StartHook</c> response with five of the
    /// player's decks and one precon, then a save that edits Raph &amp; Mike. See the table in
    /// Fixtures/README.md for why each deck is there.
    /// <code>
    /// [UnityCrossThreadLogger]12/17/2026 …
    /// &lt;== StartHook(…)
    /// { "DeckSummaries": [ grixis control, Esper Agent Blink (3), Lurrus Tempo, Baron Helmut Zemo,
    ///                      Raph &amp; Mike Reanimator (LastUpdated 2026-10-14), a precon ],
    ///   "DecksInternal": { … the same six … }, … }
    /// [UnityCrossThreadLogger]==> DeckUpsertDeckV3 { … Raph &amp; Mike Reanimator, LastUpdated 2026-12-17 … }
    /// </code>
    /// </summary>
    private static string[] Session() => File.ReadLines(Path.Combine("Fixtures", "start-hook-v3.log")).ToArray();

    [Fact]
    public async Task Commits_every_deck_of_the_login_and_the_save_after_it()
    {
        var session = Session();

        var made = await Import(session);

        Assert.Equal(6, made.Count);
        Assert.Equal(6, CommitCount());
    }

    [Fact]
    public async Task Commits_the_login_before_the_saves_that_follow_it()
    {
        await Import(Session());

        var messages = MessagesOldestFirst();

        Assert.All(messages[..5], message => Assert.StartsWith("Created ", message));
        Assert.DoesNotContain("Created ", messages[5]);
        Assert.Equal(2, CommitsTouching(RaphAndMike));
    }

    [Fact]
    public async Task Dates_each_deck_of_the_login_by_its_last_update()
    {
        var loginOnly = Session()[..3];

        await Import(loginOnly);

        var seeded = InRepository(repo => repo.Commits
            .QueryBy($"{RaphAndMike}.txt", new CommitFilter { SortBy = CommitSortStrategies.Topological })
            .Single().Commit.Author.When);
        Assert.Equal(DateTimeOffset.Parse("2026-10-14T20:08:44+01:00", CultureInfo.InvariantCulture), seeded);
        Assert.Equal(TimeSpan.FromHours(1), seeded.Offset);
    }

    [Fact]
    public async Task Leaves_the_precons_out_of_the_history()
    {
        var session = Session();

        await Import(session);

        Assert.Equal(0, CommitsTouching(Precon));
    }

    [Fact]
    public async Task Reading_the_same_session_again_commits_nothing()
    {
        await Import(Session());

        var made = await Import(Session());

        Assert.Empty(made);
        Assert.Equal(6, CommitCount());
    }
}
