using MagicDiff.Model;
using MagicDiff.Parsing;

namespace MagicDiff.Tests;

/// <summary>
/// See docs/player-log.md for the <c>StartHook</c> response, and Fixtures/README.md for why each
/// deck of the fixture is there.
/// </summary>
public class StartHookParserTests
{
    private static readonly Guid RaphAndMike = Guid.Parse("de9da4ad-2f7c-428f-95e3-256cc4881930");
    private static readonly Guid EsperAgentBlink = Guid.Parse("a700862c-10eb-463e-957a-4ae64942ee18");
    private static readonly Guid LurrusTempo = Guid.Parse("94413676-28d8-4de8-b40e-30d6b9c02390");
    private static readonly Guid GrixisControl = Guid.Parse("331fa75f-90b5-4a96-b271-9580a12957d2");
    private static readonly Guid BaronHelmutZemo = Guid.Parse("d7890ee5-139e-4e16-a210-0d9402b9caba");
    private static readonly Guid Precon = Guid.Parse("6af86d5a-8797-4762-b90b-fa77f8b1b0f8");

    private static readonly Guid[] DecksThePlayerBuilt =
        [GrixisControl, EsperAgentBlink, LurrusTempo, BaronHelmutZemo, RaphAndMike];

    private static IEnumerable<string> Fixture() =>
        File.ReadLines(Path.Combine("Fixtures", "start-hook-v3.log"));

    /// <summary>
    /// The fixture's lines: the timestamp header, the <c>&lt;== StartHook(…)</c> line, the JSON
    /// body and a deck save, in that order.
    /// </summary>
    private static string[] Lines() => Fixture().ToArray();

    private static string[] LoginWithBody(string body)
    {
        var lines = Lines();
        return [lines[0], lines[1], body];
    }

    /// <summary>Removes everything from <paramref name="from"/> up to, not including, <paramref name="until"/>.</summary>
    private static string WithoutRange(string line, string from, string until)
    {
        var start = line.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Fragment not found in the fixture: {from}");
        var end = line.IndexOf(until, start, StringComparison.Ordinal);
        Assert.True(end > start, $"Fragment not found in the fixture: {until}");
        return line.Remove(start, end - start);
    }

    private static string CutInHalf(string line) => line[..(line.Length / 2)];

    private static Deck DeckOf(IEnumerable<DeckSave> saves, Guid deckId) =>
        Assert.Single(saves, save => save.Deck.DeckId == deckId).Deck;

    [Fact]
    public void Reads_every_deck_the_player_built()
    {
        var login = Fixture();

        var saves = StartHookParser.Parse(login);

        Assert.Equal(DecksThePlayerBuilt, saves.Select(save => save.Deck.DeckId));
    }

    [Fact]
    public void Leaves_out_the_precons()
    {
        var login = Fixture();

        var saves = StartHookParser.Parse(login);

        Assert.DoesNotContain(saves, save => save.Deck.DeckId == Precon);
    }

    /// <summary>
    /// The body the parser gets: the fixture's, with the precon renamed the way most of them are.
    /// Its summary still has no <c>LastUpdated</c>, so the name is all that changes.
    /// <code>
    /// {
    ///   "DeckSummaries": [
    ///     …,
    ///     { "DeckIdInternal": "6af86d5a-…", "Name": "?=?Loc/Decks/Precon/CC_ANB_B",
    ///       "Attributes": [ { "name": "Format", "value": … } ], … }
    ///   ],
    ///   …
    /// }
    /// </code>
    /// </summary>
    [Fact]
    public void Leaves_out_a_precon_whatever_its_name()
    {
        var precon = Lines()[2].Replace("?=?Loc/Decks/Precon/Precon_TLA_StoryDeck_Book1", "?=?Loc/Decks/Precon/CC_ANB_B");

        var saves = StartHookParser.Parse(LoginWithBody(precon));

        Assert.DoesNotContain(saves, save => save.Deck.DeckId == Precon);
    }

    [Fact]
    public void Joins_each_deck_to_its_summary_by_id()
    {
        var login = Fixture();

        var saves = StartHookParser.Parse(login);

        var deck = DeckOf(saves, RaphAndMike);
        Assert.Equal("Raph & Mike Reanimator", deck.Name);
        Assert.Equal("Timeless", deck.Format);
        Assert.Equal(new DeckCard(100624, 1), deck.MainDeck[0]);
        Assert.Equal(60, deck.MainDeck.Sum(card => card.Quantity));
        Assert.Equal(15, deck.Sideboard.Sum(card => card.Quantity));
    }

    [Fact]
    public void Reads_a_missing_sideboard_as_empty()
    {
        var login = Fixture();

        var saves = StartHookParser.Parse(login);

        var deck = DeckOf(saves, EsperAgentBlink);
        Assert.NotEmpty(deck.MainDeck);
        Assert.Empty(deck.Sideboard);
    }

    [Fact]
    public void Keeps_the_date_of_the_last_update_with_its_offset()
    {
        var login = Fixture();

        var saves = StartHookParser.Parse(login);

        var save = Assert.Single(saves, save => save.Deck.DeckId == RaphAndMike);
        var expected = new DateTimeOffset(2026, 10, 14, 20, 8, 44, TimeSpan.FromHours(1)).AddTicks(7818121);
        Assert.Equal(expected, save.LastUpdated);
        Assert.Equal(TimeSpan.FromHours(1), save.LastUpdated?.Offset);
    }

    [Fact]
    public void Reads_the_sentinel_as_no_date()
    {
        var login = Fixture();

        var saves = StartHookParser.Parse(login);

        var save = Assert.Single(saves, save => save.Deck.DeckId == GrixisControl);
        Assert.Null(save.LastUpdated);
    }

    /// <summary>
    /// The body the parser gets: the fixture's, with the <c>DecksInternal</c> key gone. That is what the
    /// later <c>StartHook</c> responses of a session look like.
    /// <code>
    /// {
    ///   "DeckSummaries": [ { "DeckIdInternal": "331fa75f-…", "Name": "grixis control", … }, … ],
    ///   "DecksCacheVersion": …,
    ///   "DeckLimit": …,
    ///   …
    /// }
    /// </code>
    /// </summary>
    [Fact]
    public void Skips_a_response_without_decks()
    {
        var laterInTheSession = WithoutRange(Lines()[2], "\"DecksInternal\": ", "\"DeckLimit\": ");

        var saves = StartHookParser.Parse(LoginWithBody(laterInTheSession));

        Assert.Empty(saves);
    }

    /// <summary>
    /// The body the parser gets: the fixture's, with RaphAndMike's entry cut out of <c>DecksInternal</c>.
    /// Its summary is still there, so six summaries meet five decks.
    /// <code>
    /// {
    ///   "DeckSummaries": [
    ///     …,
    ///     { "DeckIdInternal": "de9da4ad-…", "Name": "Raph &amp; Mike Reanimator", … },
    ///     { "DeckIdInternal": "6af86d5a-…", "Name": "?=?Loc/Decks/Precon/…", … }
    ///   ],
    ///   "DecksInternal": {
    ///     …,
    ///     "d7890ee5-…": { "MainDeck": [ … ], … },
    ///     "6af86d5a-…": { "MainDeck": [ … ] }
    ///   },
    ///   …
    /// }
    /// </code>
    /// </summary>
    [Fact]
    public void Skips_a_summary_whose_deck_is_missing()
    {
        var withoutRaphAndMikesCards = WithoutRange(Lines()[2], $"\"{RaphAndMike}\": {{ ", $"\"{Precon}\": {{ ");

        var saves = StartHookParser.Parse(LoginWithBody(withoutRaphAndMikesCards));

        Assert.Equal(DecksThePlayerBuilt.Where(id => id != RaphAndMike), saves.Select(save => save.Deck.DeckId));
    }

    [Fact]
    public void Ignores_the_saves()
    {
        var onlyTheSave = Lines()[3];

        var saves = StartHookParser.Parse([onlyTheSave]);

        Assert.Empty(saves);
    }

    [Fact]
    public void Skips_a_broken_response_and_reads_on()
    {
        var stillBeingWritten = CutInHalf(Lines()[2]);
        var log = LoginWithBody(stillBeingWritten).Concat(Fixture());

        var saves = StartHookParser.Parse(log);

        Assert.Equal(DecksThePlayerBuilt, saves.Select(save => save.Deck.DeckId));
    }

    // --- Commander and companion ----------------------------------------------------------------

    /// <summary>
    /// <code>
    /// "d7890ee5-…": { "MainDeck": [ … 59 cards … ], "CommandZone": [ { "cardId": 104982, "quantity": 1 } ], … }
    /// </code>
    /// </summary>
    [Fact]
    public void Reads_the_commander_of_a_Brawl_deck()
    {
        var login = Fixture();

        var saves = StartHookParser.Parse(login);

        var deck = DeckOf(saves, BaronHelmutZemo);
        Assert.Equal([new DeckCard(104982, 1)], deck.Commander);
        Assert.Equal(59, deck.MainDeck.Sum(card => card.Quantity));
    }

    /// <summary>
    /// <code>
    /// "94413676-…": { "MainDeck": [ … ], "Sideboard": [ …, { "cardId": 71293, "quantity": 1 } ],
    ///                 "Companions": [ { "cardId": 71293, "quantity": 1 } ], … }
    /// </code>
    /// </summary>
    [Fact]
    public void Reads_the_companion_and_keeps_it_in_the_sideboard()
    {
        var login = Fixture();

        var saves = StartHookParser.Parse(login);

        var deck = DeckOf(saves, LurrusTempo);
        Assert.Equal([new DeckCard(71293, 1)], deck.Companion);
        Assert.Contains(new DeckCard(71293, 1), deck.Sideboard);
    }

    /// <summary>Arena leaves out the keys of the sections it has nothing for.</summary>
    [Fact]
    public void Reads_a_deck_without_a_commander_or_a_companion_as_empty()
    {
        var login = Fixture();

        var saves = StartHookParser.Parse(login);

        var deck = DeckOf(saves, RaphAndMike);
        Assert.Empty(deck.Commander);
        Assert.Empty(deck.Companion);
    }
}
