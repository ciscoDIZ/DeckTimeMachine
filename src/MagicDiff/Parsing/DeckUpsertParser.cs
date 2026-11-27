using System.Text.Json;
using MagicDiff.Model;

namespace MagicDiff.Parsing;



public class DeckUpsertParser
{
    private const string AllowedEndpoint = "DeckUpsertDeckV3";
    public static IEnumerable<DeckSave> Parse(IEnumerable<string> lines)
    {
        var decks = new List<DeckSave>();
        foreach (var line in lines)
        {
            if (line.Contains("==>"))
            {
                try
                {
                    var split = line.Split(" ", 3);
                    var endpoint = split[1];
                    var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                    var envelope = JsonSerializer.Deserialize<Envelope>(
                        split.Last(),
                        options
                    );
                    var result =
                        JsonSerializer.Deserialize<ParseDeckResult>(envelope?.Request ?? string.Empty, options);
                    if (result?.Summary is { DeckId: not null, Name: not null })
                    {
                        if (AllowedEndpoint.Equals(endpoint) && result.Deck != null)
                        {
                            decks.Add(new DeckSave(
                                ActionType: result?.ActionType ?? string.Empty,
                                Deck: new Model.Deck(
                                    DeckId: result?.Summary.DeckId,
                                    Name: result?.Summary.Name ?? string.Empty,
                                    Format: result?.Summary.Attributes?.FirstOrDefault(a => a.Name == "Format")?.Value ??
                                            null,
                                    MainDeck: result?.Deck.MainDeck ?? new List<DeckCard>(),
                                    Sideboard: result?.Deck.Sideboard ?? new List<DeckCard>()))
                            );
                        }
                       
                    }

                }
                catch (JsonException)
                {
                    continue;
                }

            }
        }
        return  decks;
    }
}

public record DeckSave(string ActionType, Model.Deck Deck);

public record Envelope(string? Request)
{
    public string? Request  { get; set; } = Request;
}

public record ParseDeckResult(
    
    string ActionType,
    Summary Summary,
    Deck? Deck
);

public record Deck(IReadOnlyList<DeckCard> MainDeck, IReadOnlyList<DeckCard> Sideboard)
{
  
    public IReadOnlyList<DeckCard> MainDeck { get; set; } = MainDeck;
    public IReadOnlyList<DeckCard> Sideboard { get; set; } = Sideboard;
}

public record Attribute(string Name, string Value);
public record Summary(
    IReadOnlyList<Attribute>?  Attributes,
    Guid? DeckId,
    string Name)
{
    public IReadOnlyList<Attribute>? Attributes { get; set; } = Attributes;
    public Guid? DeckId { get; set; } = DeckId;
    public string? Name { get; set; } = Name;
}