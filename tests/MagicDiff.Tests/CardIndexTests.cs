using MagicDiff.Cards;
using MagicDiff.Cards.Scryfall;

namespace MagicDiff.Tests;

/// <summary>
/// Build against the printings ScryfallBulkReader reads out of the twelve real lines of the
/// fixture. See docs/player-log.md, under "Building the index", for the rule on repeated ids.
/// </summary>
public class CardIndexTests
{
    private static List<CardPrinting> FixturePrintings() =>
        ScryfallBulkReader.Read(File.ReadLines(Path.Combine("Fixtures", "scryfall-default-cards-sample.jsonl")))
            .ToList();

    [Fact]
    public void Resolves_an_id_that_appears_once()
    {
        var printings = FixturePrintings();

        var index = CardIndex.Build(printings);

        Assert.Equal(new CardPrinting(104871, "Reanimate", "mar", "20"), index[104871]);
    }

    [Fact]
    public void Resolves_an_id_repeated_under_the_same_name_to_one_of_its_printings()
    {
        var printings = FixturePrintings();
        CardPrinting[] bothSiegeRhinos =
            [new CardPrinting(58337, "Siege Rhino", "ea1", "16"), new CardPrinting(58337, "Siege Rhino", "ktk", "200")];

        var index = CardIndex.Build(printings);

        Assert.Contains(index[58337], bothSiegeRhinos);
    }

    [Fact]
    public void Leaves_out_an_id_repeated_under_different_names()
    {
        var printings = FixturePrintings();

        var index = CardIndex.Build(printings);

        Assert.False(index.ContainsKey(68814));
    }

    [Fact]
    public void Leaves_out_an_id_repeated_under_different_names_whatever_their_order()
    {
        var printingsReversed = Enumerable.Reverse(FixturePrintings());

        var index = CardIndex.Build(printingsReversed);

        Assert.False(index.ContainsKey(68814));
    }

    [Fact]
    public void Does_not_resolve_an_id_it_never_saw()
    {
        var printingsWithoutLanguish = FixturePrintings();

        var index = CardIndex.Build(printingsWithoutLanguish);

        Assert.False(index.ContainsKey(72308));
    }

    [Fact]
    public void Holds_every_id_but_the_one_repeated_under_different_names()
    {
        var nineIdsOneUnderTwoNames = FixturePrintings();

        var index = CardIndex.Build(nineIdsOneUnderTwoNames);

        Assert.Equal(8, index.Count);
    }

    [Fact]
    public void Builds_no_printings_into_an_empty_index()
    {
        CardPrinting[] noPrintings = [];

        var index = CardIndex.Build(noPrintings);

        Assert.Empty(index);
    }

    // --- Completing it --------------------------------------------------------------------------

    [Fact]
    public void Completes_the_index_with_the_ids_it_does_not_have()
    {
        var index = CardIndex.Build(FixturePrintings());
        var chromeMox = new CardPrinting(95114, "Chrome Mox", "spg", null);

        var completed = CardIndex.Complete(index, [chromeMox]);

        Assert.Equal(chromeMox, completed[95114]);
        Assert.Equal(index.Count + 1, completed.Count);
    }

    [Fact]
    public void Keeps_the_printing_it_had_when_completing()
    {
        var index = CardIndex.Build(FixturePrintings());
        var withoutNumber = new CardPrinting(104871, "Reanimate", "mar", null);

        var completed = CardIndex.Complete(index, [withoutNumber]);

        Assert.Equal(new CardPrinting(104871, "Reanimate", "mar", "20"), completed[104871]);
    }

    /// <summary>Scryfall gives 68814 to both Doublecast and Urza's Bauble, so Build leaves it out.</summary>
    [Fact]
    public void Resolves_when_completing_an_id_left_out_for_its_different_names()
    {
        var index = CardIndex.Build(FixturePrintings());
        var doublecast = new CardPrinting(68814, "Doublecast", "ana", null);

        var completed = CardIndex.Complete(index, [doublecast]);

        Assert.Equal(doublecast, completed[68814]);
    }
}
