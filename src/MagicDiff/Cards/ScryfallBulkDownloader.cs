namespace MagicDiff.Cards;

/// <summary>
/// Downloads Scryfall's <c>default_cards</c> bulk file and builds the card index from it, without
/// keeping the file. See docs/player-log.md, under "Building the index".
/// </summary>
public static class ScryfallBulkDownloader
{
    public static Task<IReadOnlyDictionary<int, CardPrinting>> DownloadAsync(
        HttpClient http, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
