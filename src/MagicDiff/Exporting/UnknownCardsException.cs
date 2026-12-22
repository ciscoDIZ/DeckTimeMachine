namespace MagicDiff.Exporting;

/// <summary>
/// The deck holds cards the index does not know. Arena imports a card by its name, and rejects a
/// line with only an id, so there is no text to export.
/// </summary>
public sealed class UnknownCardsException(IReadOnlyList<int> cardIds)
    : Exception($"Cards not in the index: {string.Join(", ", cardIds)}")
{
    /// <summary>Every unknown card of the deck, once each, in order of id.</summary>
    public IReadOnlyList<int> CardIds { get; } = cardIds;
}
