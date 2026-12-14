using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using MagicDiff.Cards;
using MagicDiff.Cards.Scryfall;

namespace MagicDiff.Tests;

/// <summary>
/// Scryfall is replaced by a handler that answers the two real requests with real bytes: the
/// <c>default_cards</c> entry of the bulk listing, and the twelve-line sample gzipped as the real
/// file is. See docs/player-log.md, under "Building the index" and "Terms of use".
/// </summary>
public class ScryfallBulkDownloaderTests
{
    private static readonly Uri ListingUri = new("https://api.scryfall.com/bulk-data/default_cards");

    /// <summary>The <c>jsonl_download_uri</c> the listing fixture points to.</summary>
    private static readonly Uri FileUri =
        new("https://data.scryfall.io/default-cards/default-cards-20261210100701.jsonl.gz");

    private static string SamplePath => Path.Combine("Fixtures", "scryfall-default-cards-sample.jsonl");

    private static byte[] Gzipped(string path)
    {
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionLevel.Fastest))
        using (var file = File.OpenRead(path))
        {
            file.CopyTo(gzip);
        }
        return buffer.ToArray();
    }

    private static List<KeyValuePair<int, CardPrinting>> ById(IReadOnlyDictionary<int, CardPrinting> cards) =>
        cards.OrderBy(card => card.Key).ToList();

    /// <summary>
    /// Answers the listing and the file it points to, each with the status given, and anything else
    /// with 404. Every request is kept, to check what was sent. The bodies default to the real
    /// fixtures; a test that needs a broken one passes its own.
    /// </summary>
    private sealed class FakeScryfall(
        HttpStatusCode listingStatus = HttpStatusCode.OK,
        HttpStatusCode fileStatus = HttpStatusCode.OK,
        byte[]? listingBody = null,
        Stream? fileBody = null) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            if (request.RequestUri == ListingUri)
            {
                var listing = listingBody
                    ?? File.ReadAllBytes(Path.Combine("Fixtures", "scryfall-bulk-data-default-cards.json"));
                return Task.FromResult(Answer(listingStatus, new MemoryStream(listing), "application/json"));
            }
            if (request.RequestUri == FileUri)
            {
                var file = fileBody ?? new MemoryStream(Gzipped(SamplePath));
                return Task.FromResult(Answer(fileStatus, file, "application/gzip"));
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private static HttpResponseMessage Answer(HttpStatusCode status, Stream body, string mediaType)
        {
            if (status != HttpStatusCode.OK) return new HttpResponseMessage(status);
            var content = new StreamContent(body);
            content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
            return new HttpResponseMessage(status) { Content = content };
        }
    }

    /// <summary>Sends the bytes it holds, then fails as a connection that drops does.</summary>
    private sealed class DroppingStream(byte[] sentBeforeTheDrop) : MemoryStream(sentBeforeTheDrop)
    {
        public override int Read(byte[] buffer, int offset, int count) =>
            Position < Length ? base.Read(buffer, offset, count) : throw Dropped();

        public override int Read(Span<byte> buffer) =>
            Position < Length ? base.Read(buffer) : throw Dropped();

        private static HttpIOException Dropped() => new(HttpRequestError.ResponseEnded);
    }

    /// <summary>Never answers, so the only way out is the client's timeout.</summary>
    private sealed class SilentScryfall : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new UnreachableException();
        }
    }

    /// <summary>Answers the listing as Scryfall does, then never answers for the file.</summary>
    private sealed class SilentFile() : DelegatingHandler(new FakeScryfall())
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri != FileUri) return await base.SendAsync(request, cancellationToken);
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new UnreachableException();
        }
    }

    // --- What comes back ------------------------------------------------------------------------

    [Fact]
    public async Task Builds_the_index_from_the_file_the_listing_points_to()
    {
        var scryfall = new FakeScryfall();
        var sameLinesReadFromDisk = CardIndex.Build(ScryfallBulkReader.Read(File.ReadLines(SamplePath)));

        var cards = await ScryfallBulkDownloader.DownloadAsync(new HttpClient(scryfall));

        Assert.Equal(ById(sameLinesReadFromDisk), ById(cards));
    }

    // --- What it sends --------------------------------------------------------------------------

    [Fact]
    public async Task Names_itself_to_the_api_with_its_version()
    {
        var scryfall = new FakeScryfall();

        await ScryfallBulkDownloader.DownloadAsync(new HttpClient(scryfall));

        var product = Assert.Single(scryfall.Requests, request => request.RequestUri == ListingUri)
            .Headers.UserAgent.First().Product;
        Assert.Equal("DeckTimeMachine", product?.Name);
        Assert.False(string.IsNullOrEmpty(product?.Version));
    }

    [Fact]
    public async Task Says_what_it_accepts_from_the_api()
    {
        var scryfall = new FakeScryfall();

        await ScryfallBulkDownloader.DownloadAsync(new HttpClient(scryfall));

        var listing = Assert.Single(scryfall.Requests, request => request.RequestUri == ListingUri);
        Assert.NotEmpty(listing.Headers.Accept);
    }

    // --- When Scryfall says no ------------------------------------------------------------------

    [Fact]
    public async Task Fails_when_the_api_asks_it_to_slow_down()
    {
        var rateLimited = new FakeScryfall(listingStatus: HttpStatusCode.TooManyRequests);

        var failure = await Assert.ThrowsAsync<ScryfallDownloadException>(
            () => ScryfallBulkDownloader.DownloadAsync(new HttpClient(rateLimited)));

        Assert.IsType<HttpRequestException>(failure.InnerException);
    }

    [Fact]
    public async Task Fails_when_the_file_cannot_be_downloaded()
    {
        var fileGone = new FakeScryfall(fileStatus: HttpStatusCode.NotFound);

        var failure = await Assert.ThrowsAsync<ScryfallDownloadException>(
            () => ScryfallBulkDownloader.DownloadAsync(new HttpClient(fileGone)));

        Assert.IsType<HttpRequestException>(failure.InnerException);
    }

    [Fact]
    public async Task Fails_when_the_api_does_not_answer_in_time()
    {
        var timingOut = new HttpClient(new SilentScryfall()) { Timeout = TimeSpan.FromMilliseconds(50) };

        var failure = await Assert.ThrowsAsync<ScryfallDownloadException>(
            () => ScryfallBulkDownloader.DownloadAsync(timingOut));

        Assert.IsType<TaskCanceledException>(failure.InnerException);
    }

    [Fact]
    public async Task Fails_when_the_file_does_not_arrive_in_time()
    {
        var timingOut = new HttpClient(new SilentFile()) { Timeout = TimeSpan.FromMilliseconds(50) };

        var failure = await Assert.ThrowsAsync<ScryfallDownloadException>(
            () => ScryfallBulkDownloader.DownloadAsync(timingOut));

        Assert.IsType<TaskCanceledException>(failure.InnerException);
    }

    // --- When what Scryfall sends is broken -----------------------------------------------------

    [Fact]
    public async Task Fails_when_the_connection_drops_halfway_through_the_file()
    {
        var gzipped = Gzipped(SamplePath);
        var dropping = new FakeScryfall(fileBody: new DroppingStream(gzipped[..(gzipped.Length / 2)]));

        var failure = await Assert.ThrowsAsync<ScryfallDownloadException>(
            () => ScryfallBulkDownloader.DownloadAsync(new HttpClient(dropping)));

        Assert.IsType<HttpIOException>(failure.InnerException);
    }

    [Fact]
    public async Task Fails_when_the_file_is_not_gzip()
    {
        var notGzipped = new FakeScryfall(fileBody: File.OpenRead(SamplePath));

        var failure = await Assert.ThrowsAsync<ScryfallDownloadException>(
            () => ScryfallBulkDownloader.DownloadAsync(new HttpClient(notGzipped)));

        Assert.IsType<InvalidDataException>(failure.InnerException);
    }

    [Fact]
    public async Task Fails_when_the_listing_is_not_json()
    {
        var errorPage = new FakeScryfall(listingBody: "<html>Scryfall is down</html>"u8.ToArray());

        var failure = await Assert.ThrowsAsync<ScryfallDownloadException>(
            () => ScryfallBulkDownloader.DownloadAsync(new HttpClient(errorPage)));

        Assert.IsAssignableFrom<JsonException>(failure.InnerException);
    }

    [Fact]
    public async Task Fails_when_the_listing_no_longer_names_the_file()
    {
        var renamed = new FakeScryfall(listingBody: """{ "object": "bulk_data", "download_uri": "x" }"""u8.ToArray());

        await Assert.ThrowsAsync<ScryfallDownloadException>(
            () => ScryfallBulkDownloader.DownloadAsync(new HttpClient(renamed)));
    }

    // --- What is not Scryfall's fault -----------------------------------------------------------

    [Fact]
    public async Task Lets_a_cancellation_through()
    {
        var cancelled = new CancellationToken(canceled: true);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ScryfallBulkDownloader.DownloadAsync(new HttpClient(new FakeScryfall()), cancelled));
    }
}
