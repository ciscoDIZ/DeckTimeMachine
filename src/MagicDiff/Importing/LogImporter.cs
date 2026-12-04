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
            if (writer.Save(deckSave.Deck, deckSave.LastUpdated))
            {
                commits++;
            }
        }
        return commits;
    }
}
