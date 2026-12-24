namespace MagicDiff.Cards;

/// <summary>
/// Resolves an Arena id to its printing. An id repeated under different names is left out, so it
/// reads as unknown. See docs/player-log.md, under "Building the index".
/// </summary>
public static class CardIndex
{
    public static IReadOnlyDictionary<int, CardPrinting> Build(IEnumerable<CardPrinting> printings) =>
        printings
            .GroupBy((c) => c.ArenaId)
            .Where(g => g.Select(s => s.Name).Distinct().Count() == 1)
            .ToDictionary(grouping => grouping.Key, grouping => grouping.First());

    /// <summary>The cards, plus the printings whose id they do not have.</summary>
    public static IReadOnlyDictionary<int, CardPrinting> Complete(
        IReadOnlyDictionary<int, CardPrinting> cards, IEnumerable<CardPrinting> printings) =>
        cards.Values
            .UnionBy(printings, card => card.ArenaId)
            .ToDictionary(card => card.ArenaId);
}
