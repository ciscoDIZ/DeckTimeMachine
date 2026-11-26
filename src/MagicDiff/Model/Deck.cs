namespace MagicDiff.Model;

public record Deck(Guid? DeckId, string Name, string? Format, IReadOnlyList<DeckCard> MainDeck, IReadOnlyList<DeckCard> Sideboard)
{
    public Guid? DeckId { get; set; } = DeckId;
    public string? Name { get; set; } = Name;
    public string? Format { get; set; } = Format;
    public IReadOnlyList<DeckCard> MainDeck { get; set; } = MainDeck;
    public IReadOnlyList<DeckCard> Sideboard { get; set; } = Sideboard;
}
 public record DeckCard(
    int CardId,
    int Quantity
 );