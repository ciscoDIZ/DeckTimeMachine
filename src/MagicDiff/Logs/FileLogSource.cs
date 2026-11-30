namespace MagicDiff.Logs;

public class FileLogSource : ILogSource
{
    public FileLogSource(string path)
    {
    }

    public IEnumerable<string> ReadLines()
    {
        throw new NotImplementedException();
    }
}