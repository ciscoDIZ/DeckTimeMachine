using System.Globalization;
using LibGit2Sharp;
using MagicDiff.Importing;
using MagicDiff.Logs;
using MagicDiff.Snapshots;

namespace MagicDiff.Tests;

/// <summary>
/// The log is faked, the repository is not. The importer's job is deciding which saves reach
/// git, so every test reads the answer back from a real repository in a fresh directory.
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
        new LogImporter(new FakeLogSource(log), new SnapshotWriter(RepositoryPath)).Import();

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
    /// hold. Only the values change; the structure is still the bytes Arena wrote.
    /// </summary>
    private static string SaveLine(
        DateTimeOffset? at = null, Guid? deckId = null, bool withoutFirstCard = false, bool withoutDate = false)
    {
        var line = File.ReadLines(Path.Combine("Fixtures", "deck-upsert-v3.log"))
            .Single(l => l.StartsWith("[UnityCrossThreadLogger]==> DeckUpsertDeckV3 ", StringComparison.Ordinal));

        line = withoutDate
            ? Replace(line, $$"""
                              ,{\"name\":\"LastUpdated\",\"value\":\"\\\"{{FixtureDate}}\\\"\"}
                              """, "")
            : Replace(line, FixtureDate,
                (at ?? Saved).ToString("yyyy-MM-ddTHH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture));
        if (deckId is { } id) line = Replace(line, JeskaiId.ToString(), id.ToString());
        if (withoutFirstCard) line = Replace(line, FirstCard, "");
        return line;

        static string Replace(string line, string fragment, string with)
        {
            // A fragment that is not there would leave the line untouched, and the test would pass
            // while proving nothing.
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

    public void Dispose()
    {
        if (!Directory.Exists(_root)) return;

        // Git writes its object files read-only, and on Windows a read-only file cannot be deleted.
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }
        Directory.Delete(_root, recursive: true);
    }

    // --- A first read ---------------------------------------------------------------------------

    [Fact]
    public void Commits_every_save_in_the_log()
    {
        var made = Import(
            SaveLine(at: Saved),
            SaveLine(at: Saved.AddMinutes(5), withoutFirstCard: true));

        Assert.Equal(2, made);
        Assert.Equal(2, CommitCount());
    }

    [Fact]
    public void The_latest_save_is_what_the_history_ends_on()
    {
        Import(
            SaveLine(at: Saved),
            SaveLine(at: Saved.AddMinutes(5), withoutFirstCard: true));

        Assert.DoesNotContain("91482", CommittedSnapshot(JeskaiId));
    }

    [Fact]
    public void Ignores_everything_in_the_log_that_is_not_a_save()
    {
        // The whole fixture: scene changes, Unity chatter and the server's echo around one save.
        var made = Import(File.ReadLines(Path.Combine("Fixtures", "deck-upsert-v3.log")).ToArray());

        Assert.Equal(1, made);
    }

    // --- Reading the same log again -------------------------------------------------------------

    [Fact]
    public void Reading_the_same_log_again_commits_nothing()
    {
        // The case the whole design is for. After v2 is committed, a re-read meets v1 first, and
        // v1 differs from what is on disk: without the date check it would be committed again,
        // and then v2 on top of it, recording a change undone and redone that was made once.
        //
        // Both dates carry a fraction, as Arena's always do, while git keeps whole seconds. A
        // save compared at full precision against its own commit looks newer than it, and would
        // be committed again.
        string[] log =
        [
            SaveLine(at: Saved),
            SaveLine(at: Saved.AddMinutes(5), withoutFirstCard: true),
        ];
        Import(log);

        var made = Import(log);

        Assert.Equal(0, made);
        Assert.Equal(2, CommitCount());
    }

    [Fact]
    public void Commits_only_the_saves_made_since_the_last_read()
    {
        // Arena keeps appending to the same Player.log, so the next read starts from the top
        // again with new saves at the end.
        Import(SaveLine(at: Saved));

        var made = Import(
            SaveLine(at: Saved),
            SaveLine(at: Saved.AddMinutes(5), withoutFirstCard: true));

        Assert.Equal(1, made);
        Assert.Equal(2, CommitCount());
        Assert.DoesNotContain("91482", CommittedSnapshot(JeskaiId));
    }

    [Fact]
    public void A_save_in_the_same_second_as_the_last_commit_is_already_in_the_history()
    {
        // Git keeps whole seconds, so this is as fine as the comparison can be. Two saves within
        // one second can only be a double click, which sends the same deck twice: decided on
        // 2026-12-01 that nothing worth keeping is lost by skipping the second.
        Import(SaveLine(at: Saved));

        var made = Import(SaveLine(at: Saved.AddMilliseconds(100), withoutFirstCard: true));

        Assert.Equal(0, made);
    }

    [Fact]
    public void A_save_later_in_the_same_minute_as_the_last_commit_is_new()
    {
        // The second above is the only window a save is skipped in. Seconds compared on their own,
        // within a matching minute, would also skip this one: 10:39:57 against a commit at
        // 10:39:42 reads as already there, and a real change made fifteen seconds later is lost.
        Import(SaveLine(at: Saved));

        var made = Import(SaveLine(at: Saved.AddSeconds(15), withoutFirstCard: true));

        Assert.Equal(1, made);
        Assert.DoesNotContain("91482", CommittedSnapshot(JeskaiId));
    }

    // --- One history per deck -------------------------------------------------------------------

    [Fact]
    public void Each_deck_is_compared_with_its_own_history()
    {
        // One repository holds every deck. A save is old only relative to the last commit of its
        // own deck: another deck committed later says nothing about it.
        Import(SaveLine(at: Saved.AddHours(1)));

        var made = Import(SaveLine(at: Saved, deckId: OtherId));

        Assert.Equal(1, made);
        Assert.Equal(1, CommitsTouching(OtherId));
    }

    [Fact]
    public void Reading_again_after_commits_dated_out_of_order_commits_nothing()
    {
        // The deck above was committed after another, with an older date: a child older than its
        // parent. That is routine here, not a corner case. A history walked by date loses track
        // of such commits, and the deck's saves would look new on every read.
        string[] log =
        [
            SaveLine(at: Saved.AddHours(1)),
            SaveLine(at: Saved, deckId: OtherId),
            SaveLine(at: Saved.AddMinutes(5), deckId: OtherId, withoutFirstCard: true),
        ];
        Import(log);

        var made = Import(log);

        Assert.Equal(0, made);
        Assert.Equal(3, CommitCount());
    }

    // --- Saves without a date -------------------------------------------------------------------

    [Fact]
    public void Commits_a_changed_deck_saved_without_a_date()
    {
        // With nothing to compare against the history, the save goes to the writer, which still
        // commits only what changed. It is dated with the clock (see SnapshotWriterTests).
        Import(SaveLine(at: Saved));

        var made = Import(SaveLine(withoutDate: true, withoutFirstCard: true));

        Assert.Equal(1, made);
    }

    [Fact]
    public void Does_not_commit_an_unchanged_deck_saved_without_a_date()
    {
        Import(SaveLine(at: Saved));

        var made = Import(SaveLine(withoutDate: true));

        Assert.Equal(0, made);
    }
}
