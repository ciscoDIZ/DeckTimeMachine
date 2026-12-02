namespace MagicDiff.Logs;

public class LogLocator(string? configuredPath, string home, LogPlatform platform) : ILogLocator
{
    public string? Locate()
    {
        throw new NotImplementedException();
    }
}