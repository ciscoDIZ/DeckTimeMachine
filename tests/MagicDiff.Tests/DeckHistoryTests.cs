using LibGit2Sharp;
using MagicDiff.Model;
using MagicDiff.Snapshots;

namespace MagicDiff.Tests;

/// <summary>
/// Each test writes a history with <see cref="SnapshotWriter"/> into a real repository in a fresh
/// directory, and reads it back with <see cref="DeckHistory"/>. See docs/architecture.md, under
/// "The repository: where it lives and how it is organised", for why commit dates do not follow the
/// history.
/// </summary>
public sealed class DeckHistoryTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "dtm-tests", Guid.NewGuid().ToString("N"));

    /// <summary>A directory inside the test root that does not exist until the first save.</summary>
    private string RepositoryPath => Path.Combine(_root, "decks");

    private DeckHistory History => new(RepositoryPath);

    private static readonly Guid RaphAndMike = Guid.Parse("de9da4ad-2f7c-428f-95e3-256cc4881930");
    private static readonly Guid Jeskai = Guid.Parse("b0c3a886-3994-429c-8c3f-d63d3d78fa3c");
    private static readonly Guid Boros = Guid.Parse("0f1e2d3c-4b5a-4968-8776-655443322110");

    private static readonly DateTimeOffset Monday = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Tuesday = Monday.AddDays(1);
    private static readonly DateTimeOffset Wednesday = Monday.AddDays(2);

    private int _saves;

    /// <summary>
    /// Commits a new version of a deck. Each call saves a different number of copies of one card,
    /// because the writer commits nothing when the deck has not changed.
    /// </summary>
    private void Save(
        Guid deckId, DateTimeOffset at, string name = "Any Deck", string? format = "Historic",
        string message = "+1 Siege Rhino")
    {
        _saves++;
        var deck = new Deck(deckId, name, format, [new DeckCard(72308, _saves)], []);
        new SnapshotWriter(RepositoryPath).Save(deck, message, at);
    }

    /// <summary>
    /// Git writes its object files read-only, and Windows refuses to delete a read-only file.
    /// </summary>
    public void Dispose()
    {
        if (!Directory.Exists(_root)) return;

        MakeEveryFileWritable();
        Directory.Delete(_root, recursive: true);

        void MakeEveryFileWritable()
        {
            foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
        }
    }

    // --- The decks ------------------------------------------------------------------------------

    [Fact]
    public void Lists_every_deck_in_the_history()
    {
        Save(RaphAndMike, Monday, "Raph & Mike Reanimator", "Historic");
        Save(Jeskai, Tuesday, "Jeskai Stella-Copy", format: null);

        var decks = History.Decks();

        Assert.Equal(2, decks.Count);
        Assert.Contains(new DeckSummary(RaphAndMike, "Raph & Mike Reanimator", "Historic", 1, Monday), decks);
        Assert.Contains(new DeckSummary(Jeskai, "Jeskai Stella-Copy", null, 1, Tuesday), decks);
    }

    /// <summary>
    /// The expected order is not that of the commits nor that of the ids, forwards or backwards, so
    /// only sorting by date gives it.
    /// </summary>
    [Fact]
    public void Lists_the_most_recently_saved_deck_first()
    {
        Save(RaphAndMike, Tuesday);
        Save(Jeskai, Wednesday);
        Save(Boros, Monday);

        var decks = History.Decks();

        Assert.Equal([Jeskai, RaphAndMike, Boros], decks.Select(deck => deck.DeckId));
    }

    [Fact]
    public void Counts_the_versions_of_each_deck()
    {
        Save(RaphAndMike, Monday);
        Save(Jeskai, Monday);
        Save(RaphAndMike, Tuesday);
        Save(RaphAndMike, Wednesday);

        var decks = History.Decks();

        Assert.Equal(3, decks.Single(deck => deck.DeckId == RaphAndMike).Versions);
        Assert.Equal(1, decks.Single(deck => deck.DeckId == Jeskai).Versions);
    }

    [Fact]
    public void Shows_the_name_a_deck_has_now()
    {
        Save(RaphAndMike, Monday, "Reanimator");
        Save(RaphAndMike, Tuesday, "Raph & Mike Reanimator");

        var decks = History.Decks();

        Assert.Equal("Raph & Mike Reanimator", Assert.Single(decks).Name);
    }

    [Fact]
    public void Has_no_decks_when_there_is_no_history()
    {
        var decks = History.Decks();

        Assert.Empty(decks);
        Assert.False(Directory.Exists(RepositoryPath));
    }

    // --- The versions of a deck -----------------------------------------------------------------

    [Fact]
    public void Lists_the_versions_of_a_deck_newest_first()
    {
        Save(RaphAndMike, Monday, message: "Created Raph & Mike Reanimator (60 + 15)");
        Save(RaphAndMike, Tuesday, message: "+1 Mana Drain");
        Save(RaphAndMike, Wednesday, message: "-1 Show and Tell");

        var versions = History.Versions(RaphAndMike);

        Assert.Equal(
            ["-1 Show and Tell", "+1 Mana Drain", "Created Raph & Mike Reanimator (60 + 15)"],
            versions.Select(version => version.Message));
    }

    [Fact]
    public void Numbers_the_versions_from_the_oldest()
    {
        Save(RaphAndMike, Monday);
        Save(RaphAndMike, Tuesday);
        Save(RaphAndMike, Wednesday);

        var versions = History.Versions(RaphAndMike);

        Assert.Equal([(3, Wednesday), (2, Tuesday), (1, Monday)],
            versions.Select(version => (version.Number, version.SavedAt)));
    }

    /// <summary>
    /// The history, newest commit first. Boros was saved on Monday but imported after Jeskai's
    /// Wednesday, so its commit is older than its parent, and sorting by date loses commits.
    /// <code>
    /// Wednesday  Raph &amp; Mike  +1 Mana Drain
    /// Monday     Boros
    /// Wednesday  Jeskai
    /// Tuesday    Raph &amp; Mike  Created
    /// </code>
    /// </summary>
    [Fact]
    public void Lists_every_version_when_dates_are_out_of_order()
    {
        Save(RaphAndMike, Tuesday, message: "Created");
        Save(Jeskai, Wednesday);
        Save(Boros, Monday);
        Save(RaphAndMike, Wednesday, message: "+1 Mana Drain");

        var versions = History.Versions(RaphAndMike);

        Assert.Equal(["+1 Mana Drain", "Created"], versions.Select(version => version.Message));
    }

    [Fact]
    public void Keeps_the_offset_Arena_wrote()
    {
        var summerTime = TimeSpan.FromHours(1);
        Save(RaphAndMike, new DateTimeOffset(2026, 10, 14, 20, 8, 44, summerTime));

        var version = Assert.Single(History.Versions(RaphAndMike));

        Assert.Equal(new DateTime(2026, 10, 14, 20, 8, 44), version.SavedAt.DateTime);
        Assert.Equal(summerTime, version.SavedAt.Offset);
    }

    [Fact]
    public void Lists_only_the_versions_of_that_deck()
    {
        Save(RaphAndMike, Monday, message: "Created Raph & Mike Reanimator (60 + 15)");
        Save(Jeskai, Tuesday, message: "Created Jeskai Stella-Copy (60 + 15)");

        var versions = History.Versions(RaphAndMike);

        Assert.Equal("Created Raph & Mike Reanimator (60 + 15)", Assert.Single(versions).Message);
    }

    [Fact]
    public void Has_no_versions_when_there_is_no_history()
    {
        var versions = History.Versions(RaphAndMike);

        Assert.Empty(versions);
        Assert.False(Directory.Exists(RepositoryPath));
    }

    /// <summary>The seven characters <c>git log --oneline</c> shows.</summary>
    [Fact]
    public void Identifies_a_version_by_its_short_sha()
    {
        Save(RaphAndMike, Monday);
        using var repository = new Repository(RepositoryPath);
        var committed = repository.Head.Tip.Sha;

        var versions = History.Versions(RaphAndMike);

        Assert.Equal(committed[..7], Assert.Single(versions).Sha);
    }

    /// <summary>A message over 72 characters carries every change in its body, below a first line that sums them up.</summary>
    [Fact]
    public void Shows_only_the_first_line_of_a_long_message()
    {
        Save(RaphAndMike, Monday, message: "2 changes: +1 Mana Drain, …\n\n+1 Mana Drain\n-1 Show and Tell");

        var versions = History.Versions(RaphAndMike);

        Assert.Equal("2 changes: +1 Mana Drain, …", Assert.Single(versions).Message);
    }

    // --- A deck in one version ------------------------------------------------------------------

    /// <summary>
    /// <code>
    /// 1  Reanimator              Historic  1 copy of 72308
    /// 2  Raph &amp; Mike Reanimator  Timeless  2 copies of 72308
    /// </code>
    /// </summary>
    [Fact]
    public void Reads_a_deck_as_it_was_in_a_version()
    {
        Save(RaphAndMike, Monday, "Reanimator", "Historic");
        Save(RaphAndMike, Tuesday, "Raph & Mike Reanimator", "Timeless");

        var deck = History.DeckAt(RaphAndMike, 1);

        Assert.NotNull(deck);
        Assert.Equal(RaphAndMike, deck.DeckId);
        Assert.Equal("Reanimator", deck.Name);
        Assert.Equal("Historic", deck.Format);
        Assert.Equal([new DeckCard(72308, 1)], deck.MainDeck);
        Assert.Empty(deck.Sideboard);
    }

    /// <summary>
    /// The same dates out of order as in <see cref="Lists_every_version_when_dates_are_out_of_order"/>.
    /// Each version's message repeats the name the deck had in it, so both must match.
    /// </summary>
    [Fact]
    public void Reads_the_version_the_list_shows_with_that_number()
    {
        Save(RaphAndMike, Tuesday, "First", message: "First");
        Save(Jeskai, Wednesday);
        Save(Boros, Monday);
        Save(RaphAndMike, Wednesday, "Second", message: "Second");

        var read = History.Versions(RaphAndMike)
            .Select(version => (version.Message, History.DeckAt(RaphAndMike, version.Number)?.Name));

        Assert.Equal([("Second", "Second"), ("First", "First")], read);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(3)]
    public void Has_no_deck_for_a_number_outside_the_history(int number)
    {
        Save(RaphAndMike, Monday);
        Save(RaphAndMike, Tuesday);

        var deck = History.DeckAt(RaphAndMike, number);

        Assert.Null(deck);
    }

    [Fact]
    public void Has_no_deck_when_the_history_does_not_have_it()
    {
        Save(Jeskai, Monday);

        var deck = History.DeckAt(RaphAndMike, 1);

        Assert.Null(deck);
    }

    [Fact]
    public void Has_no_deck_when_there_is_no_history()
    {
        var deck = History.DeckAt(RaphAndMike, 1);

        Assert.Null(deck);
        Assert.False(Directory.Exists(RepositoryPath));
    }

    // --- Finding a deck -------------------------------------------------------------------------

    [Theory]
    [InlineData("mike rean")]
    [InlineData("Mike Rean")]
    [InlineData("MIKE REAN")]
    public void Finds_a_deck_by_part_of_its_name_ignoring_case(string query)
    {
        Save(RaphAndMike, Monday, "Raph & Mike Reanimator");
        Save(Jeskai, Monday, "Jeskai Stella-Copy");

        var found = History.Find(query);

        Assert.Equal(RaphAndMike, Assert.Single(found).DeckId);
    }

    [Fact]
    public void Finds_every_deck_that_matches()
    {
        Save(RaphAndMike, Monday, "Raph & Mike Reanimator");
        Save(Jeskai, Tuesday, "Esper Agent Blink");
        Save(Boros, Wednesday, "Esper Agent Blink (3)");

        var found = History.Find("esper");

        Assert.Equal([Boros, Jeskai], found.Select(deck => deck.DeckId));
    }

    [Theory]
    [InlineData("de9da4ad")]
    [InlineData("DE9DA4AD")]
    public void Finds_a_deck_by_the_start_of_its_id(string query)
    {
        Save(RaphAndMike, Monday, "Raph & Mike Reanimator");
        Save(Jeskai, Monday, "Jeskai Stella-Copy");

        var found = History.Find(query);

        Assert.Equal(RaphAndMike, Assert.Single(found).DeckId);
    }

    /// <summary>
    /// A deck exported to Arena and imported back carries the original's short id in its name:
    /// <code>
    /// de9da4a  Raph &amp; Mike Reanimator
    /// b529d86  Raph &amp; Mike Reanimator [de9da4a.0a8424e]
    /// </code>
    /// </summary>
    [Theory]
    [InlineData("de9da4a")]
    [InlineData("DE9DA4A")]
    public void Find_prefers_an_id_to_a_name(string query)
    {
        var importedBack = Guid.Parse("b529d868-4be7-47e3-9cff-5d714bebad26");
        Save(RaphAndMike, Monday, "Raph & Mike Reanimator");
        Save(importedBack, Tuesday, "Raph & Mike Reanimator [de9da4a.0a8424e]");

        var found = History.Find(query);

        Assert.Equal(RaphAndMike, Assert.Single(found).DeckId);
    }

    /// <summary>
    /// Fewer than seven characters can start an id by chance, so they do not hide the names:
    /// <code>
    /// 5c1e7a9  Esper Agent Blink
    /// de9da4a  5 Colors Niv-Mizzet
    /// </code>
    /// </summary>
    [Fact]
    public void Find_does_not_prefer_an_id_when_the_query_is_short()
    {
        var idStartingWithFive = Guid.Parse("5c1e7a94-6d02-4b7f-9a35-08e4c2d1f6b3");
        Save(idStartingWithFive, Monday, "Esper Agent Blink");
        Save(RaphAndMike, Tuesday, "5 Colors Niv-Mizzet");

        var found = History.Find("5");

        Assert.Equal([RaphAndMike, idStartingWithFive], found.Select(deck => deck.DeckId));
    }
}
