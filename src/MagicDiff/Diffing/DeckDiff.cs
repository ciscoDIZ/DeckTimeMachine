using MagicDiff.Model;

namespace MagicDiff.Diffing;

/// <summary>
/// What changed between two versions of a deck: its name, its format, and each card's change in
/// copies, per section and by id. No names and no git. See docs/architecture.md, under "The
/// commit message".
/// </summary>
public sealed record DeckDiff(
    string? OldName,
    string NewName,
    string? OldFormat,
    string? NewFormat,
    IReadOnlyList<CardChange> MainDeck,
    IReadOnlyList<CardChange> Sideboard)
{
    public static DeckDiff Between(Deck? before, Deck after) => throw new NotImplementedException();

    public bool IsEmpty => throw new NotImplementedException();
}
