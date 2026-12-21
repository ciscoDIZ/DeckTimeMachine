using MagicDiff.Model;
using MagicDiff.Snapshots;

namespace MagicDiff.Tests;

/// <summary>
/// See docs/architecture.md, under "Line by line".
/// </summary>
public class SnapshotFormatTests
{
    private static readonly Guid AnyId = Guid.Parse("b0c3a886-3994-429c-8c3f-d63d3d78fa3c");

    private static Deck DeckWith(
        IReadOnlyList<DeckCard>? mainDeck = null,
        IReadOnlyList<DeckCard>? sideboard = null,
        string? format = "Timeless") =>
        new(AnyId, "Jeskai Stella-Copy", format, mainDeck ?? [], sideboard ?? []);

    private static DeckCard Card(int id, int quantity) => new(id, quantity);

    /// <summary>
    /// The expected text, joined with <c>\n</c> and ending in one. Not a raw string literal: its
    /// line endings would be whatever the test file has on disk, and a checkout that converts
    /// them to <c>\r\n</c> would make the tests disagree with the format they are specifying.
    /// </summary>
    private static string Lines(params string[] lines) => string.Join("\n", lines) + "\n";

    // --- The format -----------------------------------------------------------------------------

    [Fact]
    public void Writes_the_name_the_format_and_both_sections()
    {
        var deck = DeckWith(
            mainDeck: [Card(72308, 4), Card(86856, 1)],
            sideboard: [Card(70205, 2)]);

        var text = SnapshotFormat.Render(deck);

        Assert.Equal(
            Lines(
                "Name: Jeskai Stella-Copy",
                "Format: Timeless",
                "",
                "Deck",
                "4 72308",
                "1 86856",
                "",
                "Sideboard",
                "2 70205"),
            text);
    }

    [Fact]
    public void Writes_an_unknown_format_rather_than_leaving_the_line_out()
    {
        var noFormat = DeckWith(format: null);

        var text = SnapshotFormat.Render(noFormat);

        Assert.Contains("\nFormat: unknown\n", text);
    }

    [Fact]
    public void Writes_an_empty_sideboard_as_a_header_with_no_cards()
    {
        var noSideboard = DeckWith(mainDeck: [Card(72308, 4)]);

        var text = SnapshotFormat.Render(noSideboard);

        Assert.EndsWith(Lines("", "Sideboard"), text);
    }

    [Fact]
    public void Writes_both_headers_for_a_deck_with_no_cards_at_all()
    {
        var justCreated = DeckWith();

        var text = SnapshotFormat.Render(justCreated);

        Assert.Equal(
            Lines(
                "Name: Jeskai Stella-Copy",
                "Format: Timeless",
                "",
                "Deck",
                "",
                "Sideboard"),
            text);
    }

    // --- Order and determinism ------------------------------------------------------------------

    [Fact]
    public void Sorts_cards_by_id_as_numbers_not_as_text()
    {
        var idsOfMixedLength = DeckWith(mainDeck: [Card(86856, 1), Card(9, 1), Card(100, 1)]);

        var text = SnapshotFormat.Render(idsOfMixedLength);

        Assert.Contains(Lines("Deck", "1 9", "1 100", "1 86856"), text);
    }

    [Fact]
    public void The_same_deck_in_a_different_order_gives_the_same_bytes()
    {
        var one = DeckWith(mainDeck: [Card(72308, 4), Card(86856, 1)], sideboard: [Card(70205, 2), Card(68653, 1)]);
        var reordered = DeckWith(mainDeck: [Card(86856, 1), Card(72308, 4)], sideboard: [Card(68653, 1), Card(70205, 2)]);

        var oneText = SnapshotFormat.Render(one);
        var reorderedText = SnapshotFormat.Render(reordered);

        Assert.Equal(oneText, reorderedText);
    }

    [Fact]
    public void Merges_a_repeated_card_into_one_line()
    {
        var repeated = DeckWith(mainDeck: [Card(72308, 2), Card(86856, 1), Card(72308, 2)]);

        var text = SnapshotFormat.Render(repeated);

        Assert.Contains(Lines("Deck", "4 72308", "1 86856"), text);
    }

    [Fact]
    public void Keeps_a_card_that_is_in_both_the_deck_and_the_sideboard_in_both()
    {
        var onBothSides = DeckWith(mainDeck: [Card(72308, 2)], sideboard: [Card(72308, 1)]);

        var text = SnapshotFormat.Render(onBothSides);

        Assert.Contains(Lines("Deck", "2 72308", ""), text);
        Assert.EndsWith(Lines("Sideboard", "1 72308"), text);
    }

    // --- Exact bytes ----------------------------------------------------------------------------

    [Fact]
    public void Uses_only_line_feeds_whatever_the_platform()
    {
        var deck = DeckWith(mainDeck: [Card(72308, 4)], sideboard: [Card(70205, 2)]);

        var text = SnapshotFormat.Render(deck);

        Assert.DoesNotContain("\r", text);
    }

    [Fact]
    public void Ends_with_exactly_one_line_feed()
    {
        var deck = DeckWith(mainDeck: [Card(72308, 4)], sideboard: [Card(70205, 2)]);

        var text = SnapshotFormat.Render(deck);

        Assert.EndsWith("2 70205\n", text);
        Assert.False(text.EndsWith("\n\n"), "The snapshot ends with a blank line.");
    }

    // --- Reading it back ------------------------------------------------------------------------

    [Fact]
    public void Parses_back_what_it_renders()
    {
        var deck = DeckWith(mainDeck: [Card(72308, 4), Card(86856, 1)], sideboard: [Card(70205, 2)]);

        var parsed = SnapshotFormat.Parse(AnyId, SnapshotFormat.Render(deck));

        Assert.Equal(deck.DeckId, parsed.DeckId);
        Assert.Equal(deck.Name, parsed.Name);
        Assert.Equal(deck.Format, parsed.Format);
        Assert.Equal(deck.MainDeck, parsed.MainDeck);
        Assert.Equal(deck.Sideboard, parsed.Sideboard);
    }

    [Fact]
    public void Parses_an_unknown_format_as_none()
    {
        var text = Lines("Name: Jeskai Stella-Copy", "Format: unknown", "", "Deck", "", "Sideboard");

        var parsed = SnapshotFormat.Parse(AnyId, text);

        Assert.Null(parsed.Format);
    }

    [Fact]
    public void Parses_a_name_with_a_colon()
    {
        var text = Lines("Name: Plan B: Reanimator", "Format: Timeless", "", "Deck", "", "Sideboard");

        var parsed = SnapshotFormat.Parse(AnyId, text);

        Assert.Equal("Plan B: Reanimator", parsed.Name);
    }

    [Fact]
    public void Parses_a_name_exactly_as_written()
    {
        var deck = new Deck(AnyId, "  Mono Red ", "Standard", [], []);

        var parsed = SnapshotFormat.Parse(AnyId, SnapshotFormat.Render(deck));

        Assert.Equal("  Mono Red ", parsed.Name);
    }

    [Fact]
    public void Parses_a_deck_with_empty_sections()
    {
        var text = Lines("Name: Jeskai Stella-Copy", "Format: Timeless", "", "Deck", "", "Sideboard");

        var parsed = SnapshotFormat.Parse(AnyId, text);

        Assert.Empty(parsed.MainDeck);
        Assert.Empty(parsed.Sideboard);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Name: Jeskai Stella-Copy\n\nDeck\n\nSideboard\n")]
    [InlineData("Name: Jeskai Stella-Copy\nFormat: Timeless\n\nDeck\nfour 72308\n\nSideboard\n")]
    [InlineData("Name: Jeskai Stella-Copy\nFormat: Timeless\n\nDeck\n4 72308\n")]
    [InlineData("Name: Jeskai Stella-Copy\nFormat: Timeless\n\n\nDeck\n\nSideboard\n")]
    [InlineData("Name: Jeskai Stella-Copy\nFormat: Timeless\n4 72308\n\nDeck\n\nSideboard\n")]
    [InlineData("Name: Sideboard Tricks\nFormat: Timeless\n\nDeck\n4 72308\n")]
    [InlineData("Name: Jeskai Stella-Copy\nFormat: Timeless\n\nDeck\n4 72308 1\n\nSideboard\n")]
    [InlineData("Name: Jeskai Stella-Copy\nFormat: Brawl\n\nCommander\n\nDeck\n\nSideboard\n")]
    [InlineData("Name: Jeskai Stella-Copy\nFormat: HistoricBrawl\n\nCompanion\n1 71293\n\nCommander\n1 104982\n\nDeck\n\nSideboard\n")]
    [InlineData("Name: Jeskai Stella-Copy\nFormat: Brawl\n\nDeck\n\nCommander\n1 104982\n\nSideboard\n")]
    [InlineData("Name: Jeskai Stella-Copy\nFormat: Timeless")]
    [InlineData("Name: Jeskai Stella-Copy\nFormat: Timeless\n")]
    [InlineData("Name: Jeskai Stella-Copy\nFormat: Brawl\n\nCommander")]
    public void Rejects_text_it_did_not_render(string text)
    {
        Assert.Throws<FormatException>(() => SnapshotFormat.Parse(AnyId, text));
    }

    // --- Commander and companion ----------------------------------------------------------------

    /// <summary>
    /// Where Arena's export puts them. A deck without them gives the text it always gave: see
    /// <see cref="Writes_the_name_the_format_and_both_sections"/>.
    /// </summary>
    [Fact]
    public void Writes_the_commander_and_the_companion_before_the_deck()
    {
        var deck = DeckWith(mainDeck: [Card(70763, 99)], sideboard: [Card(71293, 1)], format: "HistoricBrawl") with
        {
            Commander = [Card(104982, 1)],
            Companion = [Card(71293, 1)],
        };

        var text = SnapshotFormat.Render(deck);

        Assert.Equal(
            Lines(
                "Name: Jeskai Stella-Copy",
                "Format: HistoricBrawl",
                "",
                "Commander",
                "1 104982",
                "",
                "Companion",
                "1 71293",
                "",
                "Deck",
                "99 70763",
                "",
                "Sideboard",
                "1 71293"),
            text);
    }

    [Fact]
    public void Writes_only_the_sections_that_have_cards()
    {
        var brawl = DeckWith(mainDeck: [Card(70763, 59)], format: "Brawl") with { Commander = [Card(104982, 1)] };

        var text = SnapshotFormat.Render(brawl);

        Assert.StartsWith(Lines("Name: Jeskai Stella-Copy", "Format: Brawl", "", "Commander", "1 104982", "", "Deck"), text);
        Assert.DoesNotContain("Companion", text);
    }

    [Fact]
    public void Parses_back_the_commander_and_the_companion()
    {
        var deck = DeckWith(mainDeck: [Card(70763, 99)], sideboard: [Card(71293, 1)], format: "HistoricBrawl") with
        {
            Commander = [Card(104982, 1)],
            Companion = [Card(71293, 1)],
        };

        var parsed = SnapshotFormat.Parse(AnyId, SnapshotFormat.Render(deck));

        Assert.Equal(deck.Commander, parsed.Commander);
        Assert.Equal(deck.Companion, parsed.Companion);
        Assert.Equal(deck.MainDeck, parsed.MainDeck);
        Assert.Equal(deck.Sideboard, parsed.Sideboard);
    }

    [Fact]
    public void Parses_a_companion_without_a_commander()
    {
        var text = Lines("Name: Lurrus Tempo", "Format: Timeless", "", "Companion", "1 71293", "", "Deck", "", "Sideboard", "1 71293");

        var parsed = SnapshotFormat.Parse(AnyId, text);

        Assert.Empty(parsed.Commander);
        Assert.Equal([Card(71293, 1)], parsed.Companion);
    }

    /// <summary>Every snapshot written before these sections existed looks like this.</summary>
    [Fact]
    public void Parses_a_snapshot_without_them_as_having_none()
    {
        var text = Lines("Name: Jeskai Stella-Copy", "Format: Timeless", "", "Deck", "4 72308", "", "Sideboard");

        var parsed = SnapshotFormat.Parse(AnyId, text);

        Assert.Empty(parsed.Commander);
        Assert.Empty(parsed.Companion);
    }
}
