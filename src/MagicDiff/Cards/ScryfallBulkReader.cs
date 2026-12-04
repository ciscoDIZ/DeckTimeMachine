using Microsoft.Extensions.Logging;

namespace MagicDiff.Cards;

/// <summary>
/// Reads the printings that carry an Arena id out of Scryfall's <c>default_cards</c> bulk file,
/// one JSON line at a time. See docs/player-log.md, under "Building the index".
/// </summary>
public static class ScryfallBulkReader
{
    public static IEnumerable<CardPrinting> Read(IEnumerable<string> lines, ILogger? logger = null) =>
        throw new NotImplementedException();
}
