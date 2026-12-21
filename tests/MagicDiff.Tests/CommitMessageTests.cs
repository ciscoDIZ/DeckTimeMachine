using MagicDiff.Cards;
using MagicDiff.Diffing;

namespace MagicDiff.Tests;

/// <summary>
/// Diffs are built by hand: the message only reads them. See docs/architecture.md, under "The
/// commit message".
/// </summary>
public class CommitMessageTests
{
    private static readonly CardPrinting SiegeRhino = new(58337, "Siege Rhino", "ea1", "16");
    private static readonly CardPrinting Thoughtseize = new(73905, "Thoughtseize", "akr", "127");
    private static readonly CardPrinting Reanimate = new(104871, "Reanimate", "mar", "20");
    private static readonly CardPrinting Anduril = new(67082, "Andúril, Narsil Reforged", "trix", "6");

    private static readonly IReadOnlyDictionary<int, CardPrinting> Known =
        new[] { SiegeRhino, Thoughtseize, Reanimate, Anduril }.ToDictionary(card => card.ArenaId);

    private static DeckDiff Diff(
        IReadOnlyList<CardChange>? mainDeck = null,
        IReadOnlyList<CardChange>? sideboard = null,
        string? oldName = "Esper Agent Blink",
        string newName = "Esper Agent Blink",
        string? oldFormat = "Timeless",
        string? newFormat = "Timeless",
        IReadOnlyList<CardChange>? commander = null,
        IReadOnlyList<CardChange>? companion = null) =>
        new(oldName, newName, oldFormat, newFormat, mainDeck ?? [], sideboard ?? [])
        {
            Commander = commander ?? [],
            Companion = companion ?? [],
        };

    private static CardChange Change(CardPrinting card, int delta) => new(card.ArenaId, delta);

    private static CardChange Change(int unknownId, int delta) => new(unknownId, delta);

    // --- Cards ----------------------------------------------------------------------------------

    [Fact]
    public void Names_the_cards_that_changed()
    {
        var diff = Diff(mainDeck: [Change(Thoughtseize, +2), Change(Reanimate, -1)]);

        var message = CommitMessage.For(diff, Known);

        Assert.Equal("+2 Thoughtseize, -1 Reanimate", message);
    }

    [Fact]
    public void Lists_cards_going_up_before_cards_going_down()
    {
        var diff = Diff(mainDeck: [Change(SiegeRhino, -4), Change(Thoughtseize, +2), Change(Reanimate, -1)]);

        var message = CommitMessage.For(diff, Known);

        Assert.Equal("+2 Thoughtseize, -1 Reanimate, -4 Siege Rhino", message);
    }

    [Fact]
    public void Sorts_the_cards_by_name_within_each_group()
    {
        var diff = Diff(mainDeck: [Change(SiegeRhino, +1), Change(Thoughtseize, +1), Change(Reanimate, +1)]);

        var message = CommitMessage.For(diff, Known);

        Assert.Equal("+1 Reanimate, +1 Siege Rhino, +1 Thoughtseize", message);
    }

    [Fact]
    public void Sorts_by_name_whatever_the_number_of_copies()
    {
        var diff = Diff(mainDeck: [Change(Thoughtseize, +1), Change(Reanimate, +2)]);

        var message = CommitMessage.For(diff, Known);

        Assert.Equal("+2 Reanimate, +1 Thoughtseize", message);
    }

    [Fact]
    public void Shows_an_unknown_card_by_its_id_after_the_known_ones()
    {
        var diff = Diff(mainDeck: [Change(SiegeRhino, +1), Change(70000, +1), Change(91482, +1), Change(Reanimate, +1)]);

        var message = CommitMessage.For(diff, Known);

        Assert.Equal("+1 Reanimate, +1 Siege Rhino, +1 [arena:70000], +1 [arena:91482]", message);
    }

    [Fact]
    public void Marks_a_card_in_the_sideboard()
    {
        var diff = Diff(sideboard: [Change(Thoughtseize, +1)]);

        var message = CommitMessage.For(diff, Known);

        Assert.Equal("+1 Thoughtseize (SB)", message);
    }

    [Fact]
    public void Shows_a_card_moved_to_the_sideboard_on_both_sides()
    {
        var diff = Diff(mainDeck: [Change(Thoughtseize, -1)], sideboard: [Change(Thoughtseize, +1)]);

        var message = CommitMessage.For(diff, Known);

        Assert.Equal("-1 Thoughtseize, +1 Thoughtseize (SB)", message);
    }

    [Fact]
    public void Shows_a_card_added_to_both_sections_twice()
    {
        var diff = Diff(mainDeck: [Change(Thoughtseize, +1)], sideboard: [Change(Thoughtseize, +1)]);

        var message = CommitMessage.For(diff, Known);

        Assert.Equal("+1 Thoughtseize, +1 Thoughtseize (SB)", message);
    }

    // --- A new deck -----------------------------------------------------------------------------

    [Fact]
    public void Announces_a_new_deck_with_its_size_instead_of_its_cards()
    {
        var diff = Diff(
            oldName: null,
            oldFormat: null,
            mainDeck: [Change(SiegeRhino, +4), Change(70000, +56)],
            sideboard: [Change(Thoughtseize, +3), Change(91482, +12)]);

        var message = CommitMessage.For(diff, Known);

        Assert.Equal("Created Esper Agent Blink (60 + 15)", message);
    }

    [Fact]
    public void Announces_a_new_deck_without_a_sideboard_with_a_zero()
    {
        var diff = Diff(
            oldName: null,
            oldFormat: null,
            mainDeck: [Change(SiegeRhino, +4), Change(70000, +56)]);

        var message = CommitMessage.For(diff, Known);

        Assert.Equal("Created Esper Agent Blink (60 + 0)", message);
    }

    [Fact]
    public void Announces_a_new_deck_with_no_cards_as_empty()
    {
        var diff = Diff(oldName: null, oldFormat: null);

        var message = CommitMessage.For(diff, Known);

        Assert.Equal("Created Esper Agent Blink (empty)", message);
    }

    // --- Name and format ------------------------------------------------------------------------

    [Fact]
    public void Reports_a_rename()
    {
        var diff = Diff(oldName: "Esper Blink", newName: "Esper Agent Blink");

        var message = CommitMessage.For(diff, Known);

        Assert.Equal("Renamed Esper Blink → Esper Agent Blink", message);
    }

    [Fact]
    public void Reports_a_change_of_format()
    {
        var diff = Diff(oldFormat: "Historic", newFormat: "Timeless");

        var message = CommitMessage.For(diff, Known);

        Assert.Equal("Format Historic → Timeless", message);
    }

    [Fact]
    public void Reports_a_format_that_was_unknown_as_the_snapshot_does()
    {
        var diff = Diff(oldFormat: null, newFormat: "Timeless");

        var message = CommitMessage.For(diff, Known);

        Assert.Equal("Format unknown → Timeless", message);
    }

    [Fact]
    public void Joins_the_name_the_format_and_the_cards_in_that_order()
    {
        var diff = Diff(
            oldName: "Blink",
            newName: "Esper",
            oldFormat: "Historic",
            newFormat: "Timeless",
            mainDeck: [Change(Thoughtseize, +2)]);

        var message = CommitMessage.For(diff, Known);

        Assert.Equal("Renamed Blink → Esper; Format Historic → Timeless; +2 Thoughtseize", message);
    }

    // --- A long message -------------------------------------------------------------------------

    private static readonly DeckDiff EightUnknownCardsAdded =
        Diff(mainDeck: Enumerable.Range(100001, 8).Select(id => Change(id, +1)).ToList());

    [Fact]
    public void Keeps_a_message_that_fits_on_one_line()
    {
        var diff = Diff(mainDeck: [Change(Thoughtseize, +2), Change(Reanimate, -1)]);

        var message = CommitMessage.For(diff, Known);

        Assert.DoesNotContain("\n", message);
    }

    [Fact]
    public void Keeps_a_message_of_exactly_72_characters_on_one_line()
    {
        var diff = Diff(mainDeck: [Change(70000, +1), Change(91482, +1), Change(100001, +1), Change(100002, +1)]);

        var message = CommitMessage.For(diff, Known);

        Assert.Equal("+1 [arena:70000], +1 [arena:91482], +1 [arena:100001], +1 [arena:100002]", message);
        Assert.Equal(72, message.Length);
    }

    [Fact]
    public void Sums_up_a_long_message_on_a_first_line_of_at_most_72_characters()
    {
        var message = CommitMessage.For(EightUnknownCardsAdded, Known);

        var firstLine = message.Split('\n')[0];
        Assert.Equal("8 changes: +1 [arena:100001], +1 [arena:100002], +1 [arena:100003], …", firstLine);
        Assert.True(firstLine.Length <= 72, $"The first line has {firstLine.Length} characters.");
    }

    [Fact]
    public void Lists_every_change_of_a_long_message_in_its_body_one_per_line()
    {
        var message = CommitMessage.For(EightUnknownCardsAdded, Known);

        var afterTheFirstLine = message.Split('\n').Skip(1);
        Assert.Equal(
            new[]
            {
                "",
                "+1 [arena:100001]", "+1 [arena:100002]", "+1 [arena:100003]", "+1 [arena:100004]",
                "+1 [arena:100005]", "+1 [arena:100006]", "+1 [arena:100007]", "+1 [arena:100008]",
            },
            afterTheFirstLine);
    }

    [Fact]
    public void Counts_the_rename_towards_the_length_and_the_number_of_changes()
    {
        var diff = Diff(
            oldName: "Esper Blink",
            newName: "Esper Agent Blink",
            mainDeck: [Change(Thoughtseize, +2), Change(Reanimate, -1), Change(SiegeRhino, -4)]);

        var message = CommitMessage.For(diff, Known);

        var firstLine = message.Split('\n')[0];
        Assert.Equal("4 changes: Renamed Esper Blink → Esper Agent Blink, +2 Thoughtseize, …", firstLine);
    }

    [Fact]
    public void Keeps_a_card_with_a_comma_in_its_name_on_one_line_of_the_body()
    {
        var diff = Diff(
            mainDeck: [Change(Anduril, +1), Change(Thoughtseize, +2), Change(Reanimate, -1), Change(SiegeRhino, -4)]);

        var message = CommitMessage.For(diff, Known);

        var body = message.Split('\n').Skip(2);
        Assert.Equal(
            new[] { "+1 Andúril, Narsil Reforged", "+2 Thoughtseize", "-1 Reanimate", "-4 Siege Rhino" },
            body);
    }

    // --- Commander and companion ----------------------------------------------------------------

    private static readonly CardPrinting BaronHelmutZemo = new(104982, "Baron Helmut Zemo", "msh", "87");
    private static readonly CardPrinting ValgavothTerrorEater = new(92200, "Valgavoth, Terror Eater", "dsk", "120");
    private static readonly CardPrinting Lurrus = new(71293, "Lurrus of the Dream-Den", "iko", "226");
    private static readonly CardPrinting Swamp = new(70763, "Swamp", "thb", "252");

    private static readonly IReadOnlyDictionary<int, CardPrinting> KnownWithLeaders =
        new[] { Thoughtseize, Reanimate, BaronHelmutZemo, ValgavothTerrorEater, Lurrus, Swamp }
            .ToDictionary(card => card.ArenaId);

    /// <summary>A Brawl deck is 59 cards and its commander: Arena counts it as 60.</summary>
    [Fact]
    public void Counts_the_commander_of_a_new_deck_in_its_main_deck()
    {
        var diff = Diff(
            oldName: null,
            newName: "Baron Helmut Zemo",
            oldFormat: null,
            newFormat: "Brawl",
            mainDeck: [Change(Swamp, +59)],
            commander: [Change(BaronHelmutZemo, +1)]);

        var message = CommitMessage.For(diff, KnownWithLeaders);

        Assert.Equal("Created Baron Helmut Zemo (60 + 0)", message);
    }

    /// <summary>The companion is one of the fifteen in the sideboard already.</summary>
    [Fact]
    public void Does_not_count_the_companion_of_a_new_deck_twice()
    {
        var diff = Diff(
            oldName: null,
            newName: "Lurrus Tempo",
            oldFormat: null,
            mainDeck: [Change(Swamp, +60)],
            sideboard: [Change(Thoughtseize, +4), Change(Reanimate, +4), Change(Swamp, +6), Change(Lurrus, +1)],
            companion: [Change(Lurrus, +1)]);

        var message = CommitMessage.For(diff, KnownWithLeaders);

        Assert.Equal("Created Lurrus Tempo (60 + 15)", message);
    }

    /// <summary>
    /// Arena puts the companion in the sideboard too, so the same change is in both sections. In
    /// the sideboard it is one more card, in name order.
    /// </summary>
    [Fact]
    public void Sorts_a_new_companion_by_name_among_the_sideboard()
    {
        var diff = Diff(
            sideboard: [Change(Reanimate, +1), Change(Lurrus, +1), Change(Thoughtseize, -2)],
            companion: [Change(Lurrus, +1)]);

        var message = CommitMessage.For(diff, KnownWithLeaders);

        Assert.Equal(
            [
                "+1 Lurrus of the Dream-Den (companion)",
                "+1 Lurrus of the Dream-Den (SB)",
                "+1 Reanimate (SB)",
                "-2 Thoughtseize (SB)",
            ],
            message.Split('\n')[2..]);
    }

    [Fact]
    public void Names_the_commander_and_the_companion_that_change_before_the_other_cards()
    {
        var diff = Diff(
            oldName: "Baron Helmut Zemo",
            newName: "Baron Helmut Zemo",
            oldFormat: "HistoricBrawl",
            newFormat: "HistoricBrawl",
            mainDeck: [Change(Reanimate, +1)],
            commander: [Change(ValgavothTerrorEater, -1), Change(BaronHelmutZemo, +1)],
            companion: [Change(Lurrus, -1)]);

        var message = CommitMessage.For(diff, KnownWithLeaders);

        Assert.Equal(
            [
                "+1 Baron Helmut Zemo (commander)",
                "-1 Valgavoth, Terror Eater (commander)",
                "-1 Lurrus of the Dream-Den (companion)",
                "+1 Reanimate",
            ],
            message.Split('\n')[2..]);
    }

    // --- Printings ------------------------------------------------------------------------------

    private static readonly CardPrinting DaxosThb = new(70520, "Daxos, Blessed by the Sun", "thb", "9");
    private static readonly CardPrinting DaxosMul = new(85520, "Daxos, Blessed by the Sun", "mul", "67");
    private static readonly CardPrinting DuressXln = new(66175, "Duress", "xln", "105");
    private static readonly CardPrinting DuressM21 = new(71878, "Duress", "m21", "96");

    private static readonly IReadOnlyDictionary<int, CardPrinting> KnownPrintings =
        new[] { Thoughtseize, Reanimate, DaxosThb, DaxosMul, DuressXln, DuressM21 }.ToDictionary(card => card.ArenaId);

    [Fact]
    public void Names_a_change_of_printing_alone()
    {
        var diff = Diff(mainDeck: [Change(DaxosThb, -1), Change(DaxosMul, +1)]);

        var message = CommitMessage.For(diff, KnownPrintings);

        Assert.Equal("Changed printings: Daxos, Blessed by the Sun (THB 9 → MUL 67)", message);
    }

    /// <summary>The player's own change: the art of two cards of a Brawl deck, in one save.</summary>
    [Fact]
    public void Lists_every_change_of_printing_in_the_body()
    {
        var diff = Diff(mainDeck: [Change(DaxosMul, +1), Change(DuressM21, +1), Change(DaxosThb, -1), Change(DuressXln, -1)]);

        var message = CommitMessage.For(diff, KnownPrintings);

        Assert.Equal(
            """
            2 changes: Daxos, Blessed by the Sun (THB 9 → MUL 67), …

            Daxos, Blessed by the Sun (THB 9 → MUL 67)
            Duress (XLN 105 → M21 96)
            """.ReplaceLineEndings("\n"),
            message);
    }

    [Fact]
    public void Mixes_a_change_of_printing_with_other_changes()
    {
        var diff = Diff(mainDeck: [Change(Reanimate, +1), Change(DaxosThb, -1), Change(DaxosMul, +1)]);

        var message = CommitMessage.For(diff, KnownPrintings);

        Assert.Equal("+1 Reanimate, Daxos, Blessed by the Sun (THB 9 → MUL 67)", message);
    }

    [Fact]
    public void Puts_a_change_of_printing_after_the_cards_of_its_section()
    {
        var diff = Diff(
            mainDeck: [Change(Reanimate, +1)],
            sideboard: [Change(DuressXln, -1), Change(Reanimate, -1), Change(DuressM21, +1)]);

        var message = CommitMessage.For(diff, KnownPrintings);

        Assert.Equal("+1 Reanimate, -1 Reanimate (SB), Duress (XLN 105 → M21 96) (SB)", message);
    }

    [Fact]
    public void Adds_up_the_printings_of_a_card_that_changes_copies()
    {
        var diff = Diff(mainDeck: [Change(DaxosThb, -1), Change(DaxosMul, +2)]);

        var message = CommitMessage.For(diff, KnownPrintings);

        Assert.Equal("+1 Daxos, Blessed by the Sun", message);
    }
}
