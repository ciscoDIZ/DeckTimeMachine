using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MagicDiff.Cards.Scryfall;

/// <summary>
/// Reads the printings that carry an Arena id out of Scryfall's <c>default_cards</c> bulk file,
/// one JSON line at a time. See docs/player-log.md, under "Building the index".
/// </summary>
public static class ScryfallBulkReader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public static IEnumerable<CardPrinting> Read(IEnumerable<string> lines, ILogger? logger = null)
    {
        logger ??= NullLogger.Instance;
        return lines.Select(l =>
            {
                try
                {
                    return JsonSerializer.Deserialize<CardPrinting>(l, Options);
                }
                catch (JsonException e)
                {
                    logger.LogWarning(e, "Failed to deserialize {Type}. Payload: {Line}", nameof(CardPrinting), l);
                    return null;
                }
            })
            .OfType<CardPrinting>()
            .Where(c => c.ArenaId != 0);
    }
}
