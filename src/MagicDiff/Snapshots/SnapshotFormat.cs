using MagicDiff.Model;

namespace MagicDiff.Snapshots;

/// <summary>
/// Renders a deck as the text of its snapshot file. The format is specified in
/// docs/architecture.md, under "Snapshots are deterministic plain text". Only the text: putting it
/// on disk and committing it is the snapshot writer's job.
/// </summary>
public static class SnapshotFormat
{
    public static string Render(Deck deck) => throw new NotImplementedException();
}
