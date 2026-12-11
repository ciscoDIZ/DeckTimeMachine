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
    public Task<IReadOnlyDictionary<int, CardPrinting>> ResolveAsync(
        IEnumerable<int> arenaIds, CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }
}
