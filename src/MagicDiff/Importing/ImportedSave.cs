namespace MagicDiff.Importing;

/// <summary>
/// One commit an import made. <paramref name="Deck"/> is the deck's name in that save, and
/// <paramref name="Message"/> the first line of the commit's.
/// </summary>
public sealed record ImportedSave(Guid DeckId, string Deck, string Message);
