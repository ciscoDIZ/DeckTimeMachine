namespace MagicDiff.Cards.SeventeenLands;

/// <summary>
/// Downloads 17Lands' card list. It only completes Scryfall's, so when it cannot be had there are
/// no printings, and no failure.
/// </summary>
public static class SeventeenLandsDownloader
{
    private const string SeventeenLandsCsvUrl = "https://data.17landscapes.com/analysis_data/cards/cards.csv";
    public async static Task<IReadOnlyList<CardPrinting>> DownloadAsync(
        HttpClient http, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await http.GetAsync(SeventeenLandsCsvUrl, cancellationToken);
            response.EnsureSuccessStatusCode();
            var csv = await response.Content.ReadAsStringAsync(cancellationToken);
            return SeventeenLandsReader.Read(csv.Split('\n'));
        }
        catch (Exception e) when(IsSeventeenLandsFault(e))
        {
            return [];
        }
        
        
        bool IsSeventeenLandsFault(Exception e) => e switch
        {
            HttpRequestException or HttpIOException => true,
            TaskCanceledException => !cancellationToken.IsCancellationRequested,
            _ => false
        };
    }
}
