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
    public static DeckDiff Between(Deck? before, Deck after)
    {
        var mainDeckChanges = Diffing(before?.MainDeck, after.MainDeck);
        var sideboardChanges = Diffing(before?.Sideboard, after.Sideboard);

        return new DeckDiff(
            OldName: before?.Name, 
            NewName: after.Name, 
            OldFormat: before?.Format,
            NewFormat: after.Format, 
            MainDeck: mainDeckChanges, 
            Sideboard: sideboardChanges
        );

        List<CardChange> Diffing(IReadOnlyList<DeckCard>? beforeCards, IReadOnlyList<DeckCard> afterCards)
        {
            var beforeGrouping = beforeCards?
                .GroupBy(g => g.CardId)
                .ToDictionary(
                    g => g.Key, 
                    g => g.Select(c => c.Quantity).Sum()
                ) ?? new Dictionary<int, int>();
            var afterGrouping = afterCards
                .GroupBy(g => g.CardId)
                .ToDictionary(
                    g => g.Key, 
                    g => g.Select(c => c.Quantity).Sum()
                );
            var ids = beforeGrouping.Keys.Union(afterGrouping.Keys).ToHashSet();
            List<CardChange> changes = [];
            foreach (var id in ids)
            {
                var delta = afterGrouping.GetValueOrDefault(id) - beforeGrouping.GetValueOrDefault(id);
                if (delta != 0) changes.Add(new CardChange(id, delta));
            }
            changes.Sort((a, b) => a.CardId - b.CardId);
            return changes;
        }
    }

    public bool IsEmpty => OldName == NewName && OldFormat == NewFormat && MainDeck.Count == 0  && Sideboard.Count == 0;
}
