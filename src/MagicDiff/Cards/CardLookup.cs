using MagicDiff.Cards.Scryfall;

namespace MagicDiff.Cards;

/// <summary>
/// Resolves Arena ids to printings, downloading the card index again when one is unknown. See
/// docs/player-log.md, under "When to refresh it".
/// </summary>
public sealed class CardLookup(
    string indexPath,
    Func<CancellationToken, Task<IReadOnlyDictionary<int, CardPrinting>>> download,
    TimeProvider clock)
{
    private StoredCardIndex? _index;
    private bool _downloadTried;

    public async Task<IReadOnlyDictionary<int, CardPrinting>> ResolveAsync(IEnumerable<int> arenaIds,
        CancellationToken cancellationToken = default)
    {
        _index ??= CardIndexFile.Load(indexPath);
        var downloadedAt = _index?.DownloadedAt;
        var elapsed = clock.GetUtcNow() - downloadedAt;
        var downloadedLessThanADayAgo = elapsed >= TimeSpan.Zero && elapsed < TimeSpan.FromDays(1);
        var idsSet = arenaIds.ToHashSet();
        var everyCardIsKnown = _index != null && idsSet.All(id => _index.Cards.ContainsKey(id));
        if (idsSet.Any() && !everyCardIsKnown && !downloadedLessThanADayAgo && !_downloadTried)
        {
            return await TryToDownload();
        }

        return GetOffline();

        async Task<IReadOnlyDictionary<int, CardPrinting>> TryToDownload()
        {
            try
            {
                _downloadTried = true;
                var cards = await download(cancellationToken);
                _index = new StoredCardIndex(cards, clock.GetUtcNow());
                return TryToSave();
            }
            catch (ScryfallDownloadException)
            {
                return GetOffline();
            }
        }

        IReadOnlyDictionary<int, CardPrinting> TryToSave()
        {
            try
            {
                CardIndexFile.Save(index: _index, path: indexPath);
                return GetOffline();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return GetOffline();
            }
        }
        
        IReadOnlyDictionary<int, CardPrinting> GetOffline()
        {
            return _index == null
                ? new Dictionary<int, CardPrinting>()
                : idsSet.Where(_index.Cards.ContainsKey).ToDictionary(id => id, id => _index.Cards[id]);
        }
    }
}
