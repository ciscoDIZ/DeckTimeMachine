using System.Globalization;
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
        var lines = text.Split('\n');
        var next = 0;
      
        var name = Field("Name: ");                                                                                                                                                                                                                                                                                  
        var format = Field("Format: ");                                                                                                                                                                                                                                                                              
        var mainDeck = Section("Deck");                                                                                                                                                                                                                                                                              
        var sideboard = Section("Sideboard"); 
        if (next != lines.Length - 1) throw Broken();  
      
        return new(
            DeckId: deckId, 
            Name: name, 
            Format: format == "unknown" ? null : format, 
            MainDeck: mainDeck, 
            Sideboard: sideboard
        );
        string Line() => next < lines.Length ? lines[next++] : throw Broken();
        string Field(string prefix) =>
            Line() is var line && line.StartsWith(prefix) ? line[prefix.Length..] : throw Broken();
        List<DeckCard> Section(string header)
        {
            if (Line() != "" || Line() != header) throw Broken();
            List<DeckCard> cards = [];
            while (next < lines.Length && lines[next] != "") cards.Add(Card(Line()));
            return cards;
        }
        DeckCard Card(string line) => line.Split(' ') is [var quantity, var id]
            ? new DeckCard(Number(id), Number(quantity))
            : throw Broken();
        static int Number(string s) => int.Parse(s, NumberStyles.None, CultureInfo.InvariantCulture);
        FormatException Broken() => new($"The snapshot of deck {deckId} is not one Render wrote, near line {next}.");
    }
}
