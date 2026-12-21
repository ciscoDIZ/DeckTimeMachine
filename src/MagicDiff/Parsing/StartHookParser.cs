using System.Text.Json;
using MagicDiff.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MagicDiff.Parsing;

public class StartHookParser
{
    public static IEnumerable<DeckSave> Parse(IEnumerable<string> lines, ILogger? logger = null)
    {
        logger ??= NullLogger.Instance;
        var previous = string.Empty;
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        foreach (var line in lines)
        {
            if (previous.StartsWith("<== StartHook("))
            {
                try
                {
                    var result = JsonSerializer.Deserialize<StartHookResult>(line, options);
                    if (result is { DecksInternal: not null })
                    {
                        var deckSaves = result.DeckSummaries
                            .Where(w => !w.Name.StartsWith("?=?Loc"))
                            .Where(w => result.DecksInternal.ContainsKey(w.DeckIdInternal))
                            .Select(s =>
                            {
                                var inputDate = s.Attributes?
                                    .FirstOrDefault(f => f.Name == "LastUpdated")?
                                    .Value;
                                return new DeckSave(
                                    ActionType: "",
                                    LastUpdated: ArenaDate.Parse(inputDate),
                                    Deck: new Model.Deck(
                                        DeckId: s.DeckIdInternal,
                                        Name: s.Name,
                                        Format: s.Attributes?.FirstOrDefault(f => f.Name == "Format")?.Value,
                                        MainDeck: [.. result.DecksInternal[s.DeckIdInternal].MainDeck ?? []],
                                        Sideboard: [.. result.DecksInternal[s.DeckIdInternal].Sideboard ?? []]
                                    )
                                    {  
                                        Commander = [.. result.DecksInternal[s.DeckIdInternal].CommandZone ?? []], 
                                        Companion = [.. result.DecksInternal[s.DeckIdInternal].Companions ?? []]
                                        
                                    });
                            }).ToList();
                        return deckSaves;
                    }
                }
                catch (JsonException e)
                {
                    previous = line;
                    logger.LogError(e, "Skipped a malformed log entry: {Reason}", e.Message);
                    continue;
                }
            }

            previous = line;
        }

        return [];
    }
}

internal record StartHookResult(
    IReadOnlyList<StartHookSummary> DeckSummaries, 
    IReadOnlyDictionary<Guid, DeckInternal> DecksInternal)
{
    public IReadOnlyList<StartHookSummary> DeckSummaries { get; } = DeckSummaries;
    public IReadOnlyDictionary<Guid, DeckInternal>? DecksInternal { get; } = DecksInternal;
}

internal record StartHookSummary(
    IReadOnlyList<Attribute>? Attributes,
    Guid DeckIdInternal,
    string Name)
{
    public IReadOnlyList<Attribute>? Attributes { get; } = Attributes;
    public Guid DeckIdInternal { get; } = DeckIdInternal;
    public string Name { get; } = Name;
}
internal record DeckInternal(
    IReadOnlyList<DeckCard>? MainDeck, 
    IReadOnlyList<DeckCard>? Sideboard, 
    IReadOnlyList<DeckCard>? CommandZone, 
    IReadOnlyList<DeckCard>? Companions);
