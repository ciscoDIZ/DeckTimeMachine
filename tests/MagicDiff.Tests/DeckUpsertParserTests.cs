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

    /// <summary>
    /// The one real <c>DeckUpsertDeckV3</c> request line in the fixture. The edge cases below are
    /// all derived from it by deletion only — the same rule the trimmed fixtures follow — so every
    /// byte the parser sees is still a byte Arena wrote.
    /// </summary>
    private static string SaveLine() =>
        Fixture("deck-upsert-v3.log").Single(line =>
            line.StartsWith("[UnityCrossThreadLogger]==> DeckUpsertDeckV3 ", StringComparison.Ordinal));

    /// <summary>Removes the first occurrence of <paramref name="fragment"/>, which must exist.</summary>
    private static string Without(string line, string fragment)
    {
        // A fragment that is not there would leave the line untouched, and the test would pass
        // while proving nothing.
        var start = line.IndexOf(fragment, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Fragment not found in the fixture: {fragment}");
        return line.Remove(start, fragment.Length);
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

    [Fact]
    public void Parses_the_whole_deck_from_a_save_entry()
    {
        var saves = DeckUpsertParser.Parse(Fixture("deck-upsert-v3.log")).ToList();

        // Nine lines in, one deck out. The other eight are scene changes, Unity chatter and the
        // server's echo of the save — all of which the parser has to walk past.
        var save = Assert.Single(saves);

        // "Imported" is the other value observed. It is captured rather than assumed because a
        // deletion is precisely the event where the history matters most.
        Assert.Equal("Updated", save.ActionType);

        var deck = save.Deck;
        Assert.Equal(Guid.Parse("b0c3a886-3994-429c-8c3f-d63d3d78fa3c"), deck.DeckId);
        Assert.Equal("Jeskai Stella-Copy", deck.Name);
        Assert.Equal("Timeless", deck.Format);

        // 22 distinct cards, 60 in total: this fixture captures the save that cut a Shore Up and
        // took the mainboard from 61 down to a legal 60.
        Assert.Equal(22, deck.MainDeck.Count);
        Assert.Equal(60, deck.MainDeck.Sum(card => card.Quantity));

        // Pins the cardId/quantity pairing, and with it the order Arena sent. Sorting belongs to
        // SnapshotFormat, not here.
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

    [Fact]
    public void Returns_every_save_in_the_log()
    {
        // A session with two saves, built from real bytes by concatenation alone.
        var log = Fixture("deck-upsert-v3.log").Concat(Fixture("deck-upsert-v3.log"));

        Assert.Equal(2, DeckUpsertParser.Parse(log).Count());
    }

    // --- Entries that are not deck saves ---------------------------------------------------------

    [Fact]
    public void Skips_requests_to_other_endpoints()
    {
        // Every launch logs `==>` requests such as GetFormats; none of them is a save. Deleting
        // "Upsert" turns the real line into `==> DeckDeckV3 {...}`: a request, to an endpoint that
        // is not the one we want. Swap in a real GetFormats line once one has been captured.
        var otherEndpoint = Without(SaveLine(), "Upsert");

        Assert.Empty(DeckUpsertParser.Parse([otherEndpoint]));
    }

    [Fact]
    public void A_request_to_another_endpoint_does_not_stop_the_saves_after_it()
    {
        // Every launch logs requests before the first save. Skipping one has to mean moving on to
        // the next line, not giving up on the log. With a single line the two look the same.
        var otherEndpoint = Without(SaveLine(), "Upsert");

        Assert.Single(DeckUpsertParser.Parse([otherEndpoint, SaveLine()]));
    }

    // --- Broken entries: skipped, never fatal ----------------------------------------------------

    [Fact]
    public void Skips_a_save_whose_json_was_cut_off()
    {
        // What a tail reader sees if it catches a line while Arena is still writing it.
        var truncated = SaveLine()[..(SaveLine().Length / 2)];

        Assert.Empty(DeckUpsertParser.Parse([truncated]));
    }

    [Fact]
    public void A_broken_entry_does_not_stop_the_ones_after_it()
    {
        var truncated = SaveLine()[..(SaveLine().Length / 2)];
        var log = new[] { truncated }.Concat(Fixture("deck-upsert-v3.log"));

        // One bad line costs one entry, not the whole log.
        Assert.Single(DeckUpsertParser.Parse(log));
    }

    [Fact]
    public void A_request_cut_off_before_its_endpoint_does_not_stop_the_ones_after_it()
    {
        // Cut right after the arrow, the line still reads as a request but holds neither an
        // endpoint nor JSON, so it breaks before the JSON parser is ever reached.
        var line = SaveLine();
        var cut = line[..(line.IndexOf("==>", StringComparison.Ordinal) + "==>".Length)];

        Assert.Single(DeckUpsertParser.Parse([cut, SaveLine()]));
    }

    [Fact]
    public void Skips_an_entry_without_a_request()
    {
        var line = SaveLine();
        // Everything from `,"request":` to the closing brace of the envelope.
        var request = line[line.IndexOf(""","request":""", StringComparison.Ordinal)..^1];

        Assert.Empty(DeckUpsertParser.Parse([Without(line, request)]));
    }

    // --- Saves missing what a snapshot cannot do without -----------------------------------------

    [Fact]
    public void Skips_a_save_without_a_deck_id()
    {
        // The id names the snapshot file. Without it there is nowhere to write the deck.
        var line = Without(SaveLine(), """\"DeckId\":\"b0c3a886-3994-429c-8c3f-d63d3d78fa3c\",""");

        Assert.Empty(DeckUpsertParser.Parse([line]));
    }

    [Fact]
    public void Skips_a_save_without_a_name()
    {
        // The Name: line is the only thing tying a UUID-named file back to a deck a human knows.
        var line = Without(SaveLine(), """\"Name\":\"Jeskai Stella-Copy\",""");

        Assert.Empty(DeckUpsertParser.Parse([line]));
    }

    [Fact]
    public void Skips_a_save_without_card_lists()
    {
        // Drops the whole `Deck` object, leaving Summary and ActionType.
        var line = WithoutRange(SaveLine(), """,\"Deck\":{""", """,\"ActionType\":""");

        Assert.Empty(DeckUpsertParser.Parse([line]));
    }

    [Fact]
    public void Skips_a_save_without_a_main_deck()
    {
        // Read as empty, a missing main deck would enter the history as the player removing every
        // card, and the next good save as adding them all back. Unlike the sideboard, an empty
        // main deck is never what the key's absence means.
        var line = WithoutRange(SaveLine(), """\"MainDeck\":[""", """\"Sideboard\":""");

        Assert.Empty(DeckUpsertParser.Parse([line]));
    }

    // --- Saves missing what a snapshot can do without --------------------------------------------

    [Fact]
    public void Format_is_optional()
    {
        // Attributes are a list searched by name, and Arena omits what it has no value for.
        var line = Without(SaveLine(), """,{\"name\":\"Format\",\"value\":\"Timeless\"}""");

        var save = Assert.Single(DeckUpsertParser.Parse([line]));
        Assert.Null(save.Deck.Format);
        Assert.Equal("Jeskai Stella-Copy", save.Deck.Name);
    }

    [Fact]
    public void Attributes_are_optional()
    {
        var line = WithoutRange(SaveLine(), """\"Attributes\":[""", """\"Description\":""");

        var save = Assert.Single(DeckUpsertParser.Parse([line]));
        Assert.Null(save.Deck.Format);
    }

    [Fact]
    public void A_missing_sideboard_reads_as_empty()
    {
        var line = WithoutRange(SaveLine(), """\"Sideboard\":[""", """\"CommandZone\":""");

        var save = Assert.Single(DeckUpsertParser.Parse([line]));
        Assert.Empty(save.Deck.Sideboard);
        Assert.Equal(22, save.Deck.MainDeck.Count);
    }

    // --- When the save was made ------------------------------------------------------------------

    [Fact]
    public void Reads_when_the_save_was_made()
    {
        // The commit is dated with this instant, so re-reading a log replays nothing and a match
        // in v2 lands on the version that was live when it was played. Arena double-encodes it:
        // the attribute's value is a JSON string that itself holds a quoted timestamp.
        var save = Assert.Single(DeckUpsertParser.Parse([SaveLine()]));

        var expected = new DateTimeOffset(2026, 9, 7, 10, 39, 42, TimeSpan.FromHours(1))
            .AddTicks(5_768_820);
        Assert.Equal(expected, save.LastUpdated);

        // DateTimeOffset equality compares instants only. The offset is checked on its own, so
        // a parser that converts to UTC or to the machine's zone still fails here.
        Assert.Equal(TimeSpan.FromHours(1), save.LastUpdated?.Offset);
    }

    [Fact]
    public void LastUpdated_is_optional()
    {
        // Every save seen so far has carried it, but like Format it is an attribute looked up by
        // name. Without it the deck is still worth keeping; the writer falls back to the clock.
        var line = Without(SaveLine(),
            """,{\"name\":\"LastUpdated\",\"value\":\"\\\"2026-09-07T10:39:42.576882+01:00\\\"\"}""");

        var save = Assert.Single(DeckUpsertParser.Parse([line]));
        Assert.Null(save.LastUpdated);
        Assert.Equal("Jeskai Stella-Copy", save.Deck.Name);
    }

    [Fact]
    public void An_empty_LastUpdated_reads_as_missing()
    {
        // The attribute is there, the timestamp inside its quotes is not.
        var line = Without(SaveLine(), "2026-09-07T10:39:42.576882+01:00");

        var save = Assert.Single(DeckUpsertParser.Parse([line]));
        Assert.Null(save.LastUpdated);
    }

    [Fact]
    public void A_LastUpdated_without_its_date_reads_as_missing()
    {
        // A lenient parse accepts a bare time and fills in today's date, silently moving the save
        // to the day the log was read. A timestamp that is not whole is no timestamp at all.
        var line = Without(SaveLine(), "2026-09-07T");

        var save = Assert.Single(DeckUpsertParser.Parse([line]));
        Assert.Null(save.LastUpdated);
    }

    [Fact]
    public void Reads_when_an_imported_deck_was_saved()
    {
        // Arena dates an import in UTC and writes the zone as "Z", where an edit carries a numeric
        // offset. Read as missing, the import would be dated with the clock, and the edits made
        // before the log was read would look older than it and be skipped.
        var save = Assert.Single(DeckUpsertParser.Parse(Fixture("deck-import-v3.log")));

        Assert.Equal("Imported", save.ActionType);

        var expected = new DateTimeOffset(2026, 12, 3, 10, 15, 32, TimeSpan.Zero)
            .AddTicks(7_763_498);
        Assert.Equal(expected, save.LastUpdated);

        // As above: a parser that converts to the machine's zone still fails here.
        Assert.Equal(TimeSpan.Zero, save.LastUpdated?.Offset);
    }

    [Fact]
    public void A_LastUpdated_without_its_zone_reads_as_missing()
    {
        // Without a zone the parse would fall back on the machine's, and the same log would give
        // different instants on different computers.
        var line = Without(SaveLine(), "+01:00");

        var save = Assert.Single(DeckUpsertParser.Parse([line]));
        Assert.Null(save.LastUpdated);
    }

    [Fact]
    public void Keeps_a_deck_with_an_empty_main_deck()
    {
        // A deck the player has just created is saved before it holds a card. Arena sends the key
        // with an empty list: that is a real state of the deck, not a gap.
        var line = WithoutRange(SaveLine(), """{\"cardId\":91482""", """],\"Sideboard\":""");

        var save = Assert.Single(DeckUpsertParser.Parse([line]));
        Assert.Empty(save.Deck.MainDeck);
        Assert.Equal(7, save.Deck.Sideboard.Count);
    }
}