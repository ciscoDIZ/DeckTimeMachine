using LibGit2Sharp;
using MagicDiff.Model;
using MagicDiff.Snapshots;

namespace MagicDiff.Tests;

/// <summary>
/// Each test gets a fresh directory and a real git repository, opened with LibGit2Sharp to check
/// what was committed. Nothing here is faked: the writer's whole job is the disk and git, so a fake
/// of either would only test the fake.
/// </summary>
public sealed class SnapshotWriterTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "dtm-tests", Guid.NewGuid().ToString("N"));

    /// <summary>A directory inside the test root that does not exist yet, as on a first run.</summary>
    private string RepositoryPath => Path.Combine(_root, "decks");

    private static readonly Guid JeskaiId = Guid.Parse("b0c3a886-3994-429c-8c3f-d63d3d78fa3c");
    private static readonly Guid OtherId = Guid.Parse("0f1e2d3c-4b5a-4968-8776-655443322110");

    private static Deck Jeskai(params DeckCard[] mainDeck) =>
        new(JeskaiId, "Jeskai Stella-Copy", "Timeless", mainDeck, []);

    private static Deck Other(params DeckCard[] mainDeck) =>
        new(OtherId, "Boros Aggro", "Standard", mainDeck, []);

    private static DeckCard Card(int id, int quantity) => new(id, quantity);

    private string SnapshotPath(Guid deckId) => Path.Combine(RepositoryPath, $"{deckId}.txt");

    /// <summary>
    /// Runs a query with the repository open. LibGit2Sharp loads a commit's author, tree and parents
    /// lazily, so a <see cref="Commit"/> must not outlive the <see cref="Repository"/> it came from:
    /// whatever a test needs is read here, before the repository is closed.
    /// </summary>
    private T InRepository<T>(Func<Repository, T> query)
    {
        using var repo = new Repository(RepositoryPath);
        return query(repo);
    }

    private int CommitCount() => InRepository(repo => repo.Commits.Count());

    /// <summary>The paths the latest commit changed relative to its parent, or all of them for the first one.</summary>
    private List<string> PathsChangedByLatestCommit() => InRepository(repo =>
    {
        var latest = repo.Head.Tip;
        var parentTree = latest.Parents.FirstOrDefault()?.Tree;
        return repo.Diff.Compare<TreeChanges>(parentTree, latest.Tree).Select(c => c.Path).ToList();
    });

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

    // --- The file -------------------------------------------------------------------------------

    [Fact]
    public void Writes_the_rendered_snapshot_to_a_file_named_by_the_deck_id()
    {
        var deck = Jeskai(Card(72308, 4));

        new SnapshotWriter(RepositoryPath).Save(deck);

        // Compared as bytes, not as text: a writer that changed the line endings or added a BOM on
        // the way to the disk would undo what SnapshotFormat guarantees.
        Assert.Equal(
            System.Text.Encoding.UTF8.GetBytes(SnapshotFormat.Render(deck)),
            File.ReadAllBytes(SnapshotPath(JeskaiId)));
    }

    [Fact]
    public void Creates_the_repository_on_the_first_save()
    {
        // On a first run neither the directory nor the repository exists yet.
        new SnapshotWriter(RepositoryPath).Save(Jeskai(Card(72308, 4)));

        Assert.True(Repository.IsValid(RepositoryPath));
    }

    // --- When to commit -------------------------------------------------------------------------

    [Fact]
    public void Commits_a_deck_saved_for_the_first_time()
    {
        var committed = new SnapshotWriter(RepositoryPath).Save(Jeskai(Card(72308, 4)));

        Assert.True(committed);
        Assert.Equal(1, CommitCount());
        Assert.Equal([$"{JeskaiId}.txt"], PathsChangedByLatestCommit());
    }

    [Fact]
    public void Does_not_commit_a_deck_that_has_not_changed()
    {
        // Every launch republishes every deck at login. Without this, each launch would add a
        // commit per deck that records nothing.
        var writer = new SnapshotWriter(RepositoryPath);
        writer.Save(Jeskai(Card(72308, 4)));

        var committed = writer.Save(Jeskai(Card(72308, 4)));

        Assert.False(committed);
        Assert.Equal(1, CommitCount());
    }

    [Fact]
    public void Does_not_commit_the_same_deck_sent_in_a_different_order()
    {
        // The snapshot is what decides "unchanged", not the save as Arena sent it.
        var writer = new SnapshotWriter(RepositoryPath);
        writer.Save(Jeskai(Card(72308, 4), Card(86856, 1)));

        Assert.False(writer.Save(Jeskai(Card(86856, 1), Card(72308, 4))));
    }

    [Fact]
    public void Commits_again_when_the_deck_changes()
    {
        var writer = new SnapshotWriter(RepositoryPath);
        writer.Save(Jeskai(Card(72308, 4)));

        var committed = writer.Save(Jeskai(Card(72308, 3)));

        Assert.True(committed);
        Assert.Equal(2, CommitCount());
    }

    [Fact]
    public void A_commit_only_touches_the_deck_that_was_saved()
    {
        // One repository holds every deck, and a deck's history is the commits that touch its
        // file. A commit that swept in another deck's file would show up in that deck's history.
        var writer = new SnapshotWriter(RepositoryPath);
        writer.Save(Jeskai(Card(72308, 4)));
        writer.Save(Other(Card(70205, 4)));

        Assert.Equal([$"{OtherId}.txt"], PathsChangedByLatestCommit());
    }

    [Fact]
    public void Picks_up_an_existing_repository_instead_of_starting_over()
    {
        // The app is restarted all the time. A second writer on the same path must continue the
        // history the first one left.
        new SnapshotWriter(RepositoryPath).Save(Jeskai(Card(72308, 4)));

        new SnapshotWriter(RepositoryPath).Save(Jeskai(Card(72308, 3)));

        Assert.Equal(2, CommitCount());
    }

    // --- Who commits ----------------------------------------------------------------------------

    [Fact]
    public void Signs_commits_with_the_tool_identity()
    {
        // LibGit2Sharp does not fall back to the user's git configuration, and a user with no git
        // configured at all must still get a history. The identity is fixed, and it also marks in
        // `git log` which commits the tool wrote.
        new SnapshotWriter(RepositoryPath).Save(Jeskai(Card(72308, 4)));

        var (author, committer) = InRepository(repo => (repo.Head.Tip.Author.Name, repo.Head.Tip.Committer.Name));
        Assert.Equal("Deck Time Machine", author);
        Assert.Equal("Deck Time Machine", committer);
    }

    // --- When it was committed ------------------------------------------------------------------

    /// <summary>The <c>LastUpdated</c> of the deck-upsert-v3.log fixture, at full precision.</summary>
    private static readonly DateTimeOffset SavedInArena =
        new DateTimeOffset(2026, 9, 7, 10, 39, 42, TimeSpan.FromHours(1)).AddTicks(5_768_820);

    /// <summary>Git keeps whole seconds: anything finer is lost on the way into a commit.</summary>
    private static DateTimeOffset ToTheSecond(DateTimeOffset when) =>
        new(when.Ticks - when.Ticks % TimeSpan.TicksPerSecond, when.Offset);

    private (DateTimeOffset Author, DateTimeOffset Committer) LatestCommitDates() =>
        InRepository(repo => (repo.Head.Tip.Author.When, repo.Head.Tip.Committer.When));

    [Fact]
    public void Dates_the_commit_with_when_the_deck_was_saved()
    {
        // The log is read again on every run. Dated by the clock, the same save would land at a
        // different time on each import, and a match in v2 would go to whichever version happened
        // to be imported last rather than the one that was live when it was played.
        new SnapshotWriter(RepositoryPath).Save(Jeskai(Card(72308, 4)), SavedInArena);

        var (author, committer) = LatestCommitDates();
        Assert.Equal(ToTheSecond(SavedInArena), author);
        Assert.Equal(ToTheSecond(SavedInArena), committer);

        // Equality above compares instants only. A commit converted to UTC or to the machine's
        // zone would pass it, and `git log` would show the player a time they never saw.
        Assert.Equal(TimeSpan.FromHours(1), author.Offset);
        Assert.Equal(TimeSpan.FromHours(1), committer.Offset);
    }

    [Fact]
    public void Without_a_save_date_the_commit_is_dated_now()
    {
        // A save whose LastUpdated is missing or unreadable is still worth keeping. Once
        // committed, the date stays in git and does not move when the log is read again.
        var before = ToTheSecond(DateTimeOffset.UtcNow);

        new SnapshotWriter(RepositoryPath).Save(Jeskai(Card(72308, 4)), savedAt: null);

        var after = DateTimeOffset.UtcNow;
        var (author, committer) = LatestCommitDates();
        Assert.InRange(author, before, after);
        Assert.InRange(committer, before, after);
    }

    [Fact]
    public void The_save_date_stays_out_of_the_snapshot()
    {
        // The date belongs to the commit. In the file it would make every save of an unchanged
        // deck look like a change, and every diff carry a line of noise.
        var writer = new SnapshotWriter(RepositoryPath);
        writer.Save(Jeskai(Card(72308, 4)), SavedInArena);

        var committed = writer.Save(Jeskai(Card(72308, 4)), SavedInArena.AddDays(1));

        Assert.False(committed);
        Assert.Equal(1, CommitCount());
    }
}
