using MagicDiff.Cards;

namespace MagicDiff.Diffing;

/// <summary>
/// A card's change in copies within one section, by name: what a player reads, whatever the
/// printings. <paramref name="Card"/> is <c>[arena:id]</c> when the card is unknown.
/// </summary>
public sealed record NamedChange(string Card, int Delta)
{
    /// <summary>
    /// Adds up the printings of each card and leaves out those that cancel out. Additions come
    /// first, then removals; by name within each, with the unknown cards last.
    /// </summary>
    public static IReadOnlyList<NamedChange> From(
        IReadOnlyList<CardChange> changes,
        IReadOnlyDictionary<int, CardPrinting> cards) => changes
        .GroupBy(change => cards.TryGetValue(change.CardId, out var card)
            ? (card.Name, UnknownId: (int?)null)
            : (Name: (string?)null, UnknownId: (int?)change.CardId))
        .ToDictionary(
            group => group.Key,
            group => group.Select(change => change.Delta).Sum()
        )
        .Where(pair => pair.Value != 0)
        .OrderBy(pair => pair.Value < 0)
        .ThenBy(pair => pair.Key.UnknownId is not null)
        .ThenBy(pair => pair.Key.Name, StringComparer.Ordinal)
        .ThenBy(pair => pair.Key.UnknownId)
        .Select(pair =>
            new NamedChange(Card: pair.Key.UnknownId == null ? pair.Key.Name! : $"[arena:{pair.Key.UnknownId}]",
                Delta: pair.Value))
        .ToList();
}
