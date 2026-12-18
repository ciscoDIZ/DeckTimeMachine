namespace MagicDiff.Snapshots;

/// <summary>
/// Reads back the history <see cref="SnapshotWriter"/> writes. It only reads: a repository that does
/// not exist is an empty history, and is not created.
/// </summary>
public sealed class DeckHistory(string repositoryPath)
{
    /// <summary>Every deck, the most recently saved first.</summary>
    public IReadOnlyList<DeckSummary> Decks() => throw new NotImplementedException();

    /// <summary>The decks whose name contains the query, ignoring case, or whose id starts with it.</summary>
    public IReadOnlyList<DeckSummary> Find(string query) => throw new NotImplementedException();

    /// <summary>The versions of one deck, the newest first.</summary>
    public IReadOnlyList<DeckVersion> Versions(Guid deckId) => throw new NotImplementedException();
}
