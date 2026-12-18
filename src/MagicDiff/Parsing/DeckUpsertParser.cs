using System.Globalization;
using System.Text.Json;
using MagicDiff.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MagicDiff.Parsing;

public class DeckUpsertParser
{
    private const string AllowedEndpoint = "DeckUpsertDeckV3";
    public static IEnumerable<DeckSave> Parse(IEnumerable<string> lines, ILogger? logger = null)
    {
        logger ??= NullLogger.Instance;
        var decks = new List<DeckSave>();
        foreach (var line in lines)
        {
            if (line.Contains("==>"))
            {
                try
                {
                    var split = line.Split(" ", 3);
                    if (split.Length < 3) continue;
                    
                    var endpoint = split[1];
                    var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                    var envelope = JsonSerializer.Deserialize<Envelope>(
                        split.Last(),
                        options
                    );
                    var result = JsonSerializer
                        .Deserialize<ParseDeckResult>(
                            envelope?.Request ?? string.Empty, options
                        );
                    if (result is { Summary:  { DeckId: not null, Name: not null } })
                    {
                        if (AllowedEndpoint.Equals(endpoint) && result.Deck is { MainDeck: not null })
                        {

                            var inputDate = result
                                .Summary
                                .Attributes?
                                .FirstOrDefault(a => a.Name == "LastUpdated")?
                                .Value;
                            inputDate = inputDate?.Trim('"');

                            var format = new[] { "yyyy-MM-ddTHH:mm:ss.FFFFFFF'Z'", "yyyy-MM-ddTHH:mm:ss.FFFFFFFzzz" };
                            var parseResult = DateTimeOffset.TryParseExact(
                                inputDate, 
                                format, 
                                CultureInfo.InvariantCulture, 
                                DateTimeStyles.AssumeUniversal, 
                                out DateTimeOffset lastUpdated
                            );
                            
                            decks.Add(new DeckSave(
                                ActionType: result.ActionType ?? string.Empty,
                                LastUpdated: parseResult ? lastUpdated : null,
                                Deck: new Model.Deck(
                                    DeckId: result.Summary.DeckId.Value,
                                    Name: result.Summary.Name,
                                    Format: result
                                        .Summary
                                        .Attributes?
                                        .FirstOrDefault(a => a.Name == "Format")?
                                        .Value,
                                    MainDeck: result.Deck.MainDeck,
                                    Sideboard: result.Deck.Sideboard ?? new List<DeckCard>()))
                            );
                        }
                    }
                }
                catch (JsonException e)
                {
                    logger.LogError(e, "Skipped a malformed log entry: {Reason}", e.Message);
                }
            }
        }
        return  decks;
    }
}

public record DeckSave(string ActionType, Model.Deck Deck, DateTimeOffset? LastUpdated = null);

internal record Envelope(string? Request)
{
    public string? Request  { get; } = Request;
}

internal record ParseDeckResult(
    
    string? ActionType,
    DeckUpsertSummary? Summary,
    Deck? Deck
);

internal record Deck(IReadOnlyList<DeckCard> MainDeck, IReadOnlyList<DeckCard> Sideboard)
{
  
    public IReadOnlyList<DeckCard>? MainDeck { get; } = MainDeck;
    public IReadOnlyList<DeckCard>? Sideboard { get; } = Sideboard;
}

internal record Attribute(string Name, string Value);
internal record DeckUpsertSummary(
    IReadOnlyList<Attribute>?  Attributes,
    Guid? DeckId,
    string Name)
{
    public IReadOnlyList<Attribute>? Attributes { get; } = Attributes;
    public Guid? DeckId { get; } = DeckId;
    public string? Name { get; } = Name;
}