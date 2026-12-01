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
    public bool Save(Deck deck, DateTimeOffset? savedAt = null)
    {
        if (!Repository.IsValid(repositoryPath))
        {
            Repository.Init(repositoryPath);
        }
        using var repository = new Repository(repositoryPath);
        var path = Path.Combine(repositoryPath, $"{deck.DeckId}.txt");
        var content = SnapshotFormat.Render(deck);
        
        File.WriteAllText(path, content);
        if (repository.RetrieveStatus(path) != Unaltered)
        {
            Commands.Stage(repository, path);
            Commit($"Updated {deck.DeckId}");
            return true;
        }  
        
        return false;
        
        void Commit(string message)
        {
            var signature = new Signature(new Identity("Deck Time Machine", "deck-time-machine@localhost"), savedAt ?? DateTimeOffset.Now);
            repository.Commit(message, signature, signature);
        }
    }
}
