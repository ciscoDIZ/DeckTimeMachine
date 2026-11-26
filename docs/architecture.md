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
5. **Commit.** One save in Arena, one commit. Each save logs a `DeckUpsertDeckV3` entry carrying
   the whole deck — observed on a real client, see [player-log.md](player-log.md). The other
   source is the full dump of every deck at login (`StartHook`), which seeds the initial import;
   re-reading it on every launch is harmless, because a commit only happens when the tree
   differs.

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

### The repository: where it lives and how it is organised

Deck Time Machine creates and owns a single local repository. It is not the repository this
source lives in, and it is never inside the Wine prefix — Steam and Proton may recreate that
directory, taking the history with it.

| OS | Default location |
| --- | --- |
| Linux | `~/.local/share/DeckTimeMachine/decks/` |
| Windows | `%APPDATA%\DeckTimeMachine\decks\` |
| macOS | `~/Library/Application Support/DeckTimeMachine/decks/` |

`Environment.SpecialFolder.ApplicationData` resolves all three. The path is overridable in
configuration, because some users will want the history inside a synced or backed-up directory.

**One repository, one file per deck** — not one repository per deck. Per-deck history is not
lost by sharing a repo: git filters by path, so `repo.Commits.QueryBy(path)` is the history of
a single deck. A shared repo additionally gives a global timeline and a single thing to back up,
where 78 repositories would cost more in `.git` overhead than the data itself.

Only the player's own decks are committed. Arena's preconstructed decks arrive in the same
payload and outnumber them, but they never change, are not the user's, and carry untranslated
localisation keys as names. The filter is the presence of a `LastUpdated` attribute; see
[player-log.md](player-log.md).

**Commits are signed with a fixed tool identity**, not the user's git configuration.
LibGit2Sharp requires an explicit `Signature` and does not fall back to a global `user.name`, so
depending on the user having git configured turns a missing setting into a crash on commit. A
constant identity also makes it obvious in `git log` which commits the tool wrote.

**Nothing is committed when nothing changed.** The snapshot is written, then git is asked
whether the working tree differs; if it does not, there is no commit. This matters more than it
sounds: the login payload republishes every deck on every launch, and without this check each
launch would produce a commit that records nothing.

On first run the repository does not exist: initialise it, write every deck, and commit the lot
as a single initial import. Everything after that is incremental.

One branch. No remote is configured by default — this is local, private history, and the deck
list plus its timestamps says a fair amount about what someone plays and when. It is a plain git
repository, so a user who wants a remote can add one; that should be their explicit decision.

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

The `Name:` line is load-bearing, not decoration. Files are named by Arena's `DeckId`, which is
a UUID: it survives renaming a deck, which is exactly what is wanted, but it tells a human
nothing. The name inside the file is the only thing tying that UUID back to something
recognisable, and it is what keeps the promise that this data outlives the tool. Do not remove
it on the grounds that the name is already known elsewhere.

The snapshot is deliberately a partial view. Arena also stores per-deck cosmetics — alternate
card art in particular — which no plain-text decklist format can express, and which this project
therefore does not preserve. That is a known limitation, accepted in exchange for a file format
anyone can read.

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

### Required and optional fields in a deck save

Failing soft raises a sharper question: when a save arrives with a field missing, is the
entry still worth keeping? The answer turns on an asymmetry. A save that is dropped is gone for
good — the log is overwritten every session, so the cards that save changed can never be
recovered. A save kept with a gap only loses that one piece of information, and the gap shows.

- **Required: `DeckId` and `Name`.** Without the id there is no snapshot file to write to;
  without the name there is nothing to tie that UUID back to a deck a person recognises. A save
  missing either is skipped.
- **Optional: everything else, `Format` included.** The client never lets a player build a deck
  without a format, but that is not the case being guarded against. The case is a client patch
  that renames the attribute or moves it out of `Attributes`. Were `Format` required, that patch
  would make every save fail validation, and the tool would keep running while recording
  nothing — a failure nobody notices until they reach for a version that was never written.
  Kept optional, every save is still captured, and the breakage shows up as a missing `Format:`
  line in the snapshots.

A missing optional field should still be reported, so that a format change is noticed rather
than absorbed. How a snapshot renders an absent format is the snapshot writer's decision, not
the parser's.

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

### No elevated privileges, ever

Deck Time Machine reads a file the user already owns, writes into the user's own data directory,
and configures no remote. It never needs administrator or `sudo`, and no future feature gets to
change that.

This is worth stating explicitly, because the most obvious missing feature is exactly the one
that would break it. The single thing the log does not carry is the player's collection — which
cards are owned, and therefore how many are missing from a deck (see
[player-log.md](player-log.md)). The tools that do obtain it scan the memory of the running Arena
process, and need administrator or root to do so.

Declining that is not a judgement of those tools. They solve a real problem, created by Wizards
removing `GetPlayerCardsV3` and never replacing it. It is a judgement about consent and about
habit. Arena ships an explicit opt-in switch for log reading — Detailed Logs (Plugin Support) —
and nothing comparable exists for process memory; the log is offered, the memory is taken. And a
deck tool that routinely asks for a root password teaches the person running it that such a
request is normal, after which the next program to ask gets the password too, wherever it came
from. That cost lands on the user, and no patch removes it.

Withholding the technique is not itself a security control — reading another process's memory is
a couple of hundred lines of well-documented code, and a hostile fork needs no help from this
repository, which under MIT it could ship closed-source anyway. What the rule buys is a property
anyone can check in a second, and that a fork cannot quietly break: **any build of this that asks
for elevated privileges is not this one.**

### Rejected, and why

| Option | Why not |
| --- | --- |
| Reading the Arena process's memory | Currently the only route to the player's collection, and it will not be taken. The log has an opt-in switch; process memory does not, and reading it needs administrator or root. See *No elevated privileges, ever* above. |
| WinForms / WPF | Windows only. |
| .NET MAUI | No Linux support. |
| Avalonia now | It is the right UI choice — but only once the core logic works. UI first would mean debugging bindings instead of the log parser. |
| Native AOT | Fighting trimming warnings across Avalonia and LibGit2Sharp costs real time and is not what makes this project good. Deferred, not rejected forever. |
| Shell out to `git` | Fragile output parsing plus an external dependency. |
| Scryfall in v1 | A network dependency and a cache, in exchange for sorting by mana curve. Not worth it yet. |
| Writing decks back into Arena | Impossible without modifying or automating the client, which is the line this project does not cross. |
| A generated index file in the deck repo | Proposed to make a directory of UUID-named files browsable. It would be regenerated on every commit, so every commit would touch two files and `git log --stat` would fill with noise — a derived artefact under version control, to solve a problem the `Name:` line already solves. |
| One repository per deck | 78 `.git` directories to store 78 small text files, and no global timeline. Path-filtered history gives the same per-deck view from one repo. |

## Working rules

- Simple and readable beats clever. This repository is public and part of a portfolio; the code
  is meant to be read.
- Build the smallest thing that solves the real case, then extend.
- Real fixtures beat invented ones. The parser is only trustworthy against log fragments that
  actually came out of the game.