using MagicDiff.Logs;

namespace MagicDiff.Tests;

/// <summary>
/// Each test builds a fake home in a fresh temp directory and puts a Player.log where some install
/// would. Home, platform and user name are passed in, so every platform's paths are probed from
/// any machine, whoever runs the tests.
/// A passing test proves where the locator looks, not where Arena writes: that is recorded, path
/// by path, in docs/player-log.md.
/// </summary>
public sealed class LogLocatorTests : IDisposable
{
    private readonly string _home =
        Path.Combine(Path.GetTempPath(), "dtm-tests", Guid.NewGuid().ToString("N"));

    public LogLocatorTests() => Directory.CreateDirectory(_home);

    public void Dispose() => Directory.Delete(_home, recursive: true);

    // --- Building a home ------------------------------------------------------------------------

    /// <summary>Where Arena keeps its log on Windows, and inside a Wine prefix's user folder.</summary>
    private static readonly string[] Arena = ["AppData", "LocalLow", "Wizards Of The Coast", "MTGA", "Player.log"];

    /// <summary>The Proton prefix's user folder, under a Steam root.</summary>
    private static readonly string[] SteamPrefix =
        ["steamapps", "compatdata", "2141910", "pfx", "drive_c", "users", "steamuser"];

    private static string[] UnderSteam(params string[] steamRoot) => [..steamRoot, ..SteamPrefix, ..Arena];

    private const string UserName = "tester";

    private static string[] UnderLutris(string userName) =>
        ["Games", "mtg-arena", "drive_c", "users", userName, ..Arena];

    /// <summary>Creates an empty Player.log at <paramref name="segments"/> under the fake home.</summary>
    private string PlaceLog(params string[] segments)
    {
        var path = Path.Combine([_home, ..segments]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
        return path;
    }

    private string? Locate(LogPlatform platform, string? configuredPath = null) =>
        new LogLocator(configuredPath, _home, platform, UserName).Locate();

    // --- A configured path ----------------------------------------------------------------------

    [Fact]
    public void A_configured_path_wins_over_a_log_it_could_find()
    {
        var detectable = PlaceLog(UnderSteam(".local", "share", "Steam"));
        var configured = PlaceLog("elsewhere", "Player.log");

        var located = Locate(LogPlatform.Linux, configured);

        Assert.Equal(configured, located);
    }

    [Fact]
    public void A_configured_path_is_returned_even_when_nothing_is_there()
    {
        var detectable = PlaceLog(UnderSteam(".local", "share", "Steam"));
        var typo = Path.Combine(_home, "Plyer.log");

        var located = Locate(LogPlatform.Linux, typo);

        Assert.Equal(typo, located);
    }

    // --- Linux: inside a Wine/Proton prefix -----------------------------------------------------

    [Fact]
    public void Finds_the_log_under_steam()
    {
        var log = PlaceLog(UnderSteam(".local", "share", "Steam"));

        var located = Locate(LogPlatform.Linux);

        Assert.Equal(log, located);
    }

    [Fact]
    public void Finds_the_log_under_steams_older_layout()
    {
        var log = PlaceLog(UnderSteam(".steam", "steam"));

        var located = Locate(LogPlatform.Linux);

        Assert.Equal(log, located);
    }

    [Fact]
    public void Finds_the_log_under_flatpak_steam()
    {
        var log = PlaceLog(UnderSteam(".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"));

        var located = Locate(LogPlatform.Linux);

        Assert.Equal(log, located);
    }

    [Fact]
    public void Finds_the_log_under_lutris()
    {
        var log = PlaceLog(UnderLutris(UserName));

        var located = Locate(LogPlatform.Linux);

        Assert.Equal(log, located);
    }

    [Fact]
    public void Takes_the_first_known_path_when_more_than_one_has_a_log()
    {
        var steam = PlaceLog(UnderSteam(".local", "share", "Steam"));
        var lutris = PlaceLog(UnderLutris(UserName));

        var located = Locate(LogPlatform.Linux);

        Assert.Equal(steam, located);
    }

    // --- Windows and macOS ----------------------------------------------------------------------

    [Fact]
    public void Finds_the_log_on_windows()
    {
        var log = PlaceLog(Arena);

        var located = Locate(LogPlatform.Windows);

        Assert.Equal(log, located);
    }

    [Fact]
    public void Finds_the_log_on_macos()
    {
        var log = PlaceLog("Library", "Logs", "Wizards Of The Coast", "MTGA", "Player.log");

        var located = Locate(LogPlatform.MacOs);

        Assert.Equal(log, located);
    }

    [Fact]
    public void Looks_only_where_the_platform_keeps_its_log()
    {
        var linuxLog = PlaceLog(UnderSteam(".local", "share", "Steam"));

        var located = Locate(LogPlatform.Windows);

        Assert.Null(located);
    }

    // --- When there is no log -------------------------------------------------------------------

    [Fact]
    public void An_arena_folder_without_a_log_is_not_found()
    {
        var arenaFolder = Path.Combine([_home, ..UnderSteam(".local", "share", "Steam")[..^1]]);
        Directory.CreateDirectory(arenaFolder);

        var located = Locate(LogPlatform.Linux);

        Assert.Null(located);
    }

    [Fact]
    public void Finds_nothing_in_an_empty_home()
    {
        var located = Locate(LogPlatform.Linux);

        Assert.Null(located);
    }
}
