namespace MagicDiff.Model;

public record Summary(
    Guid DeckId,
    string Name)
{
    public Guid DeckId { get; set; } = DeckId;
    public string? Name { get; set; } = Name;
}