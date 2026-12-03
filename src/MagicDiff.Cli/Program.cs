using System.CommandLine;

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
    Console.WriteLine($"log: {log}, repo: {repo}");
    return 0;
}