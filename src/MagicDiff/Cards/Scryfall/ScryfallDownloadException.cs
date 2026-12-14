namespace MagicDiff.Cards.Scryfall;

public class ScryfallDownloadException(string message, Exception? innerException = null)
    : Exception(message, innerException);
