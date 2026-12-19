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
        IReadOnlyDictionary<int, CardPrinting> cards) => throw new NotImplementedException();
}
