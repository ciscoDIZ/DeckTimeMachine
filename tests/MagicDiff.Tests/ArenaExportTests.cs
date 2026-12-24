using MagicDiff.Cards;
using MagicDiff.Exporting;
using MagicDiff.Model;

namespace MagicDiff.Tests;

/// <summary>
/// Decks are built by hand, with real printings and the sizes Arena asks for. The tests compare
/// lines, so they do not fix the line ending nor whether the text ends in one. See
/// docs/architecture.md, under "Exporting a version".
/// </summary>
public class ArenaExportTests
{
    private const string Mark = "[de9da4a.0a8424e]";

    private static readonly CardPrinting Daxos = new(85520, "Daxos, Blessed by the Sun", "mul", "67");
    private static readonly CardPrinting Duress = new(71878, "Duress", "m21", "96");
    private static readonly CardPrinting ElasIlKor = new(82250, "Elas il-Kor, Sadistic Pilgrim", "dmu", "198");
    private static readonly CardPrinting Lurrus = new(71293, "Lurrus of the Dream-Den", "iko", "226");
    private static readonly CardPrinting Reanimate = new(104871, "Reanimate", "mar", "20");
    private static readonly CardPrinting Swamp = new(70763, "Swamp", "thb", "252");
    private static readonly CardPrinting Thoughtseize = new(73905, "Thoughtseize", "akr", "127");

    private static readonly IReadOnlyDictionary<int, CardPrinting> Known =
        new[] { Daxos, Duress, ElasIlKor, Lurrus, Reanimate, Swamp, Thoughtseize }
            .ToDictionary(card => card.ArenaId);

    private static DeckCard Copies(int quantity, CardPrinting card) => new(card.ArenaId, quantity);

    private static DeckCard Copies(int quantity, int cardId) => new(cardId, quantity);

    private static Deck TimelessDeck(
        string name = "Raph & Mike Reanimator",
        IReadOnlyList<DeckCard>? mainDeck = null,
        IReadOnlyList<DeckCard>? sideboard = null) =>
        new(Guid.Parse("de9da4ad-2f7c-428f-95e3-256cc4881930"), name, "Timeless",
            mainDeck ?? [Copies(60, Swamp)], sideboard ?? []);

    /// <summary>A hundred cards with its commander, and the companion in the sideboard too.</summary>
    private static Deck BrawlDeckWithCompanion() =>
        new(Guid.Parse("0ad7af84-db32-40ef-b65e-7498c80a3cb6"), "Elas il-Kor Brawl", "HistoricBrawl",
            [Copies(97, Swamp), Copies(1, Duress), Copies(1, Daxos)], [Copies(1, Lurrus)])
        {
            Commander = [Copies(1, ElasIlKor)],
            Companion = [Copies(1, Lurrus)],
        };

    private static string[] Lines(string text) => text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');

    /// <summary>The lines under a header, up to the next blank line.</summary>
    private static IEnumerable<string> Section(string header, string text) =>
        Lines(text).SkipWhile(line => line != header).Skip(1).TakeWhile(line => line != "");

    // --- The name -------------------------------------------------------------------------------

    [Fact]
    public void Writes_the_name_of_the_version_under_About()
    {
        var oldVersion = TimelessDeck(name: "Reanimator");

        var text = ArenaExport.Render(oldVersion, Mark, Known);

        Assert.Equal(["About", "Name Reanimator [de9da4a.0a8424e]", ""], Lines(text).Take(3));
    }

    [Fact]
    public void Marks_the_name_with_the_deck_and_the_commit()
    {
        var deck = TimelessDeck(name: "Raph & Mike Reanimator");

        var text = ArenaExport.Render(deck, Mark, Known);

        Assert.Equal(["Name Raph & Mike Reanimator [de9da4a.0a8424e]"], Section("About", text));
    }

    /// <summary>
    /// 64 characters, the longest name Arena is known to save: 45 of the name, the ellipsis, a
    /// space and the 17 of the mark. A name of 47 is the shortest that does not fit.
    /// </summary>
    [Theory]
    [InlineData(47)]
    [InlineData(50)]
    [InlineData(64)]
    public void Cuts_a_long_name_and_keeps_the_mark_whole(int nameLength)
    {
        var deck = TimelessDeck(name: new string('l', nameLength));
        var cutName = $"{new string('l', 45)}… {Mark}";

        var text = ArenaExport.Render(deck, Mark, Known);

        Assert.Equal(64, cutName.Length);
        Assert.Equal([$"Name {cutName}"], Section("About", text));
    }

    [Fact]
    public void Keeps_whole_a_name_that_just_fits_with_the_mark()
    {
        var longestThatFits = new string('l', 46);
        var deck = TimelessDeck(name: longestThatFits);

        var text = ArenaExport.Render(deck, Mark, Known);

        Assert.Equal([$"Name {longestThatFits} {Mark}"], Section("About", text));
    }

    // --- The cards ------------------------------------------------------------------------------

    [Fact]
    public void Writes_a_card_as_arena_reads_it()
    {
        var deck = TimelessDeck(mainDeck: [Copies(60, Swamp)]);

        var text = ArenaExport.Render(deck, Mark, Known);

        Assert.Equal(["60 Swamp (THB) 252"], Section("Deck", text));
    }

    /// <summary>Arena reads a set only with its number, so without one the name goes alone.</summary>
    [Fact]
    public void Writes_only_the_name_of_a_card_without_a_collector_number()
    {
        var chromeMox = new CardPrinting(95114, "Chrome Mox", "spg", null);
        var cards = new[] { chromeMox, Swamp }.ToDictionary(card => card.ArenaId);
        var deck = TimelessDeck(mainDeck: [Copies(4, chromeMox), Copies(56, Swamp)]);

        var text = ArenaExport.Render(deck, Mark, cards);

        Assert.Equal(["4 Chrome Mox", "56 Swamp (THB) 252"], Section("Deck", text));
    }

    /// <summary>By id, as the snapshot keeps them, Swamp comes first and Reanimate last.</summary>
    [Fact]
    public void Sorts_the_cards_of_a_section_by_name()
    {
        var deck = TimelessDeck(
            mainDeck: [Copies(52, Swamp), Copies(4, Thoughtseize), Copies(4, Reanimate)],
            sideboard: [Copies(8, Swamp), Copies(4, Duress), Copies(3, Daxos)]);

        var text = ArenaExport.Render(deck, Mark, Known);

        Assert.Equal(
            ["4 Reanimate (MAR) 20", "52 Swamp (THB) 252", "4 Thoughtseize (AKR) 127"],
            Section("Deck", text));
        Assert.Equal(
            ["3 Daxos, Blessed by the Sun (MUL) 67", "4 Duress (M21) 96", "8 Swamp (THB) 252"],
            Section("Sideboard", text));
    }

    /// <summary>
    /// Arena would reject the text, so there is none. The exception names every unknown card once,
    /// whatever its section, by id as a number: as text, 104871 would go before 51281.
    /// </summary>
    [Fact]
    public void Refuses_a_deck_with_unknown_cards()
    {
        var withoutReanimate = Known.Where(card => card.Key != Reanimate.ArenaId).ToDictionary();
        var deck = TimelessDeck(
            mainDeck: [Copies(3, Reanimate.ArenaId), Copies(4, 95114), Copies(53, Swamp)],
            sideboard: [Copies(1, Reanimate.ArenaId), Copies(2, 51281), Copies(12, Swamp)]);

        var refusal = Record.Exception(() => ArenaExport.Render(deck, Mark, withoutReanimate));

        var unknown = Assert.IsType<UnknownCardsException>(refusal);
        Assert.Equal([51281, 95114, 104871], unknown.CardIds);
    }

    // --- The sections ---------------------------------------------------------------------------

    [Fact]
    public void Leaves_out_a_section_without_cards()
    {
        var onlyMainDeck = TimelessDeck(mainDeck: [Copies(60, Swamp)], sideboard: []);

        var text = ArenaExport.Render(onlyMainDeck, Mark, Known);

        Assert.Equal(
            ["About", "Name Raph & Mike Reanimator [de9da4a.0a8424e]", "", "Deck", "60 Swamp (THB) 252"],
            Lines(text));
    }

    [Fact]
    public void Writes_the_commander_and_the_companion_before_the_deck()
    {
        var deck = BrawlDeckWithCompanion();

        var text = ArenaExport.Render(deck, "[0ad7af8.3f1c2b9]", Known);

        Assert.Equal(
            [
                "About",
                "Name Elas il-Kor Brawl [0ad7af8.3f1c2b9]",
                "",
                "Commander",
                "1 Elas il-Kor, Sadistic Pilgrim (DMU) 198",
                "",
                "Companion",
                "1 Lurrus of the Dream-Den (IKO) 226",
                "",
                "Deck",
                "1 Daxos, Blessed by the Sun (MUL) 67",
                "1 Duress (M21) 96",
                "97 Swamp (THB) 252",
                "",
                "Sideboard",
                "1 Lurrus of the Dream-Den (IKO) 226",
            ],
            Lines(text));
    }

    [Fact]
    public void Keeps_the_companion_in_the_sideboard_too()
    {
        var deck = BrawlDeckWithCompanion();

        var text = ArenaExport.Render(deck, Mark, Known);

        Assert.Equal(["1 Lurrus of the Dream-Den (IKO) 226"], Section("Companion", text));
        Assert.Equal(["1 Lurrus of the Dream-Den (IKO) 226"], Section("Sideboard", text));
    }
}
