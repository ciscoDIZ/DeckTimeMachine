using System.Globalization;
using LibGit2Sharp;
using MagicDiff.Importing;
using MagicDiff.Logs;
using MagicDiff.Snapshots;

namespace MagicDiff.Tests;

/// <summary>
/// The log is faked, the repository is not. The importer's job is deciding which saves reach
/// git, so every test reads the answer back from a real repository in a fresh directory. See
/// docs/architecture.md, under "A save is dated by Arena, not by the moment it is read".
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

    private int Import(params string[] log) =>
        LogImporter.Import(new FakeLogSource(log), new SnapshotWriter(RepositoryPath));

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

        static string ReplaceOrFail(string line, string fragment, string with)
        {
            Assert.Contains(fragment, line);
            return line.Replace(fragment, with);
        }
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
    public void Commits_every_save_in_the_log()
    {
        string[] twoSaves =
        [
            SaveLine(at: Saved),
            SaveLine(at: Saved.AddMinutes(5), withoutFirstCard: true),
        ];

        var made = Import(twoSaves);

        Assert.Equal(2, made);
        Assert.Equal(2, CommitCount());
    }

    [Fact]
    public void The_latest_save_is_what_the_history_ends_on()
    {
        string[] twoSaves =
        [
            SaveLine(at: Saved),
            SaveLine(at: Saved.AddMinutes(5), withoutFirstCard: true),
        ];

        Import(twoSaves);

        Assert.DoesNotContain("91482", CommittedSnapshot(JeskaiId));
    }

    [Fact]
    public void Ignores_everything_in_the_log_that_is_not_a_save()
    {
        var wholeFixture = File.ReadLines(Path.Combine("Fixtures", "deck-upsert-v3.log")).ToArray();

        var made = Import(wholeFixture);

        Assert.Equal(1, made);
    }

    // --- Reading the same log again -------------------------------------------------------------

    [Fact]
    public void Reading_the_same_log_again_commits_nothing()
    {
        string[] v1ThenV2 =
        [
            SaveLine(at: Saved),
            SaveLine(at: Saved.AddMinutes(5), withoutFirstCard: true),
        ];
        Import(v1ThenV2);

        var made = Import(v1ThenV2);

        Assert.Equal(0, made);
        Assert.Equal(2, CommitCount());
    }

    [Fact]
    public void Commits_only_the_saves_made_since_the_last_read()
    {
        Import(SaveLine(at: Saved));
        string[] sameLogGrown =
        [
            SaveLine(at: Saved),
            SaveLine(at: Saved.AddMinutes(5), withoutFirstCard: true),
        ];

        var made = Import(sameLogGrown);

        Assert.Equal(1, made);
        Assert.Equal(2, CommitCount());
        Assert.DoesNotContain("91482", CommittedSnapshot(JeskaiId));
    }

    [Fact]
    public void A_save_in_the_same_second_as_the_last_commit_is_already_in_the_history()
    {
        Import(SaveLine(at: Saved));
        var doubleClick = SaveLine(at: Saved.AddMilliseconds(100), withoutFirstCard: true);

        var made = Import(doubleClick);

        Assert.Equal(0, made);
    }

    [Fact]
    public void A_save_later_in_the_same_minute_as_the_last_commit_is_new()
    {
        Import(SaveLine(at: Saved));
        var fifteenSecondsLater = SaveLine(at: Saved.AddSeconds(15), withoutFirstCard: true);

        var made = Import(fifteenSecondsLater);

        Assert.Equal(1, made);
        Assert.DoesNotContain("91482", CommittedSnapshot(JeskaiId));
    }

    // --- One history per deck -------------------------------------------------------------------

    [Fact]
    public void Each_deck_is_compared_with_its_own_history()
    {
        Import(SaveLine(at: Saved.AddHours(1)));
        var otherDeckSavedEarlier = SaveLine(at: Saved, deckId: OtherId);

        var made = Import(otherDeckSavedEarlier);

        Assert.Equal(1, made);
        Assert.Equal(1, CommitsTouching(OtherId));
    }

    [Fact]
    public void Reading_again_after_commits_dated_out_of_order_commits_nothing()
    {
        string[] childOlderThanParent =
        [
            SaveLine(at: Saved.AddHours(1)),
            SaveLine(at: Saved, deckId: OtherId),
            SaveLine(at: Saved.AddMinutes(5), deckId: OtherId, withoutFirstCard: true),
        ];
        Import(childOlderThanParent);

        var made = Import(childOlderThanParent);

        Assert.Equal(0, made);
        Assert.Equal(3, CommitCount());
    }

    // --- Saves without a date -------------------------------------------------------------------

    [Fact]
    public void Commits_a_changed_deck_saved_without_a_date()
    {
        Import(SaveLine(at: Saved));
        var changedWithoutDate = SaveLine(withoutDate: true, withoutFirstCard: true);

        var made = Import(changedWithoutDate);

        Assert.Equal(1, made);
    }

    [Fact]
    public void Does_not_commit_an_unchanged_deck_saved_without_a_date()
    {
        Import(SaveLine(at: Saved));
        var unchangedWithoutDate = SaveLine(withoutDate: true);

        var made = Import(unchangedWithoutDate);

        Assert.Equal(0, made);
    }
}
