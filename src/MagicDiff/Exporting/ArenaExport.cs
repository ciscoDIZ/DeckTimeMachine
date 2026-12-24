using MagicDiff.Cards;
using MagicDiff.Model;

namespace MagicDiff.Exporting;

/// <summary>
/// Writes a deck in the format Arena imports from the clipboard. See docs/architecture.md, under
/// "Exporting a version".
/// </summary>
public static class ArenaExport
{
    private const int MaxAllowedLength = 64;
    
    /// <summary>
    /// The deck under the name it had in that version, followed by <paramref name="mark"/>, which
    /// comes with its brackets: <c>[de9da4a.0a8424e]</c>.
    /// </summary>
    public static string Render(Deck deck, string mark, IReadOnlyDictionary<int, CardPrinting> cards)
    {
        List<int> unknownCards = deck.Commander
            .UnionBy(deck.Companion, c => c.CardId)
            .UnionBy(deck.MainDeck, c => c.CardId)
            .UnionBy(deck.Sideboard, c => c.CardId)
            .Select(card => card.CardId)
            .Order()
            .Where(id => !cards.ContainsKey(id))
            .ToList();
        if (unknownCards.Count > 0)
        {
            throw new UnknownCardsException(cardIds: unknownCards);
        }
        
        List<string> export = [
            .. About(),
            .. Section("Commander", deck.Commander),
            .. Section("Companion", deck.Companion),
            .. Section("Deck", deck.MainDeck),
            .. Section("Sideboard", deck.Sideboard)
        ];
        return string.Join("\n", export);
        
        List<string> Section(string header, IReadOnlyList<DeckCard> deckCards)
        {
            if (deckCards.Count == 0) return [];
            
            return [header, .. RenderCardSection(deckCards), string.Empty];
        }

        List<string> About()
        {
            return 
            [
                "About",
                $"Name {Overflowed(deck.Name)}",
                string.Empty
            ];
        }

        string Overflowed(string name)
        {
            var formatedMark = $" {mark}";
            var totalLength = name.Length + formatedMark.Length;
            if (totalLength > MaxAllowedLength)
            {
                var overflowedMark = formatedMark;
                var overflowedName = name[.. ^(name.Length - MaxAllowedLength + overflowedMark.Length + 1)];
                return $"{overflowedName}…{overflowedMark}";
            }
            
            return $"{name} {mark}";
        }
        
        List<string> RenderCardSection(IReadOnlyList<DeckCard> deckCards)
        {
            return deckCards
                .OrderBy(deckCard => cards[deckCard.CardId].Name, StringComparer.Ordinal)
                .Select(deckCard =>
                {
                    string? collector = cards[deckCard.CardId].CollectorNumber;
                    string set = cards[deckCard.CardId].Set.ToUpperInvariant();
                    string? collectionData = collector is { } value ? $" ({set}) {collector}" : null;
                    return $"{deckCard.Quantity} {cards[deckCard.CardId].Name}{collectionData}";
                })
                .ToList();
        }
    }
}
