namespace MagicDiff.Logs;

public class LogLocator(
    string? configuredPath,
    string home,
    LogPlatform platform,
    string userName) : ILogLocator
{
   
    public string? Locate()
    {
        if (configuredPath != null)
        {
            return configuredPath;
        }
        var windowsCommonPath = "AppData/LocalLow/Wizards Of The Coast/MTGA";
        var steamPrefix = "steamapps/compatdata/2141910/pfx/drive_c/users/steamuser";
        string[] candidates = platform switch
        {
            LogPlatform.Windows => [$"{windowsCommonPath}/Player.log"],
            LogPlatform.Linux =>
            [
                $".local/share/Steam/{steamPrefix}/{windowsCommonPath}/Player.log",
                $".steam/steam/{steamPrefix}/{windowsCommonPath}/Player.log",
                $".var/app/com.valvesoftware.Steam/.local/share/Steam/{steamPrefix}/{windowsCommonPath}/Player.log",
                $"Games/mtg-arena/drive_c/users/{userName}/{windowsCommonPath}/Player.log"
            ],
            LogPlatform.MacOs => ["Library/Logs/Wizards Of The Coast/MTGA/Player.log"],
            _ => throw new ArgumentOutOfRangeException(nameof(platform))
        };
        foreach (var candidate in candidates)
        {
            var path = Path.GetFullPath(Path.Combine(home, candidate));
            if (File.Exists(path)) return path;
        }
        return null;
    }
}
