using MagicDiff.Model;

namespace MagicDiff.Snapshots;

/// <summary>
/// Renders a deck as the text of its snapshot file. The format is specified in
/// docs/architecture.md, under "Snapshots are deterministic plain text". Only the text: putting it
/// on disk and committing it is the snapshot writer's job.
/// </summary>
public static class SnapshotFormat
{
    public static string Render(Deck deck)
    {
        IEnumerable<string> lines = 
            new List<string>([$"Name: {deck.Name}", $"Format: {deck.Format ?? "unknown"}"])
            .Concat(Section("Deck", deck.MainDeck))
            .Concat(Section("Sideboard", deck.Sideboard));

        return string.Join("\n", lines) + "\n";

        static IEnumerable<DeckCard> Normalize(IEnumerable<DeckCard> cards) => cards
            .GroupBy(c => c.CardId)
            .Select(g => new DeckCard(g.Key, g.Sum(c => c.Quantity)))
            .OrderBy(c => c.CardId);

        static IEnumerable<string> Section(string header, IEnumerable<DeckCard> cards) =>
            new [] {"", header}.Concat(Normalize(cards).Select(card => $"{card.Quantity} {card.CardId}"));
    }
}
