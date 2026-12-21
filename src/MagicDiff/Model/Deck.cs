namespace MagicDiff.Model;

public record Deck(Guid DeckId, string Name, string? Format, IReadOnlyList<DeckCard> MainDeck, IReadOnlyList<DeckCard> Sideboard)
{
    public Guid DeckId { get; } = DeckId;
    public string Name { get; } = Name;
    public string? Format { get; } = Format;
    public IReadOnlyList<DeckCard> MainDeck { get; } = MainDeck;
    public IReadOnlyList<DeckCard> Sideboard { get; } = Sideboard;

    /// <summary>A Brawl deck's commander: Arena's <c>CommandZone</c>. Empty for any other deck.</summary>
    public IReadOnlyList<DeckCard> Commander { get; init; } = [];

    /// <summary>
    /// The companion: Arena's <c>Companions</c>. Arena keeps the card in the sideboard too, so this
    /// only says which of those cards it is.
    /// </summary>
    public IReadOnlyList<DeckCard> Companion { get; init; } = [];
}
