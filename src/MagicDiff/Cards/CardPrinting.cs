namespace MagicDiff.Cards;

/// <summary>
/// One printing of a card, as much of it as a decklist line needs. The Arena id belongs to a
/// printing, not to the card. The collector number is null when the source does not give it. See docs/player-log.md, under "Building the index".
/// </summary>
public record CardPrinting(int ArenaId, string Name, string Set, string? CollectorNumber);
