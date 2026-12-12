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
    private bool _downloadTried = false; 
    
    public async Task<IReadOnlyDictionary<int, CardPrinting>> ResolveAsync(IEnumerable<int> arenaIds, CancellationToken cancellationToken = default)
    {
        _index ??= CardIndexFile.Load(indexPath);
        if (_index == null)
        {
            if (!_downloadTried)
            {
                try
                {
                    _downloadTried = true;
                    var cards = await download(cancellationToken);
                    _index = new StoredCardIndex(cards, clock.GetUtcNow());
                    CardIndexFile.Save(index: _index, path: indexPath);
                    return cards
                        .Where((p, _) => arenaIds.Contains(p.Value.ArenaId))
                        .ToDictionary(pair => pair.Key, pair => pair.Value);
                }
                catch (Exception)
                {
                    
                }       
            }
        }
        var idsSet = arenaIds.ToHashSet();
        var everyCardIsKnown = idsSet.All(id => _index!.Cards.ContainsKey(id));
        if (everyCardIsKnown)
        {
            return idsSet.ToDictionary(id => id, id => _index!.Cards[id]);
        }
        
        throw new NotImplementedException();
    }
}
