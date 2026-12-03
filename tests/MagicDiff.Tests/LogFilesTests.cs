using MagicDiff.Logs;

namespace MagicDiff.Tests;

/// <summary>
/// Each test works in a fresh temp directory holding the log files a session would leave. See
/// docs/architecture.md, under "Locating the log".
/// </summary>
public sealed class LogFilesTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "dtm-tests", Guid.NewGuid().ToString("N"));

    public LogFilesTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string PathOf(string name) => Path.Combine(_directory, name);

    private string Place(string name)
    {
        File.WriteAllText(PathOf(name), "");
        return PathOf(name);
    }

    [Fact]
    public void The_session_before_is_read_first()
    {
        // The importer skips a save older than the deck's last commit. Read after Player.log, the
        // saves of the session before would be lost for every deck saved in both.
        var log = Place("Player.log");
        var previous = Place("Player-prev.log");

        Assert.Equal([previous, log], LogFiles.InReadingOrder(log));
    }

    [Fact]
    public void Only_the_log_is_read_when_there_is_no_session_before()
    {
        var log = Place("Player.log");

        Assert.Equal([log], LogFiles.InReadingOrder(log));
    }

    [Fact]
    public void A_log_that_does_not_exist_is_returned_as_given()
    {
        // It fails where it is read, with the user's own path in the error (see FileLogSourceTests).
        // Dropped here, a typo in --log would look like a log with nothing new in it.
        var log = PathOf("Player.log");

        Assert.Equal([log], LogFiles.InReadingOrder(log));
    }

    [Fact]
    public void The_log_given_is_the_one_read_whatever_its_name()
    {
        // --log can name a copy. Reading the Player.log beside it instead would import a file the
        // user did not ask for.
        Place("Player.log");
        var previous = Place("Player-prev.log");
        var copy = Place("copy.log");

        Assert.Equal([previous, copy], LogFiles.InReadingOrder(copy));
    }

    [Fact]
    public void The_session_before_is_found_when_the_log_is_given_without_its_folder()
    {
        // A bare name is relative to the current directory. Looked for anywhere else, the session
        // before would be skipped without a word.
        try
        {
            File.WriteAllText("Player.log", "");
            File.WriteAllText("Player-prev.log", "");

            Assert.Equal(["Player-prev.log", "Player.log"], LogFiles.InReadingOrder("Player.log"));
        }
        finally
        {
            File.Delete("Player.log");
            File.Delete("Player-prev.log");
        }
    }

    [Fact]
    public void The_session_before_is_read_once_when_it_is_the_log_given()
    {
        var previous = Place("Player-prev.log");

        Assert.Equal([previous], LogFiles.InReadingOrder(previous));
    }
}
