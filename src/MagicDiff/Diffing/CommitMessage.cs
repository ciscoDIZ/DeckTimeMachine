using MagicDiff.Cards;

namespace MagicDiff.Diffing;

/// <summary>
/// Writes a commit's message from a deck's diff and the cards it touches, already resolved. See
/// docs/architecture.md, under "The commit message".
/// </summary>
public static class CommitMessage
{
    public static string For(DeckDiff diff, IReadOnlyDictionary<int, CardPrinting> cards)
    {
        if (diff.OldName == null)
        {
            var mainDeckCount = diff.MainDeck.Sum(card => card.Delta) + diff.Commander.Sum(card => card.Delta);
            var sideboardCount = diff.Sideboard.Sum(card => card.Delta);
            var size = mainDeckCount + sideboardCount != 0 ? $"{mainDeckCount} + {sideboardCount}" : "empty";
            return $"Created {diff.NewName} ({size})";
        }

        List<string> parts = [];
        if (!diff.OldName.Equals(diff.NewName))
        {
            parts.Add($"Renamed {diff.OldName} → {diff.NewName}");
        }

        var oldFormat = diff.OldFormat ?? "unknown";
        var newFormat = diff.NewFormat ?? "unknown";
        
        if (!oldFormat.Equals(newFormat))
        {
            parts.Add($"Format {oldFormat} → {newFormat}");
        }
        List<string> changes = 
        [
            .. Section(cardChanges: diff.Commander, suffix: " (commander)"), 
            .. Section(cardChanges: diff.Companion, suffix: " (companion)"),
            .. Section(cardChanges: diff.MainDeck), 
            .. Section(cardChanges: diff.Sideboard, suffix: " (SB)"), 
        ];
        List<string> blocks = changes.Count > 0 ? [..parts, string.Join(", ", changes)] : parts;
        var line = string.Join("; ", blocks);
        var onlyPrintings = parts.Count == 0 && changes.Count > 0 &&
            new[] { diff.Commander, diff.Companion, diff.MainDeck, diff.Sideboard }
                .All(section => NamedChange.From(section, cards).Count == 0);
        if (onlyPrintings)
        {
            line = $"Changed printings: {line}";
        }
        return line.Length <= 72 ? line : Overflowed([..parts, ..changes]);

        IEnumerable<string> Section(IReadOnlyList<CardChange> cardChanges, string suffix = "") =>
        [
            .. NamedChange.From(cardChanges, cards)
                .Select(namedChange => $"{namedChange.Delta:+0;-0} {namedChange.Card}{suffix}"),
            .. PrintingChange.From(cardChanges, cards)
                .Select(printingChange => $"{printingChange.Describe()}{suffix}"),
        ];

        string Overflowed(List<string> all)
        {
            var summary = $"{all.Count} changes: ";
            foreach (var change in all)
            {
                if ($"{summary}{change}, …".Length > 72) break;
                summary += $"{change}, ";
            }
            return $"{summary}…\n\n{string.Join("\n", all)}";
        }
    }
}
