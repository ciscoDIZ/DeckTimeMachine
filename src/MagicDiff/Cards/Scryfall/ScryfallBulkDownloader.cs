using System.IO.Compression;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MagicDiff.Cards.Scryfall;

/// <summary>
/// Downloads Scryfall's <c>default_cards</c> bulk file and builds the card index from it, without
/// keeping the file. See docs/player-log.md, under "Building the index".
/// </summary>
public static class ScryfallBulkDownloader
{
    private const string ScryfallBulkDataUrl = "https://api.scryfall.com/bulk-data/default_cards";

    public static async Task<IReadOnlyDictionary<int, CardPrinting>> DownloadAsync(
        HttpClient http, CancellationToken cancellationToken = default)
    {
        using var request = BuildRequest();
        string fileUri;
        try
        {
            using var listingResponse = await http.SendAsync(request, cancellationToken);
            listingResponse.EnsureSuccessStatusCode();
            var listing = await listingResponse
                .Content
                .ReadFromJsonAsync<JsonNode>(cancellationToken: cancellationToken);
            fileUri = listing!["jsonl_download_uri"]!.GetValue<string>();
        }
        catch (Exception e) when (IsScryfallsFault(e))
        {
            throw new ScryfallDownloadException(e.Message, e);
        }

        try
        {
            using var bulkResponse = await http
                .GetAsync(fileUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            bulkResponse.EnsureSuccessStatusCode();

            await using var buffer = await bulkResponse.Content.ReadAsStreamAsync(cancellationToken: cancellationToken);
            await using var gzStream = new GZipStream(buffer, CompressionMode.Decompress);
            using var streamReader = new StreamReader(gzStream);
            var lines = Lines(streamReader);
            return CardIndex.Build(ScryfallBulkReader.Read(lines));
        }
        catch (Exception e) when (e is HttpIOException or HttpRequestException or InvalidDataException)
        {
            throw new ScryfallDownloadException(e.Message, e);
        }

        HttpRequestMessage BuildRequest()
        {
            var httpRequestMessage = new HttpRequestMessage(HttpMethod.Get, ScryfallBulkDataUrl);
            httpRequestMessage.Headers.UserAgent.Add(new ProductInfoHeaderValue("DeckTimeMachine", "0.1"));
            httpRequestMessage.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            return httpRequestMessage;
        }

        IEnumerable<string> Lines(StreamReader reader)
        {
            while (reader.ReadLine() is { } line)
            {
                yield return line;
            }
        }

        bool IsScryfallsFault(Exception e) => e switch
        {
            HttpRequestException or HttpIOException or InvalidDataException or JsonException
                or NullReferenceException => true,
            TaskCanceledException => !cancellationToken.IsCancellationRequested,
            _ => false
        };
    }
}