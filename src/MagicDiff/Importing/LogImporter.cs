using MagicDiff.Cards;
using MagicDiff.Diffing;
using MagicDiff.Logs;
using MagicDiff.Parsing;
using MagicDiff.Snapshots;

namespace MagicDiff.Importing;

/// <summary>
/// Reads every deck save out of the log and commits the ones the history does not have yet.
/// See docs/architecture.md, under "A save is dated by Arena, not by the moment it is read".
/// </summary>
public static class LogImporter
{
    /// <summary>Returns how many commits were made.</summary>
    public static int Import(ILogSource source, SnapshotWriter writer)
    {
        int commits = 0;
        var deckSaves = DeckUpsertParser.Parse(source.ReadLines());
        foreach (var deckSave in deckSaves)
        {
            var lastUpdated = writer.LastUpdateAt(deckSave.Deck);
            var isOlder = lastUpdated?.ToUnixTimeSeconds() >= deckSave.LastUpdated?.ToUnixTimeSeconds();
            if (isOlder) continue;
            if (writer.Save(deckSave.Deck, $"Updated {deckSave.Deck.DeckId}", deckSave.LastUpdated))
            {
                commits++;
            }
        }
        return commits;
    }

    /// <summary>Returns how many commits were made, each with a message that says what changed.</summary>
    public static async Task<int> ImportAsync(ILogSource source, SnapshotWriter writer, CardLookup lookup,
        CancellationToken cancellationToken = default)
    {
        int commits = 0;
        var deckSaves = DeckUpsertParser.Parse(source.ReadLines());
        foreach (var deckSave in deckSaves)
        {
            var lastUpdated = writer.LastUpdateAt(deckSave.Deck);
            var isOlder = lastUpdated?.ToUnixTimeSeconds() >= deckSave.LastUpdated?.ToUnixTimeSeconds();
            if (isOlder) continue;
            var before = writer.LastSaved(deckSave.Deck.DeckId);
            var diff = DeckDiff.Between(before: before, after: deckSave.Deck);
            if (diff.IsEmpty) continue;
            List<int> arenaIds = before is not null ?
                [
                    .. diff.MainDeck.Select(c => c.CardId),
                    .. diff.Sideboard.Select(c => c.CardId)
                ] : [];
            var cards = await lookup.ResolveAsync(
                arenaIds: arenaIds, 
                cancellationToken: cancellationToken
                );
            if (writer.Save(deck: deckSave.Deck, message: CommitMessage.For(diff, cards), savedAt: deckSave.LastUpdated)) {
                commits++;
            }
        }
        return commits;
    }
}
