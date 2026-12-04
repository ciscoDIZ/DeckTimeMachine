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

    /// <summary>Creates an empty Player.log at <paramref name="segments"/> under the fake home.</summary>
    private string PlaceLog(params string[] segments)
    {
        var path = Path.Combine([_home, ..segments]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
        return path;
    }

    private const string UserName = "tester";
    private string? Locate(LogPlatform platform, string? configuredPath = null) =>
        new LogLocator(configuredPath, _home, platform, UserName).Locate();

    // --- A configured path ----------------------------------------------------------------------

    [Fact]
    public void A_configured_path_wins_over_a_log_it_could_find()
    {
        PlaceLog(UnderSteam(".local", "share", "Steam"));
        var configured = PlaceLog("elsewhere", "Player.log");

        Assert.Equal(configured, Locate(LogPlatform.Linux, configured));
    }

    [Fact]
    public void A_configured_path_is_returned_even_when_nothing_is_there()
    {
        // Falling back to a detected log would hide a typo: the user would believe the tool reads
        // the log they named. Returned as given, it fails where it is read, with their path in
        // the error (see FileLogSourceTests).
        PlaceLog(UnderSteam(".local", "share", "Steam"));
        var typo = Path.Combine(_home, "Plyer.log");

        Assert.Equal(typo, Locate(LogPlatform.Linux, typo));
    }

    // --- Linux: inside a Wine/Proton prefix -----------------------------------------------------

    [Fact]
    public void Finds_the_log_under_steam()
    {
        // The one path verified on a real install, on 2026-12-02.
        var log = PlaceLog(UnderSteam(".local", "share", "Steam"));

        Assert.Equal(log, Locate(LogPlatform.Linux));
    }

    [Fact]
    public void Finds_the_log_under_steams_older_layout()
    {
        var log = PlaceLog(UnderSteam(".steam", "steam"));

        Assert.Equal(log, Locate(LogPlatform.Linux));
    }

    [Fact]
    public void Finds_the_log_under_flatpak_steam()
    {
        var log = PlaceLog(UnderSteam(".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"));

        Assert.Equal(log, Locate(LogPlatform.Linux));
    }

    [Fact]
    public void Finds_the_log_under_lutris()
    {
        // Lutris names the prefix's user folder after the user running it, unlike Proton.
        var log = PlaceLog(["Games", "mtg-arena", "drive_c", "users", UserName, ..Arena]);

        Assert.Equal(log, Locate(LogPlatform.Linux));
    }

    [Fact]
    public void Takes_the_first_known_path_when_more_than_one_has_a_log()
    {
        // The order in docs/player-log.md is the probing order: Steam first, Lutris last.
        var steam = PlaceLog(UnderSteam(".local", "share", "Steam"));
        PlaceLog(["Games", "mtg-arena", "drive_c", "users", UserName, ..Arena]);

        Assert.Equal(steam, Locate(LogPlatform.Linux));
    }

    // --- Windows and macOS ----------------------------------------------------------------------

    [Fact]
    public void Finds_the_log_on_windows()
    {
        var log = PlaceLog(Arena);

        Assert.Equal(log, Locate(LogPlatform.Windows));
    }

    [Fact]
    public void Finds_the_log_on_macos()
    {
        var log = PlaceLog("Library", "Logs", "Wizards Of The Coast", "MTGA", "Player.log");

        Assert.Equal(log, Locate(LogPlatform.MacOs));
    }

    [Fact]
    public void Looks_only_where_the_platform_keeps_its_log()
    {
        // Each platform has its own list. A Linux log in a Windows home is not the Windows log.
        PlaceLog(UnderSteam(".local", "share", "Steam"));

        Assert.Null(Locate(LogPlatform.Windows));
    }

    // --- When there is no log -------------------------------------------------------------------

    [Fact]
    public void An_arena_folder_without_a_log_is_not_found()
    {
        // Arena creates its folder before it ever writes a log; the folder alone is no log.
        Directory.CreateDirectory(Path.Combine([_home, ..UnderSteam(".local", "share", "Steam")[..^1]]));

        Assert.Null(Locate(LogPlatform.Linux));
    }

    [Fact]
    public void Finds_nothing_in_an_empty_home()
    {
        // Not an exception: the caller tells the user to set the path.
        Assert.Null(Locate(LogPlatform.Linux));
    }
}
