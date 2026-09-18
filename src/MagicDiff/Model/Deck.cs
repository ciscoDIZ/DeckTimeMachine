namespace MagicDiff.Model;

public record Deck(
    Guid DeckId,
    string? Name,
    List<DeckAttribute> Attributes,
    string? Description,
    int DeckTileId,
    int DeckArtId)
{
    public Guid DeckId { get; set; } = DeckId;
    public string? Name { get; set; } = Name;
    public List<DeckAttribute> Attributes { get; set; } = Attributes;
    public string? Description { get; set; } = Description;
    public int DeckTileId { get; set; } = DeckTileId;
    public int DeckArtId { get; set; } = DeckArtId;
}

public record DeckAttribute(string? Name, string? Value)
{
    public string? Name { get; set; } = Name;
    public string? Value { get; set; } = Value;
}

public record PreferredCosmetic(
    string? Avatar,
    string? Sleeve,
    string? Pet,
    string? Title,
    List<string?> Emotes)
{
    public string? Avatar { get; set; } = Avatar;
    public string? Sleeve { get; set; } = Sleeve;
    public string? Pet { get; set; } = Pet;
    public string? Title { get; set; } = Title;
    public List<string?> Emotes { get; set; } = Emotes;
}