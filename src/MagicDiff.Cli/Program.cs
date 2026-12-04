using System.CommandLine;
using MagicDiff.Importing;
using MagicDiff.Logs;
using MagicDiff.Snapshots;

var logOption = new Option<string?>("--log") { Description = "Path to Player.log" };
var repoOption = new Option<string?>("--repo") { Description = "Where the history is kept" };

var import = new Command("import", "Commit the saves the history does not have yet");
import.Options.Add(logOption);
import.Options.Add(repoOption);
import.SetAction(result => Import(result.GetValue(logOption), result.GetValue(repoOption)));

var root = new RootCommand("Deck Time Machine");
root.Subcommands.Add(import);
return root.Parse(args).Invoke();

int Import(string? log, string? repo)
{
    var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    LogPlatform platform = LogPlatform.Windows;
    if (OperatingSystem.IsLinux())
    {
        platform = LogPlatform.Linux;
    } else if (OperatingSystem.IsMacOS())
    {
        platform = LogPlatform.MacOs;
    }
    var locator = new LogLocator(
        log,
        home,
        platform,
        Environment.UserName
    );
    var actualLogPath = locator.Locate();
    if (actualLogPath == null)
    {
        Console.Error.WriteLine("Player.log not found. Pass its path with --log.");
        return 1;
    }
    var files = LogFiles.InReadingOrder(actualLogPath);
    var repoPath = repo ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DeckTimeMachine", "decks");
    try
    {
        foreach (var file in files)
        {
            var commits = LogImporter.Import(new FileLogSource(file), new SnapshotWriter(repoPath));
            Console.WriteLine($"{Path.GetFileName(file)}: {commits} commits");
        }
        if (repo is null)
        {
            Console.WriteLine($"History kept in {repoPath}");
        }
        return 0;
    }
    catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
    {
        Console.Error.WriteLine($"Player.log not found at {log}.");
        return 1;
    }
}
