using MagicDiff.Cards;
using MagicDiff.Diffing;

namespace MagicDiff.Tests;

/// <summary>
/// Changes are built by hand, one section at a time. The two Counterspells are real printings of
/// the same card.
/// </summary>
public class NamedChangeTests
{
    private static readonly CardPrinting SiegeRhino = new(58337, "Siege Rhino", "ea1", "16");
    private static readonly CardPrinting Thoughtseize = new(73905, "Thoughtseize", "akr", "127");
    private static readonly CardPrinting Reanimate = new(104871, "Reanimate", "mar", "20");
    private static readonly CardPrinting Counterspell = new(77494, "Counterspell", "sta", "15");
    private static readonly CardPrinting OtherCounterspell = new(104860, "Counterspell", "mar", "9");

    private static readonly IReadOnlyDictionary<int, CardPrinting> Known =
        new[] { SiegeRhino, Thoughtseize, Reanimate, Counterspell, OtherCounterspell }
            .ToDictionary(card => card.ArenaId);

    private static CardChange Change(CardPrinting card, int delta) => new(card.ArenaId, delta);

    private static CardChange Change(int unknownId, int delta) => new(unknownId, delta);

    [Fact]
    public void Names_each_card()
    {
        var changes = NamedChange.From([Change(Thoughtseize, +2)], Known);

        Assert.Equal([new NamedChange("Thoughtseize", +2)], changes);
    }

    [Fact]
    public void Lists_additions_before_removals_by_name()
    {
        var changes = NamedChange.From(
            [Change(SiegeRhino, -4), Change(Thoughtseize, +1), Change(Counterspell, -1), Change(Reanimate, +2)],
            Known);

        Assert.Equal(
            [
                new NamedChange("Reanimate", +2),
                new NamedChange("Thoughtseize", +1),
                new NamedChange("Counterspell", -1),
                new NamedChange("Siege Rhino", -4),
            ],
            changes);
    }

    /// <summary>At the end of the additions, not of the whole list.</summary>
    [Fact]
    public void Shows_an_unknown_card_by_its_id_at_the_end()
    {
        var changes = NamedChange.From(
            [Change(SiegeRhino, -4), Change(91482, +1), Change(Reanimate, +2)],
            Known);

        Assert.Equal(
            [
                new NamedChange("Reanimate", +2),
                new NamedChange("[arena:91482]", +1),
                new NamedChange("Siege Rhino", -4),
            ],
            changes);
    }

    /// <summary>As numbers, the way the commit message has always sorted them: as text, 100001 would come first.</summary>
    [Fact]
    public void Sorts_unknown_cards_by_their_id_as_a_number()
    {
        var changes = NamedChange.From([Change(100001, +1), Change(70000, +1)], Known);

        Assert.Equal([new NamedChange("[arena:70000]", +1), new NamedChange("[arena:100001]", +1)], changes);
    }

    // --- Printings ------------------------------------------------------------------------------

    [Fact]
    public void Adds_up_the_printings_of_a_card()
    {
        var changes = NamedChange.From([Change(Counterspell, +1), Change(OtherCounterspell, +2)], Known);

        Assert.Equal([new NamedChange("Counterspell", +3)], changes);
    }

    /// <summary>
    /// One printing of Counterspell goes up by 1 and the other down by 3: the card goes down by 2,
    /// so it belongs with the removals.
    /// </summary>
    [Fact]
    public void Places_a_card_by_the_sum_of_its_printings()
    {
        var changes = NamedChange.From(
            [Change(Counterspell, +1), Change(Thoughtseize, +1), Change(OtherCounterspell, -3)],
            Known);

        Assert.Equal([new NamedChange("Thoughtseize", +1), new NamedChange("Counterspell", -2)], changes);
    }

    [Fact]
    public void Leaves_out_a_card_that_only_changed_printing()
    {
        var changes = NamedChange.From([Change(Counterspell, -1), Change(OtherCounterspell, +1)], Known);

        Assert.Empty(changes);
    }

    [Fact]
    public void Has_no_changes_when_nothing_changed()
    {
        var changes = NamedChange.From([], Known);

        Assert.Empty(changes);
    }
}
