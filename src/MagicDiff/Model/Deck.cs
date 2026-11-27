namespace MagicDiff.Model;

public record Deck(Guid DeckId, string Name, string? Format, IReadOnlyList<DeckCard> MainDeck, IReadOnlyList<DeckCard> Sideboard)
{
    public Guid DeckId { get; } = DeckId;
    public string Name { get; } = Name;
    public string? Format { get; } = Format;
    public IReadOnlyList<DeckCard> MainDeck { get; } = MainDeck;
    public IReadOnlyList<DeckCard> Sideboard { get; } = Sideboard;
}
 public record DeckCard(
    int CardId,
    int Quantity
 );