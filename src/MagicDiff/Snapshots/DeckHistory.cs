using LibGit2Sharp;
using MagicDiff.Model;

namespace MagicDiff.Snapshots;

/// <summary>
/// Reads back the history <see cref="SnapshotWriter"/> writes. It only reads: a repository that does
/// not exist is an empty history, and is not created.
/// </summary>
public sealed class DeckHistory(string repositoryPath)
{
    /// <summary>Every deck, the most recently saved first.</summary>
    public IReadOnlyList<DeckSummary> Decks()
    {
        if (!IsValid())
        {
            return [];
        }

        using var repository = new Repository(repositoryPath);
        var fileNames = repository
            .Index
            .Select(s => s.Path)
            .ToList();
        List<DeckSummary> summaries = [];
        foreach (var name in fileNames)
        {
            var entry = repository.Head.Tip?[name];
            var deckId = Guid.Parse(name.Split('.')[0]);
            if (entry?.Target is Blob blob)
            {
                var deck = SnapshotFormat.Parse(deckId: deckId, blob.GetContentText());
                
                var versions = Versions(deckId);
                summaries.Add(new(
                        DeckId: deck.DeckId,
                        Name: deck.Name,
                        Format: deck.Format,
                        Versions: versions
                            .Count,
                        LastSaved: versions[0].SavedAt
                    )
                );
            }
        }

        return summaries
            .OrderByDescending(summary => summary.LastSaved)
            .ToList();
    }

    /// <summary>
    /// The decks whose name contains the query, or whose id starts with it, ignoring case. When a query
    /// of seven characters or more starts an id, only the decks with that id are returned: a deck
    /// imported back from Arena carries the original's short id in its name.
    /// </summary>
    public IReadOnlyList<DeckSummary> Find(string query)
    {
        var deckSummaries = Decks()
            .Where(summary => summary.Name.ToLowerInvariant().Contains(query.ToLowerInvariant()) ||
                              summary.DeckId.ToString().StartsWith(query.ToLowerInvariant()))
            .ToList();
        if (query.Length >= 7 && deckSummaries.Any(IdMatches))
        {
            return deckSummaries
                .Where(IdMatches) 
                .ToList();
        }
        return deckSummaries;

        bool IdMatches(DeckSummary deck)
        {
            return deck.DeckId.ToString().StartsWith(query.ToLowerInvariant());
        }
    }

    /// <summary>The versions of one deck, the newest first.</summary>
    public IReadOnlyList<DeckVersion> Versions(Guid deckId)
    {
        if (!IsValid())
        {
            return [];
        }
        using var repository = new Repository(repositoryPath);
        var entries = LogEntries(deckId, repository);
       
        return entries
            .Select((s, i) => new DeckVersion(
                Number: entries.Count - i, 
                Sha: s.Commit.Sha[.. 7], 
                SavedAt: s.Commit.Author.When,
                Message: s.Commit.MessageShort)
            )
            .ToList();
    }

    private static List<LogEntry> LogEntries(Guid deckId, Repository repository)
    {
        var entries = repository
            .Commits.QueryBy(
                $"{deckId}.txt",
                new CommitFilter
                {
                    SortBy = CommitSortStrategies.Topological
                })
            .ToList();
        return entries;
    }

    /// <summary>
    /// The deck as it was in one version, by the number <see cref="Versions"/> gives it, or null when
    /// the deck has no such version.
    /// </summary>
    public Deck? DeckAt(Guid deckId, int number) 
    {
        if (!IsValid())
        {
            return null;
        }

        using var repository = new Repository(repositoryPath);
        var entries = LogEntries(deckId, repository);
        if (number < 1 || number > entries.Count)
        {
            return null;
        }
        
        var commit = entries[^number].Commit;
        var entry = commit[$"{deckId}.txt"];
        if (entry.Target is Blob blob)
        {
            return SnapshotFormat.Parse(deckId, blob.GetContentText());
        }
        
        return null;
    }

    private bool IsValid()
    {
        return Repository.IsValid(repositoryPath);
    }
}
