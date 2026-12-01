using MagicDiff.Logs;
using MagicDiff.Snapshots;

namespace MagicDiff.Importing;

/// <summary>
/// Reads every deck save out of the log and commits the ones the history does not have yet.
/// See docs/architecture.md, under "A save is dated by Arena, not by the moment it is read".
/// </summary>
public class LogImporter(ILogSource source, SnapshotWriter writer)
{
    /// <summary>Returns how many commits were made.</summary>
    public int Import() => throw new NotImplementedException();
}
