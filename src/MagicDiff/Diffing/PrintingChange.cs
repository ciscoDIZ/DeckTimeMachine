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
        IReadOnlyDictionary<int, CardPrinting> cards) => [];

    /// <summary>
    /// <c>Daxos, Blessed by the Sun (THB 9 → MUL 67)</c>: the set in capitals, the number of copies
    /// only when it is more than one, and the printings of each side by set, then number.
    /// </summary>
    public string Describe() => "";
}

public sealed record PrintingCopies(int Copies, CardPrinting Printing);
