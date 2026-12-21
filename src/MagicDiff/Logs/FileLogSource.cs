namespace MagicDiff.Logs;

public class FileLogSource : ILogSource
{
    private string FilePath { get; }
    
    public FileLogSource(string filePath)
    {
        FilePath = filePath;
    }

    public IEnumerable<string> ReadLines()
    {
        using var stream = new FileStream(
            FilePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete
        );
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
            yield return line;
    }
}
