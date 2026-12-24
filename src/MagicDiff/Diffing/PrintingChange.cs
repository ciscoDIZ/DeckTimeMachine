using MagicDiff.Cards;

namespace MagicDiff.Diffing;

/// <summary>
/// A card whose copies stayed the same within one section while some of them changed printing:
/// what <see cref="NamedChange"/> leaves out. <paramref name="Before"/> and
/// <paramref name="After"/> hold only the copies that moved.
/// </summary>
public sealed record PrintingChange(
    string Card,
    IReadOnlyList<PrintingCopies> Before,
    IReadOnlyList<PrintingCopies> After)
{
    /// <summary>
    /// The cards of one section whose printings add up to no change of copies, by name. A card
    /// the index does not know has no name to be grouped by, so it is never one of them.
    /// </summary>
    public static IReadOnlyList<PrintingChange> From(
        IReadOnlyList<CardChange> changes,
        IReadOnlyDictionary<int, CardPrinting> cards) =>
        changes
            .Where(change => cards.ContainsKey(change.CardId))
            .GroupBy(change => cards[change.CardId].Name)
            .Where(group => group.Sum(change => change.Delta) == 0)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new PrintingChange(
                Card: group.Key,
                Before:
                [
                    .. group.Where(change => change.Delta < 0).Select(change =>
                        new PrintingCopies(Printing: cards[change.CardId], Copies: Math.Abs(change.Delta)))
                ],
                After:
                [
                    .. group.Where(change => change.Delta > 0).Select(change =>
                        new PrintingCopies(Printing: cards[change.CardId], Copies: change.Delta))
                ]))
            .ToList();

    /// <summary>
    /// <c>Daxos, Blessed by the Sun (THB 9 → MUL 67)</c>: the set in capitals, the number of copies
    /// only when it is more than one, and the printings of each side by set, then number.
    /// </summary>
    public string Describe() => $"{Card} ({Side(Before)} → {Side(After)})";

    static string Side(IReadOnlyList<PrintingCopies> side) => string.Join(", ", side
        .OrderBy(print => print.Printing.Set, StringComparer.Ordinal)
        .ThenBy(print => print.Printing.CollectorNumber, StringComparer.Ordinal)
        .Select(print =>
        {
            string? copies = print.Copies > 1 ? $"{print.Copies} " : null;
            string? collector = print.Printing.CollectorNumber is { } value ? $" {value}" : null;
            return $"{copies}{print.Printing.Set.ToUpperInvariant()}{collector}";
        }));
}

public sealed record PrintingCopies(int Copies, CardPrinting Printing);
