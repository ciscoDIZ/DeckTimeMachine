using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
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
    /// with 404. Every request is kept, to check what was sent.
    /// </summary>
    private sealed class FakeScryfall(
        HttpStatusCode listingStatus = HttpStatusCode.OK,
        HttpStatusCode fileStatus = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            if (request.RequestUri == ListingUri)
            {
                return Task.FromResult(Answer(listingStatus,
                    File.ReadAllBytes(Path.Combine("Fixtures", "scryfall-bulk-data-default-cards.json")),
                    "application/json"));
            }
            if (request.RequestUri == FileUri)
            {
                return Task.FromResult(Answer(fileStatus, Gzipped(SamplePath), "application/gzip"));
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private static HttpResponseMessage Answer(HttpStatusCode status, byte[] body, string mediaType)
        {
            if (status != HttpStatusCode.OK) return new HttpResponseMessage(status);
            var content = new ByteArrayContent(body);
            content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
            return new HttpResponseMessage(status) { Content = content };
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

        await Assert.ThrowsAsync<HttpRequestException>(
            () => ScryfallBulkDownloader.DownloadAsync(new HttpClient(rateLimited)));
    }

    [Fact]
    public async Task Fails_when_the_file_cannot_be_downloaded()
    {
        var fileGone = new FakeScryfall(fileStatus: HttpStatusCode.NotFound);

        await Assert.ThrowsAsync<HttpRequestException>(
            () => ScryfallBulkDownloader.DownloadAsync(new HttpClient(fileGone)));
    }
}
