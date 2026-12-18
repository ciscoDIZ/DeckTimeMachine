namespace MagicDiff.Snapshots;

/// <summary>A deck as it is now, with how many versions it has and when the last one was saved.</summary>
public sealed record DeckSummary(Guid DeckId, string Name, string? Format, int Versions, DateTimeOffset LastSaved);
