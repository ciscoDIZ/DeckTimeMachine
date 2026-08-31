# Architecture

This document explains how the code is laid out, and — more usefully — *why* each choice was
made and what was rejected. If a decision here turns out to be wrong, change it and update this
file rather than leaving the reasoning stale.

## Layout

```
DeckTimeMachine/
├── src/
│   ├── MagicDiff/             Class library, net10.0. The core. Knows nothing about UI.
│   └── DeckTimeMachine.Cli/   Console app, net10.0. First interface of the MVP.
└── tests/
    └── MagicDiff.Tests/       xUnit
        └── Fixtures/          Trimmed, real Player.log fragments
```

The core is a library, not an application, from the first commit. That is deliberate: it forces
the parsing, snapshotting and versioning logic to be callable without a window, which is what
makes it testable. The CLI is the first consumer; a desktop UI will be the second, and neither
gets to leak into the core.

`TargetFramework` is always `net10.0`, never `net10.0-windows`. The moment a project pins the
Windows framework, Linux and macOS builds stop working, and this is a cross-platform tool.

## The pipeline

```
Player.log ──> ILogSource ──> log entry ──> deck parser ──> Deck model
                                                              │
                                                              v
                                                        snapshot writer
                                                              │
                                                              v
                                                     git commit (LibGit2Sharp)
```

Five stages, each replaceable in isolation:

1. **Locate the log.** There is no canonical path, especially on Linux, where Arena runs under
   Wine/Proton and the path depends on how the user installed it. Hence `ILogLocator`: a
   per-platform implementation that probes known locations, always with a manual override in
   configuration. In v1 the manual override is what guarantees the tool works at all;
   autodetection is a convenience on top.
2. **Read the log.** `ILogSource` exposes the log as a stream of entries. It is the only real
   external dependency of the core, which is exactly why it is an interface — tests use a
   hand-written fake, no mocking library needed.
3. **Parse a deck out of an entry.** Isolated from reading, so the parser can be tested against
   committed fixtures with no filesystem involved.
4. **Write a snapshot.** Deterministic plain text, one file per deck.
5. **Commit.** One save in Arena, one commit.

## Decisions

### Versioning is delegated to git (LibGit2Sharp)

Deck history is a solved problem, and the solution is git. Writing a bespoke diff engine and
history store would be the single largest source of bugs in the project for no user-visible
gain.

[LibGit2Sharp](https://github.com/libgit2/libgit2sharp) is used rather than shelling out to the
`git` binary. Shelling out means parsing human-readable output that is not a stable interface,
and requiring users to have git installed. LibGit2Sharp is in-process and ships native binaries
for all three platforms.

A pleasant side effect: the history is a plain git repository. If this project is abandoned
tomorrow, the user's data is still readable with any git client, forever.

### Snapshots are deterministic plain text

One file per deck, named `{deck_id}.txt`. Lines in Arena's own import format:

```
4 Lightning Bolt (STA) 123
```

Two rules that matter more than they look:

- **Alphabetical order, not mana curve.** Sorting by CMC would require card data from Scryfall
  in v1, pulling a network dependency and a cache into the very first version. Alphabetical
  sorting needs nothing but the card name, and a stable sort is what keeps diffs readable.
- **The deck name and format go in the file; the date does not.** A timestamp inside the
  snapshot would change on every save, so every diff would contain a spurious line. The date
  belongs to the commit, which already records it properly.

Commit messages are generated from the diff itself — `+2 Lightning Bolt, -1 Counterspell` — so
`git log --oneline` is already a readable changelog of the deck.

### Match results are attributed by timestamp, not by bookkeeping

Planned for v2, but it shapes the model now, so it is recorded here.

A match played at 21:40 belongs to whichever deck version was live at 21:40 — the last commit
before that timestamp. Nothing needs to be stored linking a match to a version, and no id needs
to survive anywhere: the commit history is already an ordered timeline, and a binary search over
it answers the question.

This is worth noticing as a payoff of delegating to git. Had history been a bespoke store, this
would have been a schema change and a migration; instead it is a query against data that is
already there.

Two consequences for the core:

- Matches are a **second stream out of the same log**, parsed independently of decks. A change
  to the match schema must not break deck capture, and vice versa.
- Statistical presentation is a product decision with real consequences, not formatting. The
  rules live in [roadmap.md](roadmap.md) and the core should expose raw counts, leaving
  percentages and intervals to be derived — never storing a computed win rate that can drift
  out of sync with the matches behind it.

It adds no new legal surface: match results are in the same log, read the same passive way.

### Tolerate a log format that will break

Arena's log is debug output, not an API. It changes between client builds without notice, and
several third-party parsers have been archived for exactly that reason. The core must fail
soft: log what it could not understand, skip that entry, keep running. A malformed entry must
never take down the watcher or corrupt an existing snapshot.

See [player-log.md](player-log.md) for the format itself.

### Filesystem watching needs a fallback

`FileSystemWatcher` uses inotify on Linux, and writes made from inside a Wine prefix may not
produce events that reach it. A polling fallback — compare size and mtime every few seconds —
is cheap and removes a failure mode that would otherwise be very hard for a user to diagnose.

Reads open the log with `FileShare.ReadWrite`, because Arena holds the file open while running.

### Testing: xUnit, and nothing else

No assertion library, no mocking framework. `Assert.Equal` is sufficient, and the only real
external dependency is the filesystem, which is covered by the small `ILogSource` seam and a
hand-written fake.

FluentAssertions is specifically avoided: it moved to a commercial license at v8, which does
not belong in an MIT repository. If an assertion library ever becomes genuinely useful,
Shouldly and AwesomeAssertions are free alternatives.

### Rejected, and why

| Option | Why not |
| --- | --- |
| WinForms / WPF | Windows only. |
| .NET MAUI | No Linux support. |
| Avalonia now | It is the right UI choice — but only once the core logic works. UI first would mean debugging bindings instead of the log parser. |
| Native AOT | Fighting trimming warnings across Avalonia and LibGit2Sharp costs real time and is not what makes this project good. Deferred, not rejected forever. |
| Shell out to `git` | Fragile output parsing plus an external dependency. |
| Scryfall in v1 | A network dependency and a cache, in exchange for sorting by mana curve. Not worth it yet. |
| Writing decks back into Arena | Impossible without modifying or automating the client, which is the line this project does not cross. |

## Working rules

- Simple and readable beats clever. This repository is public and part of a portfolio; the code
  is meant to be read.
- Build the smallest thing that solves the real case, then extend.
- Real fixtures beat invented ones. The parser is only trustworthy against log fragments that
  actually came out of the game.