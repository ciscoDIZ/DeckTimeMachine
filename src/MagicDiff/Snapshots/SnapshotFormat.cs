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
        var mainDeck = Normalize(deck.MainDeck);
        var sideboard = Normalize(deck.Sideboard);
        var name = $"Name: {deck.Name}";
        var format = $"Format: {deck.Format ?? "unknown"}";
        List<string> lines = new List<string>([name, format, "", "Deck"]);
        foreach (var card in mainDeck)
        {
            lines.Add($"{card.Quantity} {card.CardId}");
        }
        
        lines.Add("");
        lines.Add("Sideboard");
        foreach (var card in sideboard)
        {
            lines.Add($"{card.Quantity} {card.CardId}");
        }
        
        var render = string.Join("\n", lines) + "\n";
        return render;

        IEnumerable<DeckCard> Normalize(IEnumerable<DeckCard> cards) => cards
            .GroupBy(c => c.CardId)
            .Select(g => new DeckCard(g.Key, g.Sum(c => c.Quantity)))
            .OrderBy(c => c.CardId);
    }
}
