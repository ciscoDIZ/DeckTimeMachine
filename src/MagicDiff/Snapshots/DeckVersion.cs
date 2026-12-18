namespace MagicDiff.Snapshots;

/// <summary>
/// One commit of a deck. <paramref name="Number"/> counts from 1, the oldest, so it does not change
/// when a newer version arrives. <paramref name="Message"/> is the first line of the commit's.
/// </summary>
public sealed record DeckVersion(int Number, string Sha, DateTimeOffset SavedAt, string Message);
