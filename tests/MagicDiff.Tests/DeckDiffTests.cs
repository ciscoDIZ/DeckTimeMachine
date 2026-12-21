using MagicDiff.Diffing;
using MagicDiff.Model;

namespace MagicDiff.Tests;

/// <summary>
/// See docs/architecture.md, under "The commit message".
/// </summary>
public class DeckDiffTests
{
    private static readonly Guid AnyId = Guid.Parse("b0c3a886-3994-429c-8c3f-d63d3d78fa3c");

    private const int SiegeRhino = 58337;
    private const int Thoughtseize = 73905;
    private const int Reanimate = 104871;

    private static Deck DeckWith(
        IReadOnlyList<DeckCard>? mainDeck = null,
        IReadOnlyList<DeckCard>? sideboard = null,
        string name = "Esper Agent Blink",
        string? format = "Timeless") =>
        new(AnyId, name, format, mainDeck ?? [], sideboard ?? []);

    private static DeckCard Card(int id, int quantity) => new(id, quantity);

    private static CardChange Change(int id, int delta) => new(id, delta);

    // --- No change ------------------------------------------------------------------------------

    [Fact]
    public void Finds_no_change_between_equal_decks()
    {
        var before = DeckWith(mainDeck: [Card(SiegeRhino, 4), Card(Thoughtseize, 2)]);
        var sameCardsInAnotherOrder = DeckWith(mainDeck: [Card(Thoughtseize, 2), Card(SiegeRhino, 4)]);

        var diff = DeckDiff.Between(before, sameCardsInAnotherOrder);

        Assert.True(diff.IsEmpty);
    }

    [Fact]
    public void Sums_a_repeated_card_before_comparing()
    {
        var before = DeckWith(mainDeck: [Card(SiegeRhino, 2), Card(SiegeRhino, 2)]);
        var after = DeckWith(mainDeck: [Card(SiegeRhino, 4)]);

        var diff = DeckDiff.Between(before, after);

        Assert.True(diff.IsEmpty);
    }

    // --- Cards ----------------------------------------------------------------------------------

    [Fact]
    public void Counts_a_card_added()
    {
        var before = DeckWith(mainDeck: [Card(SiegeRhino, 4)]);
        var after = DeckWith(mainDeck: [Card(SiegeRhino, 4), Card(Thoughtseize, 2)]);

        var diff = DeckDiff.Between(before, after);

        Assert.Equal(new[] { Change(Thoughtseize, +2) }, diff.MainDeck);
        Assert.False(diff.IsEmpty);
    }

    [Fact]
    public void Counts_a_card_removed()
    {
        var before = DeckWith(mainDeck: [Card(SiegeRhino, 4), Card(Thoughtseize, 2)]);
        var after = DeckWith(mainDeck: [Card(SiegeRhino, 4)]);

        var diff = DeckDiff.Between(before, after);

        Assert.Equal(new[] { Change(Thoughtseize, -2) }, diff.MainDeck);
    }

    [Fact]
    public void Counts_only_the_difference_in_copies()
    {
        var before = DeckWith(mainDeck: [Card(SiegeRhino, 2)]);
        var after = DeckWith(mainDeck: [Card(SiegeRhino, 4)]);

        var diff = DeckDiff.Between(before, after);

        Assert.Equal(new[] { Change(SiegeRhino, +2) }, diff.MainDeck);
    }

    [Fact]
    public void Keeps_main_deck_and_sideboard_apart()
    {
        var before = DeckWith(mainDeck: [Card(Thoughtseize, 2)]);
        var oneCopyMovedToTheSideboard = DeckWith(mainDeck: [Card(Thoughtseize, 1)], sideboard: [Card(Thoughtseize, 1)]);

        var diff = DeckDiff.Between(before, oneCopyMovedToTheSideboard);

        Assert.Equal(new[] { Change(Thoughtseize, -1) }, diff.MainDeck);
        Assert.Equal(new[] { Change(Thoughtseize, +1) }, diff.Sideboard);
    }

    [Fact]
    public void Lists_the_changes_by_card_id()
    {
        var before = DeckWith(mainDeck: [Card(SiegeRhino, 4)]);
        var after = DeckWith(mainDeck: [Card(Reanimate, 1), Card(Thoughtseize, 2)]);

        var diff = DeckDiff.Between(before, after);

        Assert.Equal(
            new[] { Change(SiegeRhino, -4), Change(Thoughtseize, +2), Change(Reanimate, +1) },
            diff.MainDeck);
    }

    // --- Name and format ------------------------------------------------------------------------

    [Fact]
    public void Reports_a_rename()
    {
        var before = DeckWith(name: "Esper Blink");
        var after = DeckWith(name: "Esper Agent Blink");

        var diff = DeckDiff.Between(before, after);

        Assert.Equal("Esper Blink", diff.OldName);
        Assert.Equal("Esper Agent Blink", diff.NewName);
        Assert.False(diff.IsEmpty);
    }

    [Fact]
    public void Reports_a_change_of_format()
    {
        var before = DeckWith(format: "Historic");
        var after = DeckWith(format: "Timeless");

        var diff = DeckDiff.Between(before, after);

        Assert.Equal("Historic", diff.OldFormat);
        Assert.Equal("Timeless", diff.NewFormat);
        Assert.False(diff.IsEmpty);
    }

    // --- A first save ---------------------------------------------------------------------------

    [Fact]
    public void Treats_a_first_save_as_a_new_deck()
    {
        var first = DeckWith(mainDeck: [Card(SiegeRhino, 4)], sideboard: [Card(Thoughtseize, 2)]);

        var diff = DeckDiff.Between(null, first);

        Assert.Null(diff.OldName);
        Assert.Equal(new[] { Change(SiegeRhino, +4) }, diff.MainDeck);
        Assert.Equal(new[] { Change(Thoughtseize, +2) }, diff.Sideboard);
        Assert.False(diff.IsEmpty);
    }

    [Fact]
    public void Treats_a_first_save_with_no_cards_as_a_change()
    {
        var justCreated = DeckWith();

        var diff = DeckDiff.Between(null, justCreated);

        Assert.False(diff.IsEmpty);
    }

    // --- Commander and companion ----------------------------------------------------------------

    private const int BaronHelmutZemo = 104982;
    private const int ValgavothTerrorEater = 92200;
    private const int Lurrus = 71293;
    private const int Swamp = 70763;

    [Fact]
    public void Counts_a_change_of_commander()
    {
        var before = DeckWith(mainDeck: [Card(Swamp, 59)], format: "Brawl") with { Commander = [Card(BaronHelmutZemo, 1)] };
        var after = before with { Commander = [Card(ValgavothTerrorEater, 1)] };

        var diff = DeckDiff.Between(before, after);

        Assert.Equal(new[] { Change(ValgavothTerrorEater, +1), Change(BaronHelmutZemo, -1) }, diff.Commander);
        Assert.Empty(diff.MainDeck);
    }

    /// <summary>The same card was already in the sideboard: only its role changes.</summary>
    [Fact]
    public void A_change_of_companion_alone_is_a_change()
    {
        var before = DeckWith(mainDeck: [Card(Swamp, 60)], sideboard: [Card(Lurrus, 1)]);
        var after = before with { Companion = [Card(Lurrus, 1)] };

        var diff = DeckDiff.Between(before, after);

        Assert.Equal(new[] { Change(Lurrus, +1) }, diff.Companion);
        Assert.Empty(diff.Sideboard);
        Assert.False(diff.IsEmpty);
    }

    [Fact]
    public void Counts_the_commander_and_the_companion_of_a_new_deck()
    {
        var firstSave = DeckWith(mainDeck: [Card(Swamp, 99)], sideboard: [Card(Lurrus, 1)], format: "HistoricBrawl") with
        {
            Commander = [Card(BaronHelmutZemo, 1)],
            Companion = [Card(Lurrus, 1)],
        };

        var diff = DeckDiff.Between(null, firstSave);

        Assert.Equal(new[] { Change(BaronHelmutZemo, +1) }, diff.Commander);
        Assert.Equal(new[] { Change(Lurrus, +1) }, diff.Companion);
    }
}
