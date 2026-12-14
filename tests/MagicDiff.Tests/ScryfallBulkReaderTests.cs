using MagicDiff.Cards;
using MagicDiff.Cards.Scryfall;

namespace MagicDiff.Tests;

/// <summary>
/// Read against twelve real lines of Scryfall's bulk file. See docs/player-log.md, under
/// "Building the index", and Fixtures/README.md for why each line is in the fixture.
/// </summary>
public class ScryfallBulkReaderTests
{
    private static IEnumerable<string> Fixture() =>
        File.ReadLines(Path.Combine("Fixtures", "scryfall-default-cards-sample.jsonl"));

    /// <summary>The fixture's line for <paramref name="arenaId"/>; it must hold exactly one.</summary>
    private static string LineOf(int arenaId) =>
        Fixture().Single(line => line.Contains($"\"arena_id\":{arenaId},", StringComparison.Ordinal));

    private static CardPrinting PrintingOf(IEnumerable<CardPrinting> printings, int arenaId) =>
        Assert.Single(printings, printing => printing.ArenaId == arenaId);

    // --- What it reads --------------------------------------------------------------------------

    [Fact]
    public void Reads_the_fields_a_decklist_line_needs()
    {
        var reanimate = LineOf(104871);

        var printings = ScryfallBulkReader.Read([reanimate]);

        Assert.Equal([new CardPrinting(104871, "Reanimate", "mar", "20")], printings);
    }

    [Fact]
    public void Reads_every_card_with_an_arena_id()
    {
        var twelveLinesElevenOnArena = Fixture();

        var printings = ScryfallBulkReader.Read(twelveLinesElevenOnArena).ToList();

        Assert.Equal(11, printings.Count);
    }

    [Fact]
    public void Drops_a_card_that_is_not_on_arena()
    {
        var furySliver = Fixture().First();

        var printings = ScryfallBulkReader.Read([furySliver]);

        Assert.Empty(printings);
    }

    [Fact]
    public void Reads_a_token()
    {
        var citysBlessing = LineOf(67082);

        var printings = ScryfallBulkReader.Read([citysBlessing]);

        Assert.Equal("City's Blessing", PrintingOf(printings, 67082).Name);
    }

    // --- Names ----------------------------------------------------------------------------------

    [Fact]
    public void Keeps_both_halves_of_a_split_card_in_the_name()
    {
        var consecrateConsume = LineOf(69358);

        var printings = ScryfallBulkReader.Read([consecrateConsume]);

        Assert.Equal("Consecrate // Consume", PrintingOf(printings, 69358).Name);
    }

    [Fact]
    public void Keeps_both_faces_of_a_double_faced_card_in_the_name()
    {
        var skyclaveCleric = LineOf(73227);

        var printings = ScryfallBulkReader.Read([skyclaveCleric]);

        Assert.Equal("Skyclave Cleric // Skyclave Basilica", PrintingOf(printings, 73227).Name);
    }

    [Fact]
    public void Keeps_the_english_name_of_a_printing_in_another_language()
    {
        var japaneseDuress = LineOf(77571);

        var printings = ScryfallBulkReader.Read([japaneseDuress]);

        Assert.Equal("Duress", PrintingOf(printings, 77571).Name);
    }

    [Fact]
    public void Keeps_a_name_that_is_not_ascii()
    {
        var troll = LineOf(84803);

        var printings = ScryfallBulkReader.Read([troll]);

        Assert.Equal("Troll of Khazad-dûm", PrintingOf(printings, 84803).Name);
    }

    // --- Repeated ids ---------------------------------------------------------------------------

    [Fact]
    public void Returns_every_printing_of_an_id_shared_by_the_same_card_in_file_order()
    {
        var bothSiegeRhinos = Fixture();

        var printings = ScryfallBulkReader.Read(bothSiegeRhinos);

        Assert.Equal(
            [new CardPrinting(58337, "Siege Rhino", "ea1", "16"), new CardPrinting(58337, "Siege Rhino", "ktk", "200")],
            printings.Where(printing => printing.ArenaId == 58337));
    }

    [Fact]
    public void Returns_every_printing_of_an_id_shared_by_different_cards_in_file_order()
    {
        var doublecastAndUrzasBauble = Fixture();

        var printings = ScryfallBulkReader.Read(doublecastAndUrzasBauble);

        Assert.Equal(
            ["Doublecast", "Urza's Bauble"],
            printings.Where(printing => printing.ArenaId == 68814).Select(printing => printing.Name));
    }

    // --- Lines it cannot read: skipped, never fatal ---------------------------------------------

    [Fact]
    public void Drops_a_card_whose_arena_id_was_removed()
    {
        var reanimate = LineOf(104871);
        var withoutArenaId = reanimate.Remove(
            reanimate.IndexOf("\"arena_id\":104871,", StringComparison.Ordinal), "\"arena_id\":104871,".Length);

        var printings = ScryfallBulkReader.Read([withoutArenaId]);

        Assert.Empty(printings);
    }

    [Fact]
    public void A_line_cut_off_does_not_stop_the_ones_after_it()
    {
        var reanimate = LineOf(104871);
        var cutOff = reanimate[..(reanimate.Length / 2)];

        var printings = ScryfallBulkReader.Read([cutOff, reanimate]);

        Assert.Equal([new CardPrinting(104871, "Reanimate", "mar", "20")], printings);
    }

    [Fact]
    public void Reads_no_lines_as_no_printings()
    {
        string[] noLines = [];

        var printings = ScryfallBulkReader.Read(noLines);

        Assert.Empty(printings);
    }
}
