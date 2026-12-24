using MagicDiff.Cards;
using MagicDiff.Diffing;

namespace MagicDiff.Tests;

/// <summary>
/// Changes are built by hand, one section at a time. Every printing is real: Daxos and Duress are
/// the two cards whose art the player changed in one Brawl deck, and the three Reanimates came
/// back from a single import.
/// </summary>
public class PrintingChangeTests
{
    private static readonly CardPrinting DaxosThb = new(70520, "Daxos, Blessed by the Sun", "thb", "9");
    private static readonly CardPrinting DaxosMul = new(85520, "Daxos, Blessed by the Sun", "mul", "67");
    private static readonly CardPrinting DuressXln = new(66175, "Duress", "xln", "105");
    private static readonly CardPrinting DuressM21 = new(71878, "Duress", "m21", "96");
    private static readonly CardPrinting ReanimateMar = new(104871, "Reanimate", "mar", "20");
    private static readonly CardPrinting ReanimateOtp = new(90716, "Reanimate", "otp", "18");
    private static readonly CardPrinting ReanimateOmb = new(98032, "Reanimate", "omb", "20");
    private static readonly CardPrinting Thoughtseize = new(73905, "Thoughtseize", "akr", "127");

    private static readonly IReadOnlyDictionary<int, CardPrinting> Known =
        new[] { DaxosThb, DaxosMul, DuressXln, DuressM21, ReanimateMar, ReanimateOtp, ReanimateOmb, Thoughtseize }
            .ToDictionary(card => card.ArenaId);

    private static CardChange Change(CardPrinting card, int delta) => new(card.ArenaId, delta);

    private static CardChange Change(int unknownId, int delta) => new(unknownId, delta);

    private static IEnumerable<string> Described(IReadOnlyList<PrintingChange> changes) =>
        changes.Select(change => change.Describe());

    [Fact]
    public void Finds_a_card_that_only_changed_printing()
    {
        var changes = PrintingChange.From([Change(DaxosThb, -1), Change(DaxosMul, +1)], Known);

        var change = Assert.Single(changes);
        Assert.Equal("Daxos, Blessed by the Sun", change.Card);
        Assert.Equal([new PrintingCopies(1, DaxosThb)], change.Before);
        Assert.Equal([new PrintingCopies(1, DaxosMul)], change.After);
    }

    [Fact]
    public void Describes_a_change_of_printing()
    {
        var changes = PrintingChange.From([Change(DaxosThb, -1), Change(DaxosMul, +1)], Known);

        Assert.Equal(["Daxos, Blessed by the Sun (THB 9 → MUL 67)"], Described(changes));
    }

    [Fact]
    public void Counts_the_copies_that_change_printing()
    {
        var changes = PrintingChange.From([Change(DaxosThb, -2), Change(DaxosMul, +2)], Known);

        Assert.Equal(["Daxos, Blessed by the Sun (2 THB 9 → 2 MUL 67)"], Described(changes));
    }

    /// <summary>Each side in order of set, then of number: OMB before OTP.</summary>
    [Fact]
    public void Lists_several_printings_on_one_side()
    {
        var changes = PrintingChange.From(
            [Change(ReanimateOtp, +1), Change(ReanimateMar, -2), Change(ReanimateOmb, +1)],
            Known);

        Assert.Equal(["Reanimate (2 MAR 20 → OMB 20, OTP 18)"], Described(changes));
    }

    /// <summary>The same change read backwards, as <c>dtm diff</c> does to go back a version.</summary>
    [Fact]
    public void Lists_several_printings_on_the_side_before()
    {
        var changes = PrintingChange.From(
            [Change(ReanimateOtp, -1), Change(ReanimateMar, +2), Change(ReanimateOmb, -1)],
            Known);

        Assert.Equal(["Reanimate (OMB 20, OTP 18 → 2 MAR 20)"], Described(changes));
    }

    [Fact]
    public void Counts_the_copies_of_each_printing_apart()
    {
        var changes = PrintingChange.From(
            [Change(ReanimateMar, -4), Change(ReanimateOtp, +2), Change(ReanimateOmb, +2)],
            Known);

        Assert.Equal(["Reanimate (4 MAR 20 → 2 OMB 20, 2 OTP 18)"], Described(changes));
    }

    /// <summary>Only the copy that moved: a second MAR that stays is not part of the change.</summary>
    [Fact]
    public void Shows_only_the_copies_that_moved()
    {
        var changes = PrintingChange.From([Change(ReanimateMar, -1), Change(ReanimateOtp, +1)], Known);

        Assert.Equal(["Reanimate (MAR 20 → OTP 18)"], Described(changes));
    }

    [Fact]
    public void Lists_the_cards_by_name()
    {
        var changes = PrintingChange.From(
            [Change(DuressXln, -1), Change(DuressM21, +1), Change(DaxosThb, -1), Change(DaxosMul, +1)],
            Known);

        Assert.Equal(
            ["Daxos, Blessed by the Sun (THB 9 → MUL 67)", "Duress (XLN 105 → M21 96)"],
            Described(changes));
    }

    /// <summary>One copy more, whatever the printings: that is a change of copies, for NamedChange.</summary>
    [Fact]
    public void Leaves_out_a_card_whose_copies_change()
    {
        var changes = PrintingChange.From([Change(DaxosThb, -1), Change(DaxosMul, +2)], Known);

        Assert.Empty(changes);
    }

    [Fact]
    public void Leaves_out_an_unknown_card()
    {
        var changes = PrintingChange.From([Change(DaxosThb, -1), Change(91482, +1)], Known);

        Assert.Empty(changes);
    }

    [Fact]
    public void Leaves_out_a_card_that_only_changed_copies()
    {
        var changes = PrintingChange.From([Change(Thoughtseize, +2)], Known);

        Assert.Empty(changes);
    }

    [Fact]
    public void Describes_a_printing_without_a_collector_number_by_its_set()
    {
        var reanimateWithoutNumber = new CardPrinting(104871, "Reanimate", "mar", null);
        var cards = new[] { reanimateWithoutNumber, ReanimateOtp }.ToDictionary(card => card.ArenaId);

        var changes = PrintingChange.From([Change(reanimateWithoutNumber, -1), Change(ReanimateOtp, +1)], cards);

        Assert.Equal(["Reanimate (MAR → OTP 18)"], Described(changes));
    }
}
