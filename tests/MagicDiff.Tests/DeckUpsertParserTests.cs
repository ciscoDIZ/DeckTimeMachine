using MagicDiff.Model;
using MagicDiff.Parsing;

namespace MagicDiff.Tests;

/// <summary>
/// See docs/architecture.md, under "Tolerate a log format that will break" and "Required and
/// optional fields in a deck save", and Fixtures/README.md for how the edge cases are derived.
/// </summary>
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

    /// <summary>
    /// Removes the first occurrence of <paramref name="fragment"/>. A fragment that is not there
    /// fails the test, rather than leaving the line untouched and proving nothing.
    /// </summary>
    private static string Without(string line, string fragment)
    {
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

    private static string CutInHalf(string line) => line[..(line.Length / 2)];

    [Fact]
    public void Parses_the_whole_deck_from_a_save_entry()
    {
        var nineLinesWithOneSave = Fixture("deck-upsert-v3.log");

        var saves = DeckUpsertParser.Parse(nineLinesWithOneSave).ToList();

        var save = Assert.Single(saves);
        Assert.Equal("Updated", save.ActionType);
        var deck = save.Deck;
        Assert.Equal(Guid.Parse("b0c3a886-3994-429c-8c3f-d63d3d78fa3c"), deck.DeckId);
        Assert.Equal("Jeskai Stella-Copy", deck.Name);
        Assert.Equal("Timeless", deck.Format);
        Assert.Equal(22, deck.MainDeck.Count);
        Assert.Equal(60, deck.MainDeck.Sum(card => card.Quantity));
        Assert.Equal(new DeckCard(91482, 4), deck.MainDeck[0]);
        Assert.Equal(7, deck.Sideboard.Count);
        Assert.Equal(15, deck.Sideboard.Sum(card => card.Quantity));
    }

    [Fact]
    public void Reads_only_the_save_after_a_login_dump()
    {
        var loginThenSave = Fixture("start-hook-v3.log");

        var saves = DeckUpsertParser.Parse(loginThenSave);

        var save = Assert.Single(saves);
        Assert.Equal(Guid.Parse("de9da4ad-2f7c-428f-95e3-256cc4881930"), save.Deck.DeckId);
    }

    [Fact]
    public void Returns_every_save_in_the_log()
    {
        var sessionWithTwoSaves = Fixture("deck-upsert-v3.log").Concat(Fixture("deck-upsert-v3.log"));

        var saves = DeckUpsertParser.Parse(sessionWithTwoSaves);

        Assert.Equal(2, saves.Count());
    }

    // --- Entries that are not deck saves ---------------------------------------------------------

    [Fact]
    public void Skips_requests_to_other_endpoints()
    {
        var otherEndpoint = Without(SaveLine(), "Upsert");

        var saves = DeckUpsertParser.Parse([otherEndpoint]);

        Assert.Empty(saves);
    }

    [Fact]
    public void A_request_to_another_endpoint_does_not_stop_the_saves_after_it()
    {
        var otherEndpoint = Without(SaveLine(), "Upsert");

        var saves = DeckUpsertParser.Parse([otherEndpoint, SaveLine()]);

        Assert.Single(saves);
    }

    // --- Broken entries: skipped, never fatal ----------------------------------------------------

    [Fact]
    public void Skips_a_save_whose_json_was_cut_off()
    {
        var stillBeingWritten = CutInHalf(SaveLine());

        var saves = DeckUpsertParser.Parse([stillBeingWritten]);

        Assert.Empty(saves);
    }

    [Fact]
    public void A_broken_entry_does_not_stop_the_ones_after_it()
    {
        var stillBeingWritten = CutInHalf(SaveLine());
        var log = new[] { stillBeingWritten }.Concat(Fixture("deck-upsert-v3.log"));

        var saves = DeckUpsertParser.Parse(log);

        Assert.Single(saves);
    }

    [Fact]
    public void A_request_cut_off_before_its_endpoint_does_not_stop_the_ones_after_it()
    {
        var line = SaveLine();
        var onlyTheArrow = line[..(line.IndexOf("==>", StringComparison.Ordinal) + "==>".Length)];

        var saves = DeckUpsertParser.Parse([onlyTheArrow, SaveLine()]);

        Assert.Single(saves);
    }

    [Fact]
    public void Skips_an_entry_without_a_request()
    {
        var line = SaveLine();
        var requestUpToTheEnvelopesEnd = line[line.IndexOf(""","request":""", StringComparison.Ordinal)..^1];
        var withoutRequest = Without(line, requestUpToTheEnvelopesEnd);

        var saves = DeckUpsertParser.Parse([withoutRequest]);

        Assert.Empty(saves);
    }

    // --- Saves missing what a snapshot cannot do without -----------------------------------------

    [Fact]
    public void Skips_a_save_without_a_deck_id()
    {
        var withoutId = Without(SaveLine(), """\"DeckId\":\"b0c3a886-3994-429c-8c3f-d63d3d78fa3c\",""");

        var saves = DeckUpsertParser.Parse([withoutId]);

        Assert.Empty(saves);
    }

    [Fact]
    public void Skips_a_save_without_a_name()
    {
        var withoutName = Without(SaveLine(), """\"Name\":\"Jeskai Stella-Copy\",""");

        var saves = DeckUpsertParser.Parse([withoutName]);

        Assert.Empty(saves);
    }

    [Fact]
    public void Skips_a_save_without_card_lists()
    {
        var withoutDeckObject = WithoutRange(SaveLine(), """,\"Deck\":{""", """,\"ActionType\":""");

        var saves = DeckUpsertParser.Parse([withoutDeckObject]);

        Assert.Empty(saves);
    }

    [Fact]
    public void Skips_a_save_without_a_main_deck()
    {
        var withoutMainDeckKey = WithoutRange(SaveLine(), """\"MainDeck\":[""", """\"Sideboard\":""");

        var saves = DeckUpsertParser.Parse([withoutMainDeckKey]);

        Assert.Empty(saves);
    }

    // --- Saves missing what a snapshot can do without --------------------------------------------

    [Fact]
    public void Format_is_optional()
    {
        var withoutFormat = Without(SaveLine(), """,{\"name\":\"Format\",\"value\":\"Timeless\"}""");

        var saves = DeckUpsertParser.Parse([withoutFormat]);

        var save = Assert.Single(saves);
        Assert.Null(save.Deck.Format);
        Assert.Equal("Jeskai Stella-Copy", save.Deck.Name);
    }

    [Fact]
    public void Attributes_are_optional()
    {
        var withoutAttributes = WithoutRange(SaveLine(), """\"Attributes\":[""", """\"Description\":""");

        var saves = DeckUpsertParser.Parse([withoutAttributes]);

        var save = Assert.Single(saves);
        Assert.Null(save.Deck.Format);
    }

    [Fact]
    public void A_missing_sideboard_reads_as_empty()
    {
        var withoutSideboard = WithoutRange(SaveLine(), """\"Sideboard\":[""", """\"CommandZone\":""");

        var saves = DeckUpsertParser.Parse([withoutSideboard]);

        var save = Assert.Single(saves);
        Assert.Empty(save.Deck.Sideboard);
        Assert.Equal(22, save.Deck.MainDeck.Count);
    }

    // --- When the save was made ------------------------------------------------------------------

    [Fact]
    public void Reads_when_the_save_was_made()
    {
        var savedAt = new DateTimeOffset(2026, 9, 7, 10, 39, 42, TimeSpan.FromHours(1)).AddTicks(5_768_820);

        var saves = DeckUpsertParser.Parse([SaveLine()]);

        var save = Assert.Single(saves);
        Assert.Equal(savedAt, save.LastUpdated);
        Assert.Equal(savedAt.Offset, save.LastUpdated?.Offset);
    }

    [Fact]
    public void LastUpdated_is_optional()
    {
        var withoutLastUpdated = Without(SaveLine(),
            """,{\"name\":\"LastUpdated\",\"value\":\"\\\"2026-09-07T10:39:42.576882+01:00\\\"\"}""");

        var saves = DeckUpsertParser.Parse([withoutLastUpdated]);

        var save = Assert.Single(saves);
        Assert.Null(save.LastUpdated);
        Assert.Equal("Jeskai Stella-Copy", save.Deck.Name);
    }

    [Fact]
    public void An_empty_LastUpdated_reads_as_missing()
    {
        var onlyTheQuotesLeft = Without(SaveLine(), "2026-09-07T10:39:42.576882+01:00");

        var saves = DeckUpsertParser.Parse([onlyTheQuotesLeft]);

        var save = Assert.Single(saves);
        Assert.Null(save.LastUpdated);
    }

    [Fact]
    public void A_LastUpdated_without_its_date_reads_as_missing()
    {
        var bareTime = Without(SaveLine(), "2026-09-07T");

        var saves = DeckUpsertParser.Parse([bareTime]);

        var save = Assert.Single(saves);
        Assert.Null(save.LastUpdated);
    }

    [Fact]
    public void Reads_when_an_imported_deck_was_saved()
    {
        var importedAtInUtc = new DateTimeOffset(2026, 12, 3, 10, 15, 32, TimeSpan.Zero).AddTicks(7_763_498);

        var saves = DeckUpsertParser.Parse(Fixture("deck-import-v3.log"));

        var save = Assert.Single(saves);
        Assert.Equal("Imported", save.ActionType);
        Assert.Equal(importedAtInUtc, save.LastUpdated);
        Assert.Equal(importedAtInUtc.Offset, save.LastUpdated?.Offset);
    }

    [Fact]
    public void A_LastUpdated_without_its_zone_reads_as_missing()
    {
        var withoutZone = Without(SaveLine(), "+01:00");

        var saves = DeckUpsertParser.Parse([withoutZone]);

        var save = Assert.Single(saves);
        Assert.Null(save.LastUpdated);
    }

    [Fact]
    public void Keeps_a_deck_with_an_empty_main_deck()
    {
        var justCreated = WithoutRange(SaveLine(), """{\"cardId\":91482""", """],\"Sideboard\":""");

        var saves = DeckUpsertParser.Parse([justCreated]);

        var save = Assert.Single(saves);
        Assert.Empty(save.Deck.MainDeck);
        Assert.Equal(7, save.Deck.Sideboard.Count);
    }

    // --- Commander and companion ----------------------------------------------------------------

    /// <summary>
    /// The fixture's save has both, empty: <c>\"CommandZone\":[],\"Companions\":[]</c>. A save with
    /// cards in them is read in LogImporterTests, which may vary the line.
    /// </summary>
    [Fact]
    public void Reads_empty_commander_and_companion_as_empty()
    {
        var save = SaveLine();

        var deck = Assert.Single(DeckUpsertParser.Parse([save])).Deck;

        Assert.Empty(deck.Commander);
        Assert.Empty(deck.Companion);
    }

    /// <summary>
    /// A Brawl deck of 100 cards imported from the clipboard, then renamed. Its save:
    /// <code>
    /// \"Format\",\"value\":\"HistoricBrawl\" … \"MainDeck\":[ … 99 cards … ],\"Sideboard\":[],
    /// \"CommandZone\":[{\"cardId\":104990,\"quantity\":1}],\"Companions\":[] … \"ActionType\":\"Imported\"
    /// </code>
    /// </summary>
    [Fact]
    public void Reads_the_commander_of_a_Brawl_deck_of_a_hundred_cards()
    {
        var importThenRename = Fixture("deck-upsert-brawl-v3.log");

        var imported = DeckUpsertParser.Parse(importThenRename).First();

        Assert.Equal("Imported", imported.ActionType);
        Assert.Equal("HistoricBrawl", imported.Deck.Format);
        Assert.Equal([new DeckCard(104990, 1)], imported.Deck.Commander);
        Assert.Equal(99, imported.Deck.MainDeck.Sum(card => card.Quantity));
        Assert.Empty(imported.Deck.Sideboard);
    }

    /// <summary>See "Not every edit moves the date" in docs/player-log.md.</summary>
    [Fact]
    public void A_rename_keeps_the_commander_and_the_date()
    {
        var importThenRename = Fixture("deck-upsert-brawl-v3.log");

        var saves = DeckUpsertParser.Parse(importThenRename).ToList();

        Assert.Equal(["Imported Deck (2)", "Dr Doom Historic Brawl"], saves.Select(save => save.Deck.Name));
        Assert.Equal(saves[0].Deck.Commander, saves[1].Deck.Commander);
        Assert.Equal(saves[0].LastUpdated, saves[1].LastUpdated);
    }

    [Fact]
    public void A_save_without_commander_or_companion_keys_reads_them_as_empty()
    {
        var withoutBoth = Without(SaveLine(), """\"CommandZone\":[],\"Companions\":[],""");

        var deck = Assert.Single(DeckUpsertParser.Parse([withoutBoth])).Deck;

        Assert.Empty(deck.Commander);
        Assert.Empty(deck.Companion);
    }
}
