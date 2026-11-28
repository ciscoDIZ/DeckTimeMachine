using MagicDiff.Model;

namespace MagicDiff.Snapshots;

/// <summary>
/// Puts a deck's snapshot at <c>{deck_id}.txt</c> in the history repository and commits it, but
/// only when the file actually changed. The text itself comes from <see cref="SnapshotFormat"/>.
/// See docs/architecture.md, under "The repository: where it lives and how it is organised".
/// </summary>
public class SnapshotWriter(string repositoryPath)
{
    /// <summary>Returns whether a commit was made.</summary>
    public bool Save(Deck deck) => throw new NotImplementedException();
}
