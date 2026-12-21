using MagicDiff.Model;

namespace MagicDiff.Diffing;

/// <summary>
/// What changed between two versions of a deck: its name, its format, and each card's change in
/// copies, per section and by id. No names and no git. See docs/architecture.md, under "The
/// commit message".
/// </summary>
public sealed record DeckDiff(
    string? OldName,
    string NewName,
    string? OldFormat,
    string? NewFormat,
    IReadOnlyList<CardChange> MainDeck,
    IReadOnlyList<CardChange> Sideboard)
{
    public IReadOnlyList<CardChange> Commander { get; init; } = [];

    public IReadOnlyList<CardChange> Companion { get; init; } = [];

    public static DeckDiff Between(Deck? before, Deck after)
    {
        var mainDeckChanges = Changes(before?.MainDeck, after.MainDeck);
        var sideboardChanges = Changes(before?.Sideboard, after.Sideboard);
        var commanderChanges = Changes(before?.Commander, after.Commander);
        var companionChanges = Changes(before?.Companion, after.Companion);

        return new DeckDiff(
            OldName: before?.Name,
            NewName: after.Name,
            OldFormat: before?.Format,
            NewFormat: after.Format,
            MainDeck: mainDeckChanges,
            Sideboard: sideboardChanges
        )
        {
            Commander = commanderChanges,
            Companion = companionChanges
        };

        List<CardChange> Changes(IReadOnlyList<DeckCard>? beforeCards, IReadOnlyList<DeckCard> afterCards)
        {
            var beforeGrouping = Counts(beforeCards ?? []);
            var afterGrouping = Counts(afterCards);
            var ids = beforeGrouping.Keys.Union(afterGrouping.Keys);
            List<CardChange> changes = [];
            foreach (var id in ids)
            {
                var delta = afterGrouping.GetValueOrDefault(id) - beforeGrouping.GetValueOrDefault(id);
                if (delta != 0) changes.Add(new CardChange(id, delta));
            }

            changes.Sort((a, b) => a.CardId.CompareTo(b.CardId));
            return changes;
        }

        Dictionary<int, int> Counts(IReadOnlyList<DeckCard> changes)
        {
            return changes.GroupBy(g => g.CardId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(c => c.Quantity).Sum()
                );
        }
    }

    public bool IsEmpty => OldName == NewName && 
                           OldFormat == NewFormat && 
                           MainDeck.Count == 0 && 
                           Sideboard.Count == 0 &&
                           Commander.Count == 0 &&
                           Companion.Count == 0;
}
