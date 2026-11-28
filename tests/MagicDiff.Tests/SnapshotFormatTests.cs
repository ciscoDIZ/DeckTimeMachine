using MagicDiff.Model;
using MagicDiff.Snapshots;

namespace MagicDiff.Tests;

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
            SnapshotFormat.Render(deck));
    }

    [Fact]
    public void Writes_an_unknown_format_rather_than_leaving_the_line_out()
    {
        // The same cards can be legal in Timeless and not in Historic. A snapshot with no format
        // line would read as a deck where the format does not matter; "unknown" says something
        // is missing.
        var text = SnapshotFormat.Render(DeckWith(format: null));

        Assert.Contains("\nFormat: unknown\n", text);
    }

    [Fact]
    public void Writes_an_empty_sideboard_as_a_header_with_no_cards()
    {
        var text = SnapshotFormat.Render(DeckWith(mainDeck: [Card(72308, 4)]));

        Assert.EndsWith(Lines("", "Sideboard"), text);
    }

    [Fact]
    public void Writes_both_headers_for_a_deck_with_no_cards_at_all()
    {
        // A deck just created in Arena is saved before it holds a card.
        Assert.Equal(
            Lines(
                "Name: Jeskai Stella-Copy",
                "Format: Timeless",
                "",
                "Deck",
                "",
                "Sideboard"),
            SnapshotFormat.Render(DeckWith()));
    }

    // --- Order and determinism ------------------------------------------------------------------

    [Fact]
    public void Sorts_cards_by_id_as_numbers_not_as_text()
    {
        // As text, "100" < "86856" < "9". Sorting the formatted lines instead of the ids would pass
        // with ids of equal length and fail on the first deck that mixes them.
        var deck = DeckWith(mainDeck: [Card(86856, 1), Card(9, 1), Card(100, 1)]);

        Assert.Contains(Lines("Deck", "1 9", "1 100", "1 86856"), SnapshotFormat.Render(deck));
    }

    [Fact]
    public void The_same_deck_in_a_different_order_gives_the_same_bytes()
    {
        // Arena does not promise any order in a save. If the order leaked into the file, saving an
        // unchanged deck would make a commit.
        var one = DeckWith(mainDeck: [Card(72308, 4), Card(86856, 1)], sideboard: [Card(70205, 2), Card(68653, 1)]);
        var other = DeckWith(mainDeck: [Card(86856, 1), Card(72308, 4)], sideboard: [Card(68653, 1), Card(70205, 2)]);

        Assert.Equal(SnapshotFormat.Render(one), SnapshotFormat.Render(other));
    }

    [Fact]
    public void Merges_a_repeated_card_into_one_line()
    {
        // Unverified whether Arena ever sends this. If it does, "2 X" twice instead of "4 X"
        // would make a diff describing no real change.
        var deck = DeckWith(mainDeck: [Card(72308, 2), Card(86856, 1), Card(72308, 2)]);

        Assert.Contains(Lines("Deck", "4 72308", "1 86856"), SnapshotFormat.Render(deck));
    }

    [Fact]
    public void Keeps_a_card_that_is_in_both_the_deck_and_the_sideboard_in_both()
    {
        // Merging is per section. Two copies main and one in the sideboard is a real build, not a
        // repeated entry.
        var deck = DeckWith(mainDeck: [Card(72308, 2)], sideboard: [Card(72308, 1)]);

        var text = SnapshotFormat.Render(deck);

        Assert.Contains(Lines("Deck", "2 72308", ""), text);
        Assert.EndsWith(Lines("Sideboard", "1 72308"), text);
    }

    // --- Exact bytes ----------------------------------------------------------------------------

    [Fact]
    public void Uses_only_line_feeds_whatever_the_platform()
    {
        // Environment.NewLine is "\r\n" on Windows: the same deck would give a different file
        // depending on where it was saved, and every line would show as changed.
        var text = SnapshotFormat.Render(DeckWith(mainDeck: [Card(72308, 4)], sideboard: [Card(70205, 2)]));

        Assert.DoesNotContain("\r", text);
    }

    [Fact]
    public void Ends_with_exactly_one_line_feed()
    {
        // A missing final newline makes git report "\ No newline at end of file" and turns the last
        // line into a change whenever a card is added after it.
        var text = SnapshotFormat.Render(DeckWith(mainDeck: [Card(72308, 4)], sideboard: [Card(70205, 2)]));

        Assert.EndsWith("2 70205\n", text);
        Assert.False(text.EndsWith("\n\n"), "The snapshot ends with a blank line.");
    }
}
