using MagicDiff.Cards;
using MagicDiff.Cards.SeventeenLands;

namespace MagicDiff.Tests;

/// <summary>
/// Read against nine real cards of 17Lands' list. See Fixtures/README.md for why each one is in
/// the fixture.
/// </summary>
public class SeventeenLandsReaderTests
{
    private static string[] Fixture() =>
        File.ReadAllLines(Path.Combine("Fixtures", "17lands-cards-sample.csv"));

    private static string Header() => Fixture()[0];

    private static string LineOf(int id) =>
        Fixture().Single(line => line.StartsWith($"{id},", StringComparison.Ordinal));

    /// <summary>The set in lower case, as Scryfall writes it.</summary>
    [Fact]
    public void Reads_a_card_without_its_collector_number()
    {
        var printings = SeventeenLandsReader.Read([Header(), LineOf(95114)]);

        Assert.Equal([new CardPrinting(95114, "Chrome Mox", "spg", null)], printings);
    }

    [Fact]
    public void Reads_every_card_but_not_the_header()
    {
        var headerAndNineCards = Fixture();

        var printings = SeventeenLandsReader.Read(headerAndNineCards);

        Assert.Equal(9, printings.Count());
    }

    /// <summary>
    /// <code>
    /// 51281,ROE,"Emrakul, the Aeons Torn",mythic,…
    /// 106774,TRK,"Dr. Leonard ""Bones"" McCoy",rare,…
    /// </code>
    /// </summary>
    [Theory]
    [InlineData(51281, "Emrakul, the Aeons Torn")]
    [InlineData(106774, "Dr. Leonard \"Bones\" McCoy")]
    [InlineData(99609, "Life // Death")]
    public void Reads_a_name_with_commas_quotes_or_slashes(int id, string name)
    {
        var printings = SeventeenLandsReader.Read([Header(), LineOf(id)]);

        Assert.Equal(name, Assert.Single(printings).Name);
    }

    [Theory]
    [InlineData("95114")]
    [InlineData("")]
    [InlineData("<html>Not found</html>")]
    [InlineData("51281,ROE,\"Emrakul")]
    public void A_line_it_cannot_read_does_not_stop_the_ones_after_it(string broken)
    {
        var printings = SeventeenLandsReader.Read([Header(), broken, LineOf(104871)]);

        Assert.Equal("Reanimate", Assert.Single(printings).Name);
    }
}
