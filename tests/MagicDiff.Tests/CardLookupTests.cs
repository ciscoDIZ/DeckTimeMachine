using MagicDiff.Cards;
using MagicDiff.Cards.Scryfall;

namespace MagicDiff.Tests;

/// <summary>
/// Each test gets a fresh directory. The download is a lambda that counts its calls, so no test
/// touches the network, and the clock is stopped at <see cref="Now"/>. See docs/player-log.md,
/// under "When to refresh it".
/// </summary>
public sealed class CardLookupTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "dtm-tests", Guid.NewGuid().ToString("N"));

    private string IndexPath => Path.Combine(_root, "DeckTimeMachine", "card-index.json");

    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 30, 0, TimeSpan.Zero);

    private static readonly CardPrinting Reanimate = new(104871, "Reanimate", "mar", "20");
    private static readonly CardPrinting Thoughtseize = new(73905, "Thoughtseize", "akr", "127");

    /// <summary>A card from a set released after the saved index was downloaded.</summary>
    private static readonly CardPrinting Troll = new(84803, "Troll of Khazad-dûm", "ltr", "111");

    private int _downloads;

    private sealed class StoppedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private CardLookup Lookup(Func<CancellationToken, Task<IReadOnlyDictionary<int, CardPrinting>>> download) =>
        new(IndexPath, download, new StoppedClock(Now));

    private static Dictionary<int, CardPrinting> Cards(params CardPrinting[] cards) =>
        cards.ToDictionary(card => card.ArenaId);

    private Func<CancellationToken, Task<IReadOnlyDictionary<int, CardPrinting>>> Downloading(
        params CardPrinting[] cards) =>
        _ =>
        {
            _downloads++;
            return Task.FromResult<IReadOnlyDictionary<int, CardPrinting>>(Cards(cards));
        };

    private Func<CancellationToken, Task<IReadOnlyDictionary<int, CardPrinting>>> Throwing(Exception exception) =>
        _ =>
        {
            _downloads++;
            throw exception;
        };

    private static ScryfallDownloadException ScryfallIsDown() =>
        new("Scryfall is down", new HttpRequestException());

    private void SaveIndex(DateTimeOffset downloadedAt, params CardPrinting[] cards) =>
        CardIndexFile.Save(IndexPath, new StoredCardIndex(Cards(cards), downloadedAt));

    private static List<KeyValuePair<int, CardPrinting>> ById(IReadOnlyDictionary<int, CardPrinting> cards) =>
        cards.OrderBy(card => card.Key).ToList();

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    // --- A first run ----------------------------------------------------------------------------

    [Fact]
    public async Task Downloads_the_index_on_a_first_run()
    {
        var lookup = Lookup(Downloading(Reanimate, Thoughtseize));

        var resolved = await lookup.ResolveAsync([Reanimate.ArenaId]);

        Assert.Equal(1, _downloads);
        Assert.Equal(ById(Cards(Reanimate)), ById(resolved));
    }

    [Fact]
    public async Task Saves_the_index_it_downloads_with_the_time_of_the_download()
    {
        var lookup = Lookup(Downloading(Reanimate, Thoughtseize));

        await lookup.ResolveAsync([Reanimate.ArenaId]);

        var saved = CardIndexFile.Load(IndexPath);
        Assert.Equal(ById(Cards(Reanimate, Thoughtseize)), ById(saved!.Cards));
        Assert.Equal(Now, saved.DownloadedAt);
    }

    // --- Every card known -----------------------------------------------------------------------

    [Fact]
    public async Task Makes_no_download_when_every_card_is_known()
    {
        SaveIndex(Now.AddDays(-30), Reanimate, Thoughtseize);
        var lookup = Lookup(Downloading(Reanimate, Thoughtseize, Troll));

        var resolved = await lookup.ResolveAsync([Reanimate.ArenaId, Thoughtseize.ArenaId]);

        Assert.Equal(0, _downloads);
        Assert.Equal(ById(Cards(Reanimate, Thoughtseize)), ById(resolved));
    }

    [Fact]
    public async Task Makes_no_download_when_asked_for_no_cards()
    {
        var lookup = Lookup(Downloading(Reanimate));

        var resolved = await lookup.ResolveAsync([]);

        Assert.Equal(0, _downloads);
        Assert.Empty(resolved);
    }

    [Fact]
    public async Task Loads_the_saved_index_once()
    {
        SaveIndex(Now.AddDays(-30), Reanimate);
        var lookup = Lookup(Downloading(Thoughtseize));
        await lookup.ResolveAsync([Reanimate.ArenaId]);
        File.Delete(IndexPath);

        var resolved = await lookup.ResolveAsync([Reanimate.ArenaId]);

        Assert.Equal(0, _downloads);
        Assert.Equal(ById(Cards(Reanimate)), ById(resolved));
    }

    [Fact]
    public async Task Resolves_a_card_asked_for_more_than_once()
    {
        SaveIndex(Now.AddDays(-30), Reanimate);
        var inTheMainDeckAndTheSideboard = new[] { Reanimate.ArenaId, Reanimate.ArenaId };
        var lookup = Lookup(Downloading(Reanimate));

        var resolved = await lookup.ResolveAsync(inTheMainDeckAndTheSideboard);

        Assert.Equal(ById(Cards(Reanimate)), ById(resolved));
    }

    // --- An unknown card ------------------------------------------------------------------------

    [Fact]
    public async Task Downloads_again_when_a_card_is_unknown()
    {
        SaveIndex(Now.AddDays(-30), Reanimate);
        var lookup = Lookup(Downloading(Reanimate, Troll));

        var resolved = await lookup.ResolveAsync([Reanimate.ArenaId, Troll.ArenaId]);

        Assert.Equal(1, _downloads);
        Assert.Equal(ById(Cards(Reanimate, Troll)), ById(resolved));
        Assert.Equal(ById(Cards(Reanimate, Troll)), ById(CardIndexFile.Load(IndexPath)!.Cards));
    }

    [Fact]
    public async Task Resolves_only_the_cards_asked_for_after_downloading_again()
    {
        SaveIndex(Now.AddDays(-30), Reanimate);
        var lookup = Lookup(Downloading(Reanimate, Thoughtseize, Troll));

        var resolved = await lookup.ResolveAsync([Reanimate.ArenaId, Troll.ArenaId]);

        Assert.Equal(ById(Cards(Reanimate, Troll)), ById(resolved));
    }

    [Fact]
    public async Task Does_not_download_again_within_a_day()
    {
        var twentyThreeHoursAgoInNewYork = Now.AddHours(-23).ToOffset(TimeSpan.FromHours(-5));
        SaveIndex(twentyThreeHoursAgoInNewYork, Reanimate);
        var lookup = Lookup(Downloading(Reanimate, Troll));

        var resolved = await lookup.ResolveAsync([Reanimate.ArenaId, Troll.ArenaId]);

        Assert.Equal(0, _downloads);
        Assert.Equal(ById(Cards(Reanimate)), ById(resolved));
    }

    [Fact]
    public async Task Resolves_only_the_cards_asked_for_within_a_day()
    {
        SaveIndex(Now.AddHours(-23), Reanimate, Thoughtseize);
        var lookup = Lookup(Downloading(Reanimate, Thoughtseize, Troll));

        var resolved = await lookup.ResolveAsync([Reanimate.ArenaId, Troll.ArenaId]);

        Assert.Equal(ById(Cards(Reanimate)), ById(resolved));
    }

    [Fact]
    public async Task Downloads_again_a_day_after_the_last_download()
    {
        SaveIndex(Now.AddDays(-1), Reanimate);
        var lookup = Lookup(Downloading(Reanimate, Troll));

        await lookup.ResolveAsync([Reanimate.ArenaId, Troll.ArenaId]);

        Assert.Equal(1, _downloads);
    }

    [Fact]
    public async Task Leaves_out_a_card_still_unknown_after_downloading()
    {
        SaveIndex(Now.AddDays(-30), Reanimate);
        var lookup = Lookup(Downloading(Reanimate));

        var resolved = await lookup.ResolveAsync([Reanimate.ArenaId, Troll.ArenaId]);

        Assert.Equal(1, _downloads);
        Assert.Equal(ById(Cards(Reanimate)), ById(resolved));
    }

    // --- A failed download ----------------------------------------------------------------------

    [Fact]
    public async Task Keeps_the_old_index_when_the_download_fails()
    {
        SaveIndex(Now.AddDays(-30), Reanimate);
        var savedBefore = File.ReadAllText(IndexPath);
        var lookup = Lookup(Throwing(ScryfallIsDown()));

        var resolved = await lookup.ResolveAsync([Reanimate.ArenaId, Troll.ArenaId]);

        Assert.Equal(ById(Cards(Reanimate)), ById(resolved));
        Assert.Equal(savedBefore, File.ReadAllText(IndexPath));
    }

    [Fact]
    public async Task Resolves_only_the_cards_asked_for_when_the_download_fails()
    {
        SaveIndex(Now.AddDays(-30), Reanimate, Thoughtseize);
        var lookup = Lookup(Throwing(ScryfallIsDown()));

        var resolved = await lookup.ResolveAsync([Reanimate.ArenaId, Troll.ArenaId]);

        Assert.Equal(ById(Cards(Reanimate)), ById(resolved));
    }

    [Fact]
    public async Task Resolves_nothing_when_there_is_no_index_and_the_download_fails()
    {
        var lookup = Lookup(Throwing(ScryfallIsDown()));

        var resolved = await lookup.ResolveAsync([Reanimate.ArenaId]);

        Assert.Empty(resolved);
    }

    [Fact]
    public async Task Tries_to_download_once_per_run()
    {
        var lookup = Lookup(Throwing(ScryfallIsDown()));
        await lookup.ResolveAsync([Reanimate.ArenaId]);

        await lookup.ResolveAsync([Thoughtseize.ArenaId]);

        Assert.Equal(1, _downloads);
    }

    [Fact]
    public async Task Tries_to_download_once_per_run_with_an_old_index()
    {
        SaveIndex(Now.AddDays(-30), Reanimate);
        var lookup = Lookup(Throwing(ScryfallIsDown()));
        await lookup.ResolveAsync([Troll.ArenaId]);

        await lookup.ResolveAsync([Troll.ArenaId]);

        Assert.Equal(1, _downloads);
    }

    // --- A download that cannot be saved --------------------------------------------------------

    [Fact]
    public async Task Uses_the_downloaded_index_when_it_cannot_be_saved()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.GetDirectoryName(IndexPath)!, "a file where the folder should be");
        var lookup = Lookup(Downloading(Reanimate, Thoughtseize));

        var resolved = await lookup.ResolveAsync([Reanimate.ArenaId]);

        Assert.Equal(ById(Cards(Reanimate)), ById(resolved));
    }

    // --- What is not Scryfall's fault -----------------------------------------------------------

    [Fact]
    public async Task Lets_a_cancellation_through()
    {
        var lookup = Lookup(Throwing(new OperationCanceledException()));

        var resolving = lookup.ResolveAsync([Reanimate.ArenaId]);

        await Assert.ThrowsAsync<OperationCanceledException>(() => resolving);
    }

    [Fact]
    public async Task Lets_any_other_failure_through()
    {
        var bug = new InvalidOperationException("a bug in the download");
        var lookup = Lookup(Throwing(bug));

        var resolving = lookup.ResolveAsync([Reanimate.ArenaId]);

        Assert.Same(bug, await Assert.ThrowsAsync<InvalidOperationException>(() => resolving));
    }

    [Fact]
    public async Task Lets_an_unwrapped_network_failure_through()
    {
        var unwrapped = new HttpIOException(HttpRequestError.ResponseEnded);
        var lookup = Lookup(Throwing(unwrapped));

        var resolving = lookup.ResolveAsync([Reanimate.ArenaId]);

        Assert.Same(unwrapped, await Assert.ThrowsAsync<HttpIOException>(() => resolving));
    }
}
