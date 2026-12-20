using System.Globalization;
using LibGit2Sharp;
using MagicDiff.Model;
using static LibGit2Sharp.FileStatus;

namespace MagicDiff.Snapshots;

/// <summary>
/// Puts a deck's snapshot at <c>{deck_id}.txt</c> in the history repository and commits it, but
/// only when the file actually changed. The text itself comes from <see cref="SnapshotFormat"/>.
/// See docs/architecture.md, under "The repository: where it lives and how it is organised".
/// </summary>
public class SnapshotWriter(string repositoryPath)
{
    /// <summary>
    /// Returns whether a commit was made. The commit is dated <paramref name="savedAt"/>, the
    /// moment Arena recorded the save, or the current time when there is none.
    /// </summary>
    public bool Save(Deck deck, string message, DateTimeOffset? savedAt = null)
    {
        using var repository = OpenRepository(repositoryPath);
        var path = Path.Combine(repositoryPath, $"{deck.DeckId}.txt");
        var content = SnapshotFormat.Render(deck);

        File.WriteAllText(path, content);
        if (repository.RetrieveStatus(path) != Unaltered)
        {
            Commands.Stage(repository, path);
            Commit();
            return true;
        }

        return false;

        void Commit()
        {
            var signature = new Signature(
                new Identity("Deck Time Machine", "deck-time-machine@localhost"),
                savedAt ?? DateTimeOffset.Now
            );
            repository.Commit(message, signature, signature);
        }
    }

    /// <summary>The deck as committed at HEAD, or null when it has no commit.</summary>
    public Deck? LastSaved(Guid deckId)
    {
        using var repository = OpenRepository(repositoryPath);
        var entry = repository.Head.Tip?[$"{deckId}.txt"];

        if (entry?.Target is Blob blob)
        {
            return SnapshotFormat.Parse(deckId: deckId, text: blob.GetContentText());
        }

        return null;
    }

    /// <summary>
    /// Whether the deck already has a commit dated in the same second as <paramref name="savedAt"/>
    /// with this same snapshot. Any of its commits counts, not only the last one.
    /// </summary>
    public bool HasVersion(Deck deck, DateTimeOffset savedAt)
    {
        using var repository = new Repository(repositoryPath);
        var entries = repository.Commits.QueryBy($"{deck.DeckId}.txt",
            new CommitFilter { SortBy = CommitSortStrategies.Topological }).ToList();
        var format = "yyyy-MM-dd hh:mm:ss";
        var parsed = SnapshotFormat.Render(deck);
        foreach (var logEntry in entries)
        {
            if (logEntry.Commit.Author.When.ToUnixTimeSeconds() == savedAt.ToUnixTimeSeconds())
            {
                var commit = logEntry.Commit;
                var entry = commit[$"{deck.DeckId}.txt"];
                if (entry.Target is Blob blob)
                {
                    if (parsed == blob.GetContentText()) return true;
                }
            }
        }
        
        return false;
    }

    private static Repository OpenRepository(string repositoryPath)
    {
        if (!Repository.IsValid(repositoryPath))
        {
            Repository.Init(repositoryPath);
        }

        return new Repository(repositoryPath);
    }

    public DateTimeOffset? LastUpdateAt(Deck deck)
    {
        using var repository = OpenRepository(repositoryPath);
        return repository
            .Commits
            .QueryBy($"{deck.DeckId}.txt", new CommitFilter { SortBy = CommitSortStrategies.Topological })
            .FirstOrDefault()?
            .Commit
            .Author
            .When;
    }
}
