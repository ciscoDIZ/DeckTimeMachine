using MagicDiff.Cards;
using MagicDiff.Cards.Scryfall;

namespace MagicDiff.Tests;

/// <summary>
/// Each test gets a fresh directory, and the index saved is the one built from the twelve real
/// lines of the Scryfall fixture. See docs/player-log.md, under "Building the index".
/// </summary>
public sealed class CardIndexFileTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "dtm-tests", Guid.NewGuid().ToString("N"));

    /// <summary>A file in a directory that does not exist yet, as on a first run.</summary>
    private string IndexPath => Path.Combine(_root, "DeckTimeMachine", "card-index.json");

    private static readonly DateTimeOffset DownloadedAt =
        new(2026, 12, 4, 13, 29, 14, TimeSpan.FromHours(1));

    private static IReadOnlyDictionary<int, CardPrinting> FixtureCards() =>
        CardIndex.Build(ScryfallBulkReader.Read(
            File.ReadLines(Path.Combine("Fixtures", "scryfall-default-cards-sample.jsonl"))));

    /// <summary>
    /// The entries in id order, so two indexes compare by what they hold, whatever dictionary type
    /// each one is.
    /// </summary>
    private static List<KeyValuePair<int, CardPrinting>> ById(IReadOnlyDictionary<int, CardPrinting> cards) =>
        cards.OrderBy(card => card.Key).ToList();

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    // --- What comes back ------------------------------------------------------------------------

    [Fact]
    public void Loads_every_card_it_saved()
    {
        var eightCards = FixtureCards();
        CardIndexFile.Save(IndexPath, new StoredCardIndex(eightCards, DownloadedAt));

        var loaded = CardIndexFile.Load(IndexPath);

        Assert.Equal(ById(eightCards), ById(loaded!.Cards));
    }

    [Fact]
    public void Loads_a_card_without_a_collector_number()
    {
        var chromeMox = new CardPrinting(95114, "Chrome Mox", "spg", null);
        var cards = new Dictionary<int, CardPrinting> { [95114] = chromeMox };
        CardIndexFile.Save(IndexPath, new StoredCardIndex(cards, DownloadedAt));

        var loaded = CardIndexFile.Load(IndexPath);

        Assert.Equal(chromeMox, loaded!.Cards[95114]);
    }

    [Fact]
    public void Loads_the_time_of_the_download_with_its_offset()
    {
        var oneHourAheadOfUtc = DownloadedAt;
        CardIndexFile.Save(IndexPath, new StoredCardIndex(FixtureCards(), oneHourAheadOfUtc));

        var loaded = CardIndexFile.Load(IndexPath);

        Assert.Equal(oneHourAheadOfUtc, loaded!.DownloadedAt);
        Assert.Equal(TimeSpan.FromHours(1), loaded.DownloadedAt.Offset);
    }

    [Fact]
    public void Loads_an_empty_index_as_empty()
    {
        var noCards = new Dictionary<int, CardPrinting>();
        CardIndexFile.Save(IndexPath, new StoredCardIndex(noCards, DownloadedAt));

        var loaded = CardIndexFile.Load(IndexPath);

        Assert.Empty(loaded!.Cards);
    }

    // --- The file -------------------------------------------------------------------------------

    [Fact]
    public void Creates_the_folder_on_a_first_run()
    {
        var firstRun = new StoredCardIndex(FixtureCards(), DownloadedAt);

        CardIndexFile.Save(IndexPath, firstRun);

        Assert.True(File.Exists(IndexPath));
    }

    [Fact]
    public void Replaces_the_index_it_saved_before()
    {
        CardIndexFile.Save(IndexPath, new StoredCardIndex(FixtureCards(), DownloadedAt));
        var reanimate = new CardPrinting(104871, "Reanimate", "mar", "20");
        var aDayLater = new StoredCardIndex(new Dictionary<int, CardPrinting> { [104871] = reanimate },
            DownloadedAt.AddDays(1));
        CardIndexFile.Save(IndexPath, aDayLater);

        var loaded = CardIndexFile.Load(IndexPath);

        Assert.Equal([new KeyValuePair<int, CardPrinting>(104871, reanimate)], ById(loaded!.Cards));
        Assert.Equal(DownloadedAt.AddDays(1), loaded.DownloadedAt);
    }

    // --- No index -------------------------------------------------------------------------------

    [Fact]
    public void Loads_nothing_when_there_is_no_file()
    {
        var neverSaved = IndexPath;

        var loaded = CardIndexFile.Load(neverSaved);

        Assert.Null(loaded);
    }

    [Fact]
    public void Loads_nothing_from_a_file_it_cannot_read()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(IndexPath)!);
        File.WriteAllText(IndexPath, "{ \"cards\": [ { \"arena_id\": 1049");

        var loaded = CardIndexFile.Load(IndexPath);

        Assert.Null(loaded);
    }
}
