namespace MagicDiff.Cards;

/// <summary>
/// The card index as it is kept on disk: one printing per Arena id, and when Scryfall's file was
/// downloaded. See docs/player-log.md, under "Building the index".
/// </summary>
public record StoredCardIndex(IReadOnlyDictionary<int, CardPrinting> Cards, DateTimeOffset DownloadedAt);
