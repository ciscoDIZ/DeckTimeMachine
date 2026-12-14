using MagicDiff.Cards;

namespace MagicDiff.Diffing;

/// <summary>
/// Writes a commit's message from a deck's diff and the cards it touches, already resolved. See
/// docs/architecture.md, under "The commit message".
/// </summary>
public static class CommitMessage
{
    public static string For(DeckDiff diff, IReadOnlyDictionary<int, CardPrinting> cards) =>
        throw new NotImplementedException();
}
