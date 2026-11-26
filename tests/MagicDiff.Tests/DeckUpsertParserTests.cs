using MagicDiff.Model;
using MagicDiff.Parsing;

namespace MagicDiff.Tests;

public class DeckUpsertParserTests
{
    /// <summary>
    /// Fixtures are read line by line, never whole: a real Player.log holds single lines in the
    /// megabytes. See Fixtures/README.md for where these bytes came from.
    /// </summary>
    private static IEnumerable<string> Fixture(string name) =>
        File.ReadLines(Path.Combine("Fixtures", name));

    [Fact]
    public void Parses_the_whole_deck_from_a_save_entry()
    {
        var saves = DeckUpsertParser.Parse(Fixture("deck-upsert-v3.log")).ToList();

        // Nine lines in, one deck out. The other eight are scene changes, Unity chatter and the
        // server's echo of the save — all of which the parser has to walk past.
        var save = Assert.Single(saves);

        // The only observed value so far. It is captured rather than assumed because a deletion
        // is precisely the event where the history matters most.
        Assert.Equal("Updated", save.ActionType);

        var deck = save.Deck;
        Assert.Equal(Guid.Parse("b0c3a886-3994-429c-8c3f-d63d3d78fa3c"), deck.DeckId);
        Assert.Equal("Jeskai Stella-Copy", deck.Name);
        Assert.Equal("Timeless", deck.Format);

        // 22 distinct cards, 60 in total: this fixture captures the save that cut a Shore Up and
        // took the mainboard from 61 down to a legal 60.
        Assert.Equal(22, deck.MainDeck.Count);
        Assert.Equal(60, deck.MainDeck.Sum(card => card.Quantity));

        // Pins the cardId/quantity pairing, and with it the order Arena sent. Alphabetical order
        // belongs to the snapshot writer, not here.
        Assert.Equal(new DeckCard(91482, 4), deck.MainDeck[0]);

        Assert.Equal(7, deck.Sideboard.Count);
        Assert.Equal(15, deck.Sideboard.Sum(card => card.Quantity));
    }

    [Fact]
    public void Ignores_entries_that_are_not_deck_saves()
    {
        // StartHook carries decks too, in a different shape and under a different label. Matching
        // it here would mean a login replayed as a save on every launch.
        Assert.Empty(DeckUpsertParser.Parse(Fixture("start-hook-trimmed.log")));
    }
}