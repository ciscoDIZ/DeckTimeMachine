namespace MagicDiff.Logs;

public static class LogFiles
{
    public static IReadOnlyList<string> InReadingOrder(string logPath)
    {
        const string previousName = "Player-prev.log";
        var previous = Path.Combine(Path.GetDirectoryName(logPath) ?? "", previousName);

        var hasPrevious = Path.GetFileName(logPath) != previousName
                          && File.Exists(logPath)
                          && File.Exists(previous);

        return hasPrevious ? [previous, logPath] : [logPath];
    }
}
