using System.Text;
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

    private const string AnyMessage = "+1 Siege Rhino";

    // --- The file -------------------------------------------------------------------------------

    [Fact]
    public void Writes_the_rendered_snapshot_to_a_file_named_by_the_deck_id()
    {
        var deck = Jeskai(Card(72308, 4));
        var renderedBytes = Encoding.UTF8.GetBytes(SnapshotFormat.Render(deck));

        new SnapshotWriter(RepositoryPath).Save(deck, AnyMessage);

        Assert.Equal(renderedBytes, File.ReadAllBytes(SnapshotPath(JeskaiId)));
    }

    [Fact]
    public void Creates_the_repository_on_the_first_save()
    {
        var firstRun = new SnapshotWriter(RepositoryPath);

        firstRun.Save(Jeskai(Card(72308, 4)), AnyMessage);

        Assert.True(Repository.IsValid(RepositoryPath));
    }

    // --- When to commit -------------------------------------------------------------------------

    [Fact]
    public void Commits_a_deck_saved_for_the_first_time()
    {
        var writer = new SnapshotWriter(RepositoryPath);

        var committed = writer.Save(Jeskai(Card(72308, 4)), AnyMessage);

        Assert.True(committed);
        Assert.Equal(1, CommitCount());
        Assert.Equal([$"{JeskaiId}.txt"], PathsChangedByLatestCommit());
    }

    [Fact]
    public void Does_not_commit_a_deck_that_has_not_changed()
    {
        var writer = new SnapshotWriter(RepositoryPath);
        writer.Save(Jeskai(Card(72308, 4)), AnyMessage);

        var committed = writer.Save(Jeskai(Card(72308, 4)), AnyMessage);

        Assert.False(committed);
        Assert.Equal(1, CommitCount());
    }

    [Fact]
    public void Does_not_commit_the_same_deck_sent_in_a_different_order()
    {
        var writer = new SnapshotWriter(RepositoryPath);
        writer.Save(Jeskai(Card(72308, 4), Card(86856, 1)), AnyMessage);

        var committed = writer.Save(Jeskai(Card(86856, 1), Card(72308, 4)), AnyMessage);

        Assert.False(committed);
    }

    [Fact]
    public void Commits_again_when_the_deck_changes()
    {
        var writer = new SnapshotWriter(RepositoryPath);
        writer.Save(Jeskai(Card(72308, 4)), AnyMessage);

        var committed = writer.Save(Jeskai(Card(72308, 3)), AnyMessage);

        Assert.True(committed);
        Assert.Equal(2, CommitCount());
    }

    [Fact]
    public void A_commit_only_touches_the_deck_that_was_saved()
    {
        var writer = new SnapshotWriter(RepositoryPath);
        writer.Save(Jeskai(Card(72308, 4)), AnyMessage);

        writer.Save(Other(Card(70205, 4)), AnyMessage);

        Assert.Equal([$"{OtherId}.txt"], PathsChangedByLatestCommit());
    }

    [Fact]
    public void Picks_up_an_existing_repository_instead_of_starting_over()
    {
        new SnapshotWriter(RepositoryPath).Save(Jeskai(Card(72308, 4)), AnyMessage);
        var restarted = new SnapshotWriter(RepositoryPath);

        restarted.Save(Jeskai(Card(72308, 3)), AnyMessage);

        Assert.Equal(2, CommitCount());
    }

    // --- What the commit says -------------------------------------------------------------------

    [Fact]
    public void Commits_with_the_message_given()
    {
        var writer = new SnapshotWriter(RepositoryPath);

        writer.Save(Jeskai(Card(72308, 4)), "+2 Thoughtseize, -1 Reanimate");

        var message = InRepository(repo => repo.Head.Tip.Message);
        Assert.Equal("+2 Thoughtseize, -1 Reanimate", message.TrimEnd('\n'));
    }

    // --- Who commits ----------------------------------------------------------------------------

    [Fact]
    public void Signs_commits_with_the_tool_identity()
    {
        var writer = new SnapshotWriter(RepositoryPath);

        writer.Save(Jeskai(Card(72308, 4)), AnyMessage);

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
        var writer = new SnapshotWriter(RepositoryPath);

        writer.Save(Jeskai(Card(72308, 4)), AnyMessage, SavedInArena);

        var (author, committer) = LatestCommitDates();
        Assert.Equal(ToTheSecond(SavedInArena), author);
        Assert.Equal(ToTheSecond(SavedInArena), committer);
        Assert.Equal(SavedInArena.Offset, author.Offset);
        Assert.Equal(SavedInArena.Offset, committer.Offset);
    }

    [Fact]
    public void Without_a_save_date_the_commit_is_dated_now()
    {
        var writer = new SnapshotWriter(RepositoryPath);
        var before = ToTheSecond(DateTimeOffset.UtcNow);

        writer.Save(Jeskai(Card(72308, 4)), AnyMessage, savedAt: null);

        var after = DateTimeOffset.UtcNow;
        var (author, committer) = LatestCommitDates();
        Assert.InRange(author, before, after);
        Assert.InRange(committer, before, after);
    }

    [Fact]
    public void The_save_date_stays_out_of_the_snapshot()
    {
        var writer = new SnapshotWriter(RepositoryPath);
        writer.Save(Jeskai(Card(72308, 4)), AnyMessage, SavedInArena);

        var committed = writer.Save(Jeskai(Card(72308, 4)), AnyMessage, SavedInArena.AddDays(1));

        Assert.False(committed);
        Assert.Equal(1, CommitCount());
    }

    // --- Reading the last version back ----------------------------------------------------------

    [Fact]
    public void Reads_back_the_last_committed_version()
    {
        var latest = new Deck(JeskaiId, "Jeskai Control", "Historic", [Card(72308, 3)], [Card(70205, 2)]);
        var writer = new SnapshotWriter(RepositoryPath);
        writer.Save(Jeskai(Card(72308, 4)), AnyMessage);
        writer.Save(latest, AnyMessage);

        var lastSaved = writer.LastSaved(JeskaiId);

        Assert.Equivalent(latest, lastSaved, strict: true);
    }

    [Fact]
    public void Returns_nothing_for_a_deck_never_committed()
    {
        var writer = new SnapshotWriter(RepositoryPath);
        writer.Save(Other(Card(70205, 4)), AnyMessage);

        var lastSaved = writer.LastSaved(JeskaiId);

        Assert.Null(lastSaved);
    }

    [Fact]
    public void Returns_nothing_when_the_history_has_no_commits()
    {
        var writer = new SnapshotWriter(RepositoryPath);

        var lastSaved = writer.LastSaved(JeskaiId);

        Assert.Null(lastSaved);
    }

    [Fact]
    public void Reads_the_committed_version_not_the_file_on_disk()
    {
        var committed = Jeskai(Card(72308, 4));
        var writer = new SnapshotWriter(RepositoryPath);
        writer.Save(committed, AnyMessage);
        File.WriteAllText(SnapshotPath(JeskaiId), SnapshotFormat.Render(Jeskai(Card(72308, 1))));

        var lastSaved = writer.LastSaved(JeskaiId);

        Assert.Equivalent(committed, lastSaved, strict: true);
    }
}
