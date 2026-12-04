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
        var log = Place("Player.log");
        var previous = Place("Player-prev.log");

        var files = LogFiles.InReadingOrder(log);

        Assert.Equal([previous, log], files);
    }

    [Fact]
    public void Only_the_log_is_read_when_there_is_no_session_before()
    {
        var log = Place("Player.log");

        var files = LogFiles.InReadingOrder(log);

        Assert.Equal([log], files);
    }

    [Fact]
    public void A_log_that_does_not_exist_is_returned_as_given()
    {
        var missingLog = PathOf("Player.log");

        var files = LogFiles.InReadingOrder(missingLog);

        Assert.Equal([missingLog], files);
    }

    [Fact]
    public void The_log_given_is_the_one_read_whatever_its_name()
    {
        var logBeside = Place("Player.log");
        var previous = Place("Player-prev.log");
        var copy = Place("copy.log");

        var files = LogFiles.InReadingOrder(copy);

        Assert.Equal([previous, copy], files);
    }

    [Fact]
    public void The_session_before_is_found_when_the_log_is_given_without_its_folder()
    {
        const string bareLog = "Player.log";
        const string barePrevious = "Player-prev.log";
        try
        {
            File.WriteAllText(bareLog, "");
            File.WriteAllText(barePrevious, "");

            var files = LogFiles.InReadingOrder(bareLog);

            Assert.Equal([barePrevious, bareLog], files);
        }
        finally
        {
            File.Delete(bareLog);
            File.Delete(barePrevious);
        }
    }

    [Fact]
    public void The_session_before_is_read_once_when_it_is_the_log_given()
    {
        var previous = Place("Player-prev.log");

        var files = LogFiles.InReadingOrder(previous);

        Assert.Equal([previous], files);
    }
}
