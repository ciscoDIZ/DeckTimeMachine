using MagicDiff.Logs;
using MagicDiff.Parsing;

namespace MagicDiff.Tests;

/// <summary>
/// Each test writes its own log into a fresh temp directory. The source's whole job is opening a
/// file that another program is writing to, so the tests use real files and real file handles.
/// </summary>
public sealed class FileLogSourceTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "dtm-tests", Guid.NewGuid().ToString("N"));

    public FileLogSourceTests() => Directory.CreateDirectory(_root);

    private string LogPath => Path.Combine(_root, "Player.log");

    /// <summary>Writes <paramref name="content"/> as is: no newline added, no BOM.</summary>
    private string WriteLog(string content)
    {
        File.WriteAllText(LogPath, content);
        return LogPath;
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    // --- What it reads --------------------------------------------------------------------------

    [Fact]
    public void Reads_every_line_in_order()
    {
        var source = new FileLogSource(WriteLog("first\nsecond\nthird\n"));

        Assert.Equal(["first", "second", "third"], source.ReadLines());
    }

    [Fact]
    public void Returns_a_last_line_that_has_no_newline_yet()
    {
        // Arena may be halfway through writing when the log is read. A last line without its
        // newline is still a line; dropping it could drop the save it carries.
        var source = new FileLogSource(WriteLog("first\nsecond"));

        Assert.Equal(["first", "second"], source.ReadLines());
    }

    [Fact]
    public void Strips_windows_line_endings()
    {
        // Arena on Windows writes CRLF. A '\r' left at the end of a line would end up inside the
        // JSON the parser reads.
        var source = new FileLogSource(WriteLog("first\r\nsecond\r\n"));

        Assert.Equal(["first", "second"], source.ReadLines());
    }

    [Fact]
    public void Decodes_the_log_as_utf8()
    {
        // Card and deck names are not ASCII: "Æther", "Lim-Dûl", "Jötun".
        var source = new FileLogSource(WriteLog("Æther Vial\nLim-Dûl the Necromancer\n"));

        Assert.Equal(["Æther Vial", "Lim-Dûl the Necromancer"], source.ReadLines());
    }

    [Fact]
    public void Reads_an_empty_log_as_no_lines()
    {
        var source = new FileLogSource(WriteLog(""));

        Assert.Empty(source.ReadLines());
    }

    [Fact]
    public void Feeds_the_parser_the_save_in_the_real_fixture()
    {
        // The two pieces together, on real bytes: lines in the megabytes, read through the source,
        // still reach the parser whole.
        var source = new FileLogSource(Path.Combine("Fixtures", "deck-upsert-v3.log"));

        Assert.Single(DeckUpsertParser.Parse(source.ReadLines()));
    }

    // --- Sharing the file with Arena ------------------------------------------------------------

    [Fact]
    public void Reads_a_log_that_another_program_holds_open_for_writing()
    {
        // Arena keeps Player.log open for writing while it runs. Opening it for reading only
        // works when the reader allows others to write; File.ReadLines does not, and fails.
        // Windows enforces this; Linux and macOS do not, so there the test passes either way.
        WriteLog("first\nsecond\n");
        using var arena = new FileStream(LogPath, FileMode.Open, FileAccess.Write, FileShare.Read);

        Assert.Equal(["first", "second"], new FileLogSource(LogPath).ReadLines());
    }

    [Fact]
    public void Lets_the_log_be_renamed_while_it_is_being_read()
    {
        // On launch, Arena renames the last session's log to Player-prev.log. If that happens
        // mid-read, the reader must not be what stops it. Only Windows can refuse a rename of an
        // open file; elsewhere the test passes either way.
        WriteLog("first\nsecond\n");
        using var lines = new FileLogSource(LogPath).ReadLines().GetEnumerator();
        lines.MoveNext();

        File.Move(LogPath, Path.Combine(_root, "Player-prev.log"));
    }

    [Fact]
    public void Closes_the_log_once_the_lines_have_been_read()
    {
        // A handle left open would be held for as long as the app runs.
        var source = new FileLogSource(WriteLog("first\nsecond\n"));
        _ = source.ReadLines().ToList();

        // An exclusive open fails while any other handle on the file is still open.
        using var exclusive = new FileStream(LogPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [Fact]
    public void Closes_the_log_when_reading_stops_early()
    {
        // First() stops after one line. The handle must still be released, not left to the
        // garbage collector.
        var source = new FileLogSource(WriteLog("first\nsecond\n"));
        _ = source.ReadLines().First();

        using var exclusive = new FileStream(LogPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    // --- When there is no log -------------------------------------------------------------------

    [Fact]
    public void Fails_with_file_not_found_when_the_log_does_not_exist()
    {
        // A missing log is a wrong path in the configuration, not a log with nothing in it. Read
        // as empty, it would look like a session with no saves, and the user would never know.
        var source = new FileLogSource(Path.Combine(_root, "missing.log"));

        Assert.Throws<FileNotFoundException>(() => source.ReadLines().ToList());
    }
}
