using MagicDiff.Logs;
using MagicDiff.Parsing;

namespace MagicDiff.Tests;

/// <summary>
/// Each test writes its own log into a fresh temp directory. The source's whole job is opening a
/// file that another program is writing to, so the tests use real files and real file handles.
/// See docs/architecture.md, under "Reading a file Arena is writing".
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

    /// <summary>Fails while any other handle on the log is still open.</summary>
    private FileStream OpenExclusively() =>
        new(LogPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    // --- What it reads --------------------------------------------------------------------------

    [Fact]
    public void Reads_every_line_in_order()
    {
        var source = new FileLogSource(WriteLog("first\nsecond\nthird\n"));

        var lines = source.ReadLines();

        Assert.Equal(["first", "second", "third"], lines);
    }

    [Fact]
    public void Returns_a_last_line_that_has_no_newline_yet()
    {
        var halfWritten = new FileLogSource(WriteLog("first\nsecond"));

        var lines = halfWritten.ReadLines();

        Assert.Equal(["first", "second"], lines);
    }

    [Fact]
    public void Strips_windows_line_endings()
    {
        var crlf = new FileLogSource(WriteLog("first\r\nsecond\r\n"));

        var lines = crlf.ReadLines();

        Assert.Equal(["first", "second"], lines);
    }

    [Fact]
    public void Decodes_the_log_as_utf8()
    {
        var cardNames = new FileLogSource(WriteLog("Æther Vial\nLim-Dûl the Necromancer\n"));

        var lines = cardNames.ReadLines();

        Assert.Equal(["Æther Vial", "Lim-Dûl the Necromancer"], lines);
    }

    [Fact]
    public void Reads_an_empty_log_as_no_lines()
    {
        var empty = new FileLogSource(WriteLog(""));

        var lines = empty.ReadLines();

        Assert.Empty(lines);
    }

    [Fact]
    public void Feeds_the_parser_the_save_in_the_real_fixture()
    {
        var realLog = new FileLogSource(Path.Combine("Fixtures", "deck-upsert-v3.log"));

        var saves = DeckUpsertParser.Parse(realLog.ReadLines());

        Assert.Single(saves);
    }

    // --- Sharing the file with Arena ------------------------------------------------------------

    [Fact]
    public void Reads_a_log_that_another_program_holds_open_for_writing()
    {
        WriteLog("first\nsecond\n");
        using var arenaWriting = new FileStream(LogPath, FileMode.Open, FileAccess.Write, FileShare.Read);

        var lines = new FileLogSource(LogPath).ReadLines();

        Assert.Equal(["first", "second"], lines);
    }

    [Fact]
    public void Lets_the_log_be_renamed_while_it_is_being_read()
    {
        WriteLog("first\nsecond\n");
        using var midRead = new FileLogSource(LogPath).ReadLines().GetEnumerator();
        midRead.MoveNext();

        var rotate = () => File.Move(LogPath, Path.Combine(_root, "Player-prev.log"));

        Assert.Null(Record.Exception(rotate));
    }

    [Fact]
    public void Closes_the_log_once_the_lines_have_been_read()
    {
        var source = new FileLogSource(WriteLog("first\nsecond\n"));

        _ = source.ReadLines().ToList();

        Assert.Null(Record.Exception(() => OpenExclusively().Dispose()));
    }

    [Fact]
    public void Closes_the_log_when_reading_stops_early()
    {
        var source = new FileLogSource(WriteLog("first\nsecond\n"));

        _ = source.ReadLines().First();

        Assert.Null(Record.Exception(() => OpenExclusively().Dispose()));
    }

    // --- When there is no log -------------------------------------------------------------------

    [Fact]
    public void Fails_with_file_not_found_when_the_log_does_not_exist()
    {
        var missing = new FileLogSource(Path.Combine(_root, "missing.log"));

        var readAll = () => missing.ReadLines().ToList();

        Assert.Throws<FileNotFoundException>(readAll);
    }
}
