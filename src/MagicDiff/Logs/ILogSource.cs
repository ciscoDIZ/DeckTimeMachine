namespace MagicDiff.Logs;

public interface ILogSource
{
    IEnumerable<string> ReadLines();
}
