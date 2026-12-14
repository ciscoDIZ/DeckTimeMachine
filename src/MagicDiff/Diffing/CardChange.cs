namespace MagicDiff.Diffing;

/// <summary>A card's change in copies within one section: <c>+2</c>, <c>-1</c>.</summary>
public sealed record CardChange(int CardId, int Delta);
