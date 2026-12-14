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

    public static Deck Parse(Guid deckId, string text)
    {
        if (string.IsNullOrWhiteSpace(text) || !text.Contains("Format: ") || !text.Contains("Sideboard"))
        {
            throw new FormatException($"Deck with id {deckId} is not formatted properly.");
        }
        using var reader = new StringReader(text);
        var name = string.Empty;
        var format = string.Empty;
        var parsingDeck = false;
        var parsingSideboard = false;
        List<DeckCard> deck = [];
        List<DeckCard> sideboard = [];
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (line.StartsWith("Name: "))
            {
                name = line.Substring("Name: ".Length).Trim();
            }
            else if (line.StartsWith("Format: "))
            {
                format = line.Substring("Format: ".Length).Trim();
            } else if (line.Contains("Deck"))
            {
                parsingDeck = true;
            }else if (line.Contains("Sideboard"))
            {
                parsingDeck = false;
                parsingSideboard = true;
            }
            else if (parsingDeck)
            {
                var deckLine = line.Trim().Split(' ');
                deck.Add(new DeckCard(Quantity: int.Parse(deckLine[0]), CardId: int.Parse(deckLine[1])));
            }
            else if (parsingSideboard)
            {
                var sideboardLine = line.Trim().Split(' ');
                sideboard.Add(new DeckCard(Quantity: int.Parse(sideboardLine[0]), CardId: int.Parse(sideboardLine[1])));
            }
           
        }

        return new(
            DeckId: deckId, 
            Name: name, 
            Format: format.Equals("unknown", StringComparison.OrdinalIgnoreCase) ? null : format, 
            MainDeck: deck, 
            Sideboard: sideboard
        );
    }
}
