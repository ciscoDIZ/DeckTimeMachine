using System.Net;
using MagicDiff.Cards.SeventeenLands;

namespace MagicDiff.Tests;

/// <summary>
/// 17Lands is replaced by a handler that answers its card list with the real lines of the fixture.
/// The list only completes Scryfall's, so nothing that goes wrong with it is a failure.
/// </summary>
public class SeventeenLandsDownloaderTests
{
    private static readonly Uri CardListUri =
        new("https://data.17landscapes.com/analysis_data/cards/cards.csv");

    private static string SamplePath => Path.Combine("Fixtures", "17lands-cards-sample.csv");

    private sealed class FakeSeventeenLands(HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var answer = request.RequestUri == CardListUri
                ? new HttpResponseMessage(status) { Content = new StreamContent(File.OpenRead(SamplePath)) }
                : new HttpResponseMessage(HttpStatusCode.NotFound);
            return Task.FromResult(answer);
        }
    }

    /// <summary>Never answers, so the only way out is the client's timeout.</summary>
    private sealed class SilentSeventeenLands : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task Reads_the_cards_of_the_list()
    {
        var http = new HttpClient(new FakeSeventeenLands());
        var sameLinesReadFromDisk = SeventeenLandsReader.Read(File.ReadLines(SamplePath)).ToList();

        var printings = await SeventeenLandsDownloader.DownloadAsync(http);

        Assert.Equal(sameLinesReadFromDisk, printings);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Has_no_cards_when_the_list_cannot_be_downloaded(HttpStatusCode status)
    {
        var http = new HttpClient(new FakeSeventeenLands(status));

    var printings = await SeventeenLandsDownloader.DownloadAsync(http);

        Assert.Empty(printings);
    }

    [Fact]
    public async Task Has_no_cards_when_the_list_does_not_arrive_in_time()
    {
        var timingOut = new HttpClient(new SilentSeventeenLands()) { Timeout = TimeSpan.FromMilliseconds(50) };

        var printings = await SeventeenLandsDownloader.DownloadAsync(timingOut);

        Assert.Empty(printings);
    }

    [Fact]
    public async Task Lets_a_cancellation_through()
    {
        var http = new HttpClient(new FakeSeventeenLands());
        var cancelled = new CancellationToken(canceled: true);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => SeventeenLandsDownloader.DownloadAsync(http, cancelled));
    }
}
