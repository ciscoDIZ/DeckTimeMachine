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
    /// <summary>Returns the commits made, in order: none for a save the history already has.</summary>
    public static async Task<IReadOnlyList<ImportedSave>> ImportAsync(ILogSource source, SnapshotWriter writer,
        CardLookup lookup,
        CancellationToken cancellationToken = default)
    {
        List<ImportedSave> importedSaves = [];
        var deckSaves = StartHookParser.Parse(source.ReadLines())
            .Concat(DeckUpsertParser.Parse(source.ReadLines()));
        foreach (var deckSave in deckSaves)
        {
            var lastUpdated = writer.LastUpdateAt(deckSave.Deck);
            var isOlder = lastUpdated?.ToUnixTimeSeconds() > deckSave.LastUpdated?.ToUnixTimeSeconds();
            if (isOlder) continue;
            var hasVersion = deckSave.LastUpdated is { } savedAt &&
                             writer.HasVersion(deckSave.Deck, savedAt: savedAt);
            if (hasVersion) continue;
            var before = writer.LastSaved(deckSave.Deck.DeckId);
            var diff = DeckDiff.Between(before: before, after: deckSave.Deck);
            if (diff.IsEmpty) continue;
            List<int> arenaIds = before is not null
                ?
                [
                    .. diff.MainDeck.Select(c => c.CardId),
                    .. diff.Sideboard.Select(c => c.CardId),
                    .. diff.Commander.Select(c => c.CardId),
                    .. diff.Companion.Select(c => c.CardId)
                ]
                : [];
            var cards = await lookup.ResolveAsync(
                arenaIds: arenaIds,
                cancellationToken: cancellationToken
            );
            var message = CommitMessage.For(diff, cards);
            if (writer.Save(deck: deckSave.Deck, message: message, savedAt: deckSave.LastUpdated))
            {
                importedSaves.Add(new(
                    DeckId: deckSave.Deck.DeckId,
                    Deck: deckSave.Deck.Name,
                    Message: message.Split('\n')[0]
                ));
            }
        }

        return importedSaves;
    }
}
