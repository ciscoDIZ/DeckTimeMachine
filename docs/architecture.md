# Architecture

This document explains how the code is laid out, and — more usefully — *why* each choice was
made and what was rejected. If a decision here turns out to be wrong, change it and update this
file rather than leaving the reasoning stale.

## Layout

```
DeckTimeMachine/
├── src/
│   ├── MagicDiff/             Class library, net10.0. The core. Knows nothing about UI.
│   └── MagicDiff.Cli/         Console app, net10.0. First interface of the MVP.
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
                                                      snapshot format (text)
                                                              │
                                                              v
                                                       snapshot writer (disk)
                                                              │
                                                              v
                                                     git commit (LibGit2Sharp)
```

Five stages, each replaceable in isolation:

1. **Locate the log.** There is no canonical path, especially on Linux, where Arena runs under
   Wine/Proton and the path depends on how the user installed it. Hence `ILogLocator`, always
   with a manual override in configuration. In v1 the manual override is what guarantees the
   tool works at all; autodetection is a convenience on top. See "Locating the log" below.
2. **Read the log.** `ILogSource` exposes the log as a stream of entries. It is the only real
   external dependency of the core, which is exactly why it is an interface — tests use a
   hand-written fake, no mocking library needed.
3. **Parse a deck out of an entry.** Isolated from reading, so the parser can be tested against
   committed fixtures with no filesystem involved.
4. **Render and write a snapshot.** Deterministic plain text, one file per deck. Rendering and
   writing are separate: `SnapshotFormat` turns a deck into text and is a pure function, tested
   with strings alone; the snapshot writer puts that text at `{deck_id}.txt` in the repository.
5. **Commit.** One save in Arena, one commit. Each save logs a `DeckUpsertDeckV3` entry carrying
   the whole deck — observed on a real client, see [player-log.md](player-log.md). The other
   source is the dump of every deck at login (`StartHook`), which is to seed the initial import.
   It comes in a different shape and is read on its own, never by the save parser: matched
   there, every login would replay as a save.
   Many of its responses carry no cards (see
   [player-log.md](player-log.md#what-changed-by-december-2026)), and those have to be skipped.
   Re-reading it on every launch is harmless, because a commit only happens when the tree
   differs.
   Within one file, the login is imported before the saves: the importer reads the file twice,
   `StartHook` first, and joins the two. A deck's older version only survives if it is
   committed before the newer ones, and in every log observed the one response with cards is
   the login's, written before any save of the session, so this is the log's own order. Should a
   response with cards ever come mid-session, at most an intermediate version would be lost,
   never the latest. A single pass recognising both kinds of entry would follow the log exactly,
   at the cost of rewriting the save parser to work line by line; not worth it while that case
   has not been seen.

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

### Locating the log

One `LogLocator`, not one implementation per platform: what differs between platforms is only
the list of places to look, so the list is per platform and the logic is shared. The known
paths, and how sure we are of each, are in [player-log.md](player-log.md#the-log-file).

- **A configured path always wins.** It is returned as given, with no probing, even when the
  file is not there. Falling back to a detected log would hide a typo: the user would believe
  the tool reads the log they named while it reads another. A missing file then fails where it
  is read, with the path the user wrote in the error.
- **Otherwise the known paths are probed in order**, and the first `Player.log` that exists is
  the one. An Arena folder without a `Player.log` in it does not count.
- **Nothing found is `null`**, not an exception: the caller tells the user to set the path.

The home directory, the platform and the user name are passed in rather than read from the
environment, so the tests build a fake home in a temporary directory and probe every platform's
paths from any machine, whoever runs them. The user name is in the Lutris path: Lutris names the
prefix's user folder after the user running it, where Proton always says `steamuser`. Production
passes `Environment.GetFolderPath(SpecialFolder.UserProfile)`, the platform from
`OperatingSystem` and `Environment.UserName`. A passing macOS test proves the locator looks where
it is told to, not that Arena writes there: that is a fact about Arena, settled only on a real
Mac.

Out of reach of probing, and left to the configured path: Steam libraries on another disk
(found only by reading `libraryfolders.vdf`), Bottles, and hand-made Wine prefixes.

The locator finds `Player.log` alone. Its rotated sibling, `Player-prev.log`, holds the session
before (see [player-log.md](player-log.md#the-log-file)), and saves made while the tool was not
running survive only there. Reading it costs nothing, since saves already in the history are
skipped, but it has to come first: the importer skips a save older than its deck's last commit,
so read after `Player.log`, the session before would be lost for every deck saved in both. That
rule is not the locator's: `LogFiles.InReadingOrder` takes the path of the log and returns the
files to read, in order — `Player-prev.log` first when it exists beside it, then the log itself,
whatever its name, since `--log` can name a copy. A bare name is relative to the current
directory, and the session before is looked for there too; anywhere else, it would be skipped
without a word. A log that does not exist is returned alone, so it fails where it is read and
the session before is not imported on the way to the error. It sits in the core, with tests,
because every interface needs it (see "The CLI, and every interface after it").

### The repository: where it lives and how it is organised

Deck Time Machine creates and owns a single local repository. It is not the repository this
source lives in, and it is never inside the Wine prefix — Steam and Proton may recreate that
directory, taking the history with it.

| OS | Default location |
| --- | --- |
| Linux | `~/.local/share/DeckTimeMachine/decks/` |
| Windows | `%LOCALAPPDATA%\DeckTimeMachine\decks\` |
| macOS | `~/Library/Application Support/DeckTimeMachine/decks/` |

`Environment.SpecialFolder.LocalApplicationData` resolves all three. `ApplicationData` looks like
the obvious choice and is not: on Linux .NET maps it to `~/.config`, and on Windows to the
roaming profile, which is no place for a git repository. The path is overridable in
configuration, because some users will want the history inside a synced or backed-up directory.

**One repository, one file per deck** — not one repository per deck. Per-deck history is not
lost by sharing a repo: git filters by path, so `repo.Commits.QueryBy(path)` is the history of
a single deck. A shared repo additionally gives a global timeline and a single thing to back up,
where 78 repositories would cost more in `.git` overhead than the data itself. A commit stages
only the file of the deck it saves: one that swept in another deck's file would show up in that
deck's history.

Only the player's own decks are committed. Arena's preconstructed decks arrive in the same
payload and outnumber them, but they never change, are not the user's, and carry untranslated
localisation keys as names. The filter is that name: a precon's starts with `?=?Loc`. It is the
weakest of the marks a precon carries, because it depends on how the client spells an
untranslated name; the presence of a `LastUpdated` attribute is the fallback if it ever stops
working. See [player-log.md](player-log.md), under the warning about the `?=?Loc` prefix.

**Commits are signed with a fixed tool identity**, not the user's git configuration.
LibGit2Sharp requires an explicit `Signature` and does not fall back to a global `user.name`, so
depending on the user having git configured turns a missing setting into a crash on commit. A
constant identity also makes it obvious in `git log` which commits the tool wrote.

**Nothing is committed when nothing changed.** The snapshot is written, then git is asked
whether the working tree differs; if it does not, there is no commit. This matters more than it
sounds: the login payload republishes every deck on every launch, and without this check each
launch would produce a commit that records nothing.

**A save is dated by Arena, not by the moment it is read.** The log is read whole, and read
again on the next run, so the same saves arrive more than once. The check above does not make
that harmless. Take a session with two saves of one deck, v1 then v2, read again after v2 is
committed: v1 differs from the tree and is committed, then v2 is committed again — two commits
that undo and redo a change made once. And a commit dated when the tool ran would misplace
every match in v2, which goes to the commit in force at the match's timestamp (see below).

Every save already carries the instant it was made, in the `LastUpdated` attribute of the
request's `Summary`. So:

- The parser reads `LastUpdated` into the save. It is optional, like every field but `DeckId`
  and `Name` (see "Required and optional fields in a deck save").
- The commit is dated with that instant, author and committer alike, not with the clock at
  import time, and keeps Arena's offset. Converted to UTC or to the machine's zone, `git log`
  would show the player a time they never saw.
- A save older than the last commit touching that deck's file is skipped: it is already in the
  history. Git keeps whole seconds while Arena's dates carry a fraction, so both are compared as
  whole seconds: whole instants, not the seconds field alone.
- A save with the same date as that commit is skipped only if the deck already has a version with
  that date and the same snapshot. The date alone cannot decide, because **a rename keeps it**
  (see "Not every edit moves the date" in [player-log.md](player-log.md)). Every version with that
  date counts, not only the last: the login still holds the old name, so comparing with the last
  alone would commit the old name and then the new one again on every read. Until 2026-12-20
  equal dates were always skipped, and a rename was lost.

Two limits are accepted. A deck renamed A → B → A without touching its cards does not get the
second A, which is already there with that date. And the commit of a rename carries the date of
the last change of cards, the only one Arena gives.

Reading the same log twice then changes nothing, and the history's timeline is Arena's own.

A save without a usable `LastUpdated` is never skipped as old, since there is nothing to
compare; the writer still commits it only if the snapshot changed, dated with the clock at
import time. The attribute might be absent, empty, or the `0001-01-01` sentinel. Once
committed, that date is in git and does not move when the log is read again. While the tool is
running it is seconds late; only a first import of an old log puts it far off. No other date in
the log is a fallback. The marker line on each response carries one, but it is written in the
client's language and cannot be parsed reliably (see "Timestamps" in
[player-log.md](player-log.md#timestamps)).

**Commit dates do not follow the history.** A commit is dated when the save was made, not when
it was imported, so a child can be older than its parent. Importing a deck saved at 10:00 after
another deck's save from 11:00 produces exactly that, and it happens routinely. Anything that
walks a deck's history must therefore walk it in topological order, never by date. With
LibGit2Sharp 0.32, `repo.Commits.QueryBy(path)` sorts by date by default. On a history like this
it misses commits, and after a further commit to the same file it throws
`KeyNotFoundException`. Passing `new CommitFilter { SortBy = CommitSortStrategies.Topological }`
returns every commit, the newest in the history first. This applies to the importer's
"last commit of this deck", to listing versions, and to attributing matches in v2.

Within one deck the dates follow the history, because Arena saves a deck one save at a time.
The clock fallback is the one exception. On a first import of an old log, a save without a date
is dated now, and every later save of that deck in the same log is then older than it and gets
skipped. No save without `LastUpdated` has been seen yet, but the login has them: a deck whose
`LastUpdated` is the `0001-01-01` sentinel (two of the player's 81 on 2026-12-17) is seeded with
the time of the import. If that deck is also edited in the session of the first import, the
save is older than its seeded commit and skipped. Accepted on 2026-12-17: the two decks had not
been touched since 2023 and 2024. The alternative is dating them with `ServerTimeInternal`, the
moment of the login, which closes the gap but means parsing one more date, with nine decimals
`DateTimeOffset` does not accept.

On first run the repository does not exist, and the writer initialises it. On every later run,
and the app is restarted all the time, it opens the one already there and continues its
history. A first import is otherwise like any other: each deck of the login becomes its own
commit, dated by the `LastUpdated` of its summary, and each save after it another, so the
history starts from every deck the player has, each at its last edit, and an old log replays
what came after one save at a time. There is no single initial commit. It could carry only one
date, so every save in it would look as if it had been made at import time, and v2 would
attribute every earlier match to the wrong version.

One branch. No remote is configured by default — this is local, private history, and the deck
list plus its timestamps says a fair amount about what someone plays and when. It is a plain git
repository, so a user who wants a remote can add one; that should be their explicit decision.

#### The history on another machine

*Planned for after v1; decided on 2026-12-10.* Whether a first run starts a history or brings one
is decided by configuration, never guessed:

| On start | Then |
| --- | --- |
| The local repository exists | Open it, as now. |
| It does not, and a remote is configured | Clone it. |
| It does not, and no remote is configured | Initialise a new one, as now. |

The remote stays the user's explicit decision: nothing leaves the machine unless one is
configured. A remote is a place to bring the history from, not a promise of GitHub. It is a
GitHub repository for now, and could later be an account on a service of this project's own,
with nothing in this rule changing. Configuration is already needed for the manual log path, so
the remote goes in the same file.

A clone needs nothing else to carry on. Commits are dated by Arena, and the importer skips any
save its history already has, so the first import after a clone picks up where the
other machine stopped, with no duplicates.

What it has to get right:

- **A clone that fails must not fall back to `init`.** A fresh repository beside the remote one
  makes two histories with no commit in common, which cannot be merged in any useful way. That
  run commits nothing and the next one tries again; the saves are still in the log.
- **Two machines writing one history** need a fetch and an integration before each import, and a
  push after it. Each commit touches one deck's file, so a conflict needs the same deck edited
  on both machines with no sync in between.
- **Authentication.** LibGit2Sharp's native binaries are believed to ship without SSH, which
  would leave HTTPS with a token, stored safely. To be checked against 0.32 before any design.
- **Choosing between `init` and `clone` belongs to start-up**, not to writing a snapshot. It moves
  out of `SnapshotWriter` into a small piece of its own that hands the writer an open repository.

### Snapshots are deterministic plain text

One file per deck, named `{deck_id}.txt`. Cards are stored by their Arena id, not by name:

```
Name: Jeskai Stella-Copy
Format: Timeless

Deck
4 72308
1 86856
2 91482

Sideboard
2 70205
```

#### Stored by id, shown by name

The file records what Arena sent, and nothing derived from it. Names, sets and collector numbers
come from the card index (see [player-log.md](player-log.md#resolving-card-ids)) and are only
applied when a deck is *shown*: in a diff, in a listing, in an export. Three things follow:

- **A commit means the deck changed.** Had the file held names, it would also change whenever
  the *data* changed: an unknown card resolved once the index caught up, or a set code
  corrected. Each of those would enter the history as a change the player never made. With ids,
  the file only changes when the deck does — the one property a version history cannot do
  without.
- **Nothing is lost to a bad translation.** The id is the fact; the name is a reading of it. A
  wrong or stale reading is fixed where it is shown, and the history is left alone.
- **Capturing a save never depends on card data.** The file is written from ids alone. The only
  thing that needs names is the commit message, which falls back to the raw id for a card the
  index does not know, so no save is ever lost to a missing index or a network that is down.

The price is that the raw file does not read at a glance: `git diff` on its own shows numbers.
Showing the diff is part of v1 for exactly that reason. The data still outlives the tool, one
step removed: Arena ids are public, and Scryfall resolves any of them at `/cards/arena/{id}`.

#### Line by line

- **`Name:` always, then `Format:` always.** When the format is not known the line reads
  `Format: unknown` rather than being left out. A format is not a detail: the same list of cards
  can be legal in Timeless and not in Historic, so a reader must never take a deck with no
  format line for a deck where the format does not matter. An explicit `unknown` says something
  is missing; an absent line just looks like less information.
- **No date.** A timestamp inside the snapshot would change on every save, so every diff would
  contain a spurious line. The date belongs to the commit, which already records it properly.
- **`Deck` and `Sideboard` sections, both always written, even when empty.** A fixed structure
  keeps the rendering free of special cases. Both empty is a real snapshot: a deck just created
  in Arena is saved before it holds a card.
- **`Commander` and `Companion` sections before `Deck`, written only when they have cards.**
  That is where Arena's own export puts them. Written only with cards, every deck without them
  keeps the exact bytes it always had: adding the sections rewrote no snapshot of the history.
  A Brawl deck's commander is not counted in `Deck`; a companion is in `Companion` and, as
  Arena keeps it, in `Sideboard` too.

  ```
  Name: Dr Doom Historic Brawl
  Format: HistoricBrawl

  Commander
  1 104990

  Deck
  …
  ```
- **Sorted by id, numerically.** Arena promises no order in a save: if its order leaked into the
  file, saving an unchanged deck would make a commit. An id sorts without any card data, and as
  a number, since as text `100` < `86856` < `9`: sorting the formatted lines would pass with ids
  of equal length and fail on the first deck that mixes them. Alphabetical order, and any order
  by mana value, belong to the views, which have the names.
- **Repeated card ids are merged**, with their quantities summed, within each section. Whether
  Arena ever sends the same id twice is unverified, but if it does, `2 X` twice instead of `4 X`
  would make diffs that describe no real change. Two copies in the deck and one in the sideboard
  is a real build, not a repeated entry, and stays on both sides.
- **Exact bytes: UTF-8 without a BOM, `\n` line endings, and a final newline**, on every
  platform. `Environment.NewLine` is `\r\n` on Windows: using it would give the same deck two
  different files depending on where it was saved, and every line would show as changed. Without
  the final newline, git reports `\ No newline at end of file`, and the last line shows as
  changed whenever a card is added after it. The writer puts those bytes on disk unchanged: one
  that converted line endings or added a BOM on the way would undo what the format guarantees.

The `Name:` line is load-bearing, not decoration. Files are named by Arena's `DeckId`, which is
a UUID: it survives renaming a deck, which is exactly what is wanted, but it tells a human
nothing. The name inside the file is the only thing tying that UUID back to something
recognisable. It is also part of the deck's history: renaming a deck in Arena is a change, and
it shows up as one. Do not remove it on the grounds that the name is already known elsewhere.

The snapshot is deliberately a partial view. Arena also stores per-deck cosmetics — alternate
card art in particular — which no plain-text decklist format can express, and which this project
therefore does not preserve. That is a known limitation, accepted in exchange for a file format
anyone can read.

#### Reading a snapshot back

`SnapshotFormat.Parse(deckId, text)` turns a snapshot into a `Deck` again. The commit message
needs it to know what the deck was before, and listing versions, showing a diff and exporting
all start from it. The `DeckId` is not in the text, it is the file's name, so it is passed in.

It only ever reads what `Render` wrote, so it tolerates no variants: anything unexpected throws
`FormatException`. A broken file in the history is a bug, and must not be read as a smaller
deck. Three details keep `Parse(Render(deck))` equal to the deck:

- **`Format: unknown` reads as no format**, the way it was written.
- **The name is everything after `Name: `**, colons included: a deck can be called
  `Plan B: Reanimator`.
- **Numbers are read with the invariant culture**, as they are written.

Two more rules come from the optional sections. **`Commander` and `Companion` are read only when
they are there**, in that order and before `Deck`, and a header with no cards under it throws,
because `Render` never writes one. **A text that ends early throws too**: looking ahead for an
optional section must not read past the end.

**`Parse` does not check that a deck is legal.** A commander in a Timeless deck reads like any
other section. Arena saves decks it would not let anyone play, half built or holding a card
banned since, and those versions are as much the deck's history as the legal ones. The way in
records what Arena saved; legality is checked on the way out, when exporting.

#### The commit message

Each commit says what changed, with names — `+2 Lightning Bolt, -1 Counterspell` — so
`git log --oneline` is already a readable changelog of the deck.

**The deck before is the one committed at `HEAD`**, read with `SnapshotWriter.LastSaved`, not
the file on disk. The two should match, but a file edited by hand must not change what the
history says changed.

**Three pieces, and only the last one touches the network:**

- `DeckDiff.Between(before, after)` compares two decks: the name, the format, and per section
  each card's change in copies, `+2` or `-1`. Going from 2 copies to 4 is `+2`, the same as
  adding two new ones, and that is how it reads. Repeated ids are summed first, as the snapshot
  does. A first save has no deck before, and every card counts as added. It knows nothing of
  names or git, and showing the diff between two versions reuses it.
- `CommitMessage` turns a diff and the cards already resolved into text.
- `LogImporter` puts them together: for each save, the deck before, its diff, nothing more if
  the diff is empty, then the ids in the diff resolved through `CardLookup`, the message, and
  `SnapshotWriter.Save` with it. The writer only receives the text: it knows nothing of cards or
  networks, and its rule, a commit only when the file changed, stays as it is. The lookup is
  asynchronous, so the importer is too, and the CLI passes it the token of Ctrl+C.

**A first run waits for the card index.** With no index, the first commit waits for Scryfall's
bulk file and 17Lands' card list, and the CLI says `Downloading the card index…` so it does not
look stuck. That happens once. Not waiting would leave the first import, usually everything the
log holds, with raw ids for good, since commits already made are not rewritten. A download that
fails still commits, with raw ids: what never waits on the index is the save, not the clock.

**The format of the message:**

| Case | Message |
|---|---|
| Cards change | `+2 Lightning Bolt, -1 Counterspell` |
| Order | The commander, the companion, the main deck, then the sideboard. Within each, cards going up, then cards going down; within those, alphabetical by name, unknown ids last, by id |
| Sideboard | `+1 Duress (SB)`. A card moved to the sideboard shows twice: `-1 Duress, +1 Duress (SB)` |
| Commander, companion | `+1 Baron Helmut Zemo (commander)`, `+1 Lurrus of the Dream-Den (companion)`. A new companion also shows in the sideboard, where Arena adds it: `+1 Lurrus of the Dream-Den (SB)`, sorted there by name like any other card |
| Printings | The printings of a card are added up by name: `-1 Daxos (THB), +2 Daxos (MUL)` is `+1 Daxos, Blessed by the Sun` |
| Change of printing | Copies that stay the same in other printings: `Daxos, Blessed by the Sun (THB 9 → MUL 67)`. The set in capitals, the copies only when more than one, each side by set, then number: `(2 MAR 20 → OMB 20, OTP 18)`. It goes after the cards of its section, with its suffix: `Duress (XLN 105 → M21 96) (SB)`. Alone, it reads `Changed printings: Daxos, Blessed by the Sun (THB 9 → MUL 67)`; with any other change, there is no prefix |
| Unknown card | `+1 [arena:91482]` |
| New deck | `Created Esper Agent Blink (60 + 15)`, without listing the cards; `(60 + 0)` when it has no sideboard; a Brawl deck's commander counts in the main deck, as Arena counts it, so 59 cards and a commander are `(60 + 0)`, and a companion counts once, in the sideboard; `Created Esper Agent Blink (empty)` when it has no cards at all |
| Rename | `Renamed Esper Blink → Esper Agent Blink` |
| Change of format | `Format Historic → Timeless`; a format that was not known reads `unknown`, as in the snapshot |
| Several at once | Separated by `; `, in this order: name, format, cards |

The first line of a commit stays within about 72 characters, so `git log --oneline` does not
overflow. When the changes do not fit, it reads `12 changes: +4 Sheoldred, -2 Duress, …`, and the
body, after a blank line, lists every change, one per line. When they fit, there is no body.

The deck's name is not in the message: the commit already touches the deck's own file. In a
`git log` of the whole repository the decks mix, but that belongs to listing the versions of a
deck, where it will be decided.

#### Exporting a version

The export to Arena is one of the views, not the stored file. It renders a version in Arena's
import format:

```
About
Name Jeskai Stella-Copy [b8baeb7.8bcadbe]

Deck
4 Languish (JMP) 246
1 Sea Gate Restoration // Sea Gate, Reborn (ZNR) 76
2 Lightning Bolt (STA) 42

Sideboard
2 Disdainful Stroke (KTK) 37
```

- **The name is the one that version had**, not the deck's current name. A rename usually marks
  a change of plan: a land destruction deck that does not work loses its land destruction cards,
  and its name. Going back to the old version later, because a new card makes the old plan
  worth another try, means going back to the old plan, under its old name. Arena's import
  creates a new deck, and that is what this case wants: the old version comes back as a deck of
  its own, with a history of its own from there on.
- **After the name goes a mark** with the deck and the version it came from (see "Continuing a deck
  after a revert"). Together they take 64 characters at most, a length Arena was seen to keep. A
  longer name is cut and ends in `…`; the mark never is.
- **Cards are sorted by name** in each section. The snapshot sorts by id, which tells a reader
  nothing.
- **A deck with an unknown card is not exported.** Every line is written in Arena's format, which
  needs the card's name: Arena reads an id in its place as the name of a card, and the import fails
  (see [player-log.md](player-log.md#importing-a-deck)). A text nobody can import is of no use, so
  the export stops and names every card the index does not know.
- **A card without a collector number goes by its name alone**, `4 Chrome Mox`, without its set
  either. Those are the cards only 17Lands names (see
  [player-log.md](player-log.md#17lands-card-list)). Arena imports the line, and picks the
  printing.
- **The exact printing cannot be promised.** Arena may import a card in other printings than the
  one the line asks for (see [player-log.md](player-log.md#importing-a-deck)). The cards come
  back; their art may not. The history then shows changes of printing the player did not make.
  They are explained in the README instead of hidden: DTM cannot tell them from a new art the
  player chose.
- **Set codes come from Scryfall**, and for a few older sets they are not the ones Arena uses:
  Dominaria is `DOM` on Scryfall and `DAR` in Arena's own database. The export does not translate
  them, since it makes no difference: a list came back with the same ids with either code, and
  even with one that does not exist (see [player-log.md](player-log.md#importing-a-deck)).

The two examples are the same deck. Apart from `72308`, which Scryfall resolves to Languish,
the pairings of ids to cards in them are illustrative, and so is the mark.

Arena's import accepts the `About` section and keeps the name (see
[player-log.md](player-log.md#importing-a-deck)).

A list copied by selecting it in a terminal can lose lines, so the export puts the text on the
clipboard itself.

The export writes `Commander` and `Companion` sections before `Deck`, as Arena's own export does:
a companion Arena does not read as one comes back as one more card of the deck (see
[player-log.md](player-log.md#importing-a-deck)).

#### Checking a deck before exporting it

Not built yet; these are the decisions taken so far, on 2026-12-21.

**Legality is checked here, and only here.** The import records whatever Arena saved; what goes
back to Arena should be a deck it accepts, and the player should hear about it before pasting.
Whether a broken rule stops the export or only warns is open; either way old versions are judged
by today's rules.

**Two kinds of rules, and every rule sees the whole deck.** The rules of a deck's format, and the
condition of its companion if it has one. Neither can look at one section alone: a commander's
colour identity limits the companions that fit, and a companion's condition is checked against
the starting deck, which by rule 702.139 is the deck without its sideboard but with its commander
still in it. Lurrus rules out any commander of mana value 3 or more.

- **The format's rules are data, not code.** Arena publishes every format's at login, with the
  sizes, the banned cards and the copies allowed (see
  [player-log.md](player-log.md#getformats--the-rules-of-every-format-at-login)), keyed by its own
  name for the format. There are more Brawls than `Brawl` and `HistoricBrawl`, and names typed
  by hand would miss them.
- **A companion is a strategy of its own**, ten of them, fixed. Each checks its condition and
  nothing else: Lurrus the mana values of permanents, Jegantha the symbols of each cost, Yorion
  the deck's size against the format's minimum plus twenty. A banned companion, or one that
  cannot fit a format, is the format's rules' business: Yorion needs no case for Brawl, whose
  hundred cards are its minimum and its maximum.
- **The companion is in the sideboard**, Brawl included, and outside a Brawl deck's hundred
  cards.

**It needs card data the index does not keep:** mana value, the symbols of a cost, types,
colour identity. Scryfall has them all. Zirda, whose condition is an activated ability on every
permanent, has no field for it: only the rules text says, and reading it is fragile. Open.

**Arena's own verdict is the test oracle.** `IsCompanionValid` comes with each save; fixtures
taken from decks built in the client for each companion, saved once keeping the condition and
once breaking it, show what the checker must answer. Still to confirm there: that a companion
must fit the commander's colour identity, and that a best-of-one sideboard holds seven cards.

#### Continuing a deck after a revert

An import creates a deck with a new `DeckId`, and nothing Arena adds ties it to the original. For
going back to an old plan that is what is wanted; for undoing a change it cuts one history in
two. Guessing the origin from names or similarity fails on real decks. So **the export says it, in
the only field that survives the trip: the name**. Decided on 2026-12-20, when Arena was seen to
keep it whole. The export writes the mark already; reading it back, as described from here on, is
not built yet, and until then a marked deck is saved like any other, mark included:

```
Name Raph & Mike Reanimator [de9da4a.0a8424e]
                             deck    version
```

The mark is the short id of the deck and the short id of the version's commit. The commit alone
would identify both, but its id can change if the history is deleted and imported again, and the
deck's does not. The data itself is not in the mark: whoever reads it has the history.

| The mark names | The importer |
| --- | --- |
| a deck and one of its versions | links the new deck to it, from that version |
| only a deck it knows | links them, without a version of origin |
| nothing it knows, or more than one deck | treats it as a new deck, like a name without a mark |

- **The deck is always saved.** The mark only decides whether it is linked; skipping it would
  lose versions.
- **The mark is left out of the name that is saved**, so taking it off later in Arena is not a
  change. The link is recorded when the import is read and does not depend on the name after that.
- **Exporting without the mark** is how an old version comes back as a deck of its own.
- **The import says that the old deck is still in Arena**, where two copies are easy to confuse and
  count towards the deck limit. It is advice: deleting it there does not touch its history here,
  and keeping it breaks nothing.

How the link is kept:

- **Files are never merged.** Each deck keeps its `{deck_id}.txt`. A file versioned in the same
  repository records "this deck continues that one, from this commit"; listing and diffing follow
  the chain. No history is rewritten, and a wrong link is undone by deleting its line.
- **The original can stay alive.** Writing both decks to one file would interleave their saves,
  and the importer, which compares dates per file, would skip good ones.
- **A match belongs to the deck it was played with**; totals add up along the chain.

An import can change printings and the format: one line of `Reanimate` came back as three
printings, and Arena chose `Historic`. The first diff along the chain can therefore show a change
of format the player did not make; printings are grouped by name (see "The CLI, and every interface
after it").

This replaces a `dtm link <new> <original>` typed by hand, and suggesting the link by comparing
cards. Marking the name had been rejected as ugly; it is also the only way that needs neither a
guess nor a second command, and the mark can be removed. `link` would still serve a deck that was
imported without a mark, if that turns out to be needed.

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
never take down the watcher or corrupt an existing snapshot. One bad line costs one entry, not
the rest of the log, and the commonest bad line is not a format change at all: it is a line read
while Arena is still writing it, cut off halfway through its JSON or right after its `==>`.
Requests to other endpoints are skipped the same way, by moving on to the next line: every
launch logs several before the first save.

See [player-log.md](player-log.md) for the format itself.

### Required and optional fields in a deck save

Failing soft raises a sharper question: when a save arrives with a field missing, is the
entry still worth keeping? The answer turns on an asymmetry. A save that is dropped is gone for
good — the log is overwritten every session, so the cards that save changed can never be
recovered. A save kept with a gap only loses that one piece of information, and the gap shows.

- **Required: `DeckId` and `Name`.** Without the id there is no snapshot file to write to;
  without the name there is nothing to tie that UUID back to a deck a person recognises. A save
  missing either is skipped.
- **Required too: the `Deck` object and its `MainDeck` key.** Read as empty, a missing main deck
  would enter the history as the player removing every card, and the next good save as adding
  them all back. A main deck that is there and empty is kept: a deck just created is saved
  before it holds a card, and Arena sends the key with an empty list. The `Sideboard` is the
  other way round: missing, it reads as empty.
- **Optional: everything else, `Format` included.** The client never lets a player build a deck
  without a format, but that is not the case being guarded against. The case is a client patch
  that renames the attribute or moves it out of `Attributes`. Were `Format` required, that patch
  would make every save fail validation, and the tool would keep running while recording
  nothing — a failure nobody notices until they reach for a version that was never written.
  Kept optional, every save is still captured, and the breakage shows up as `Format: unknown`
  in the snapshots.

A missing optional field should still be reported, so that a format change is noticed rather
than absorbed. How a snapshot renders an absent format is `SnapshotFormat`'s decision, not
the parser's; it writes `Format: unknown` (see the snapshot format above).

### Filesystem watching needs a fallback

`FileSystemWatcher` uses inotify on Linux, and writes made from inside a Wine prefix may not
produce events that reach it. A polling fallback — compare size and mtime every few seconds —
is cheap and removes a failure mode that would otherwise be very hard for a user to diagnose.

### Watching in the background

*Decided on 2026-12-20, not built yet.* Watching will be a command, `dtm watch`, and it runs like
any other program: in the foreground, until it is stopped.

- **It starts with an import**, the same one `dtm import` does, and only then begins to watch. That
  picks up what was saved while it was not running, and repeats nothing, because the import skips
  what the history already has.
- **It does not have to be instant.** The log keeps every save of its session, not only the last
  one, and the session before stays in `Player-prev.log`. A save made in between is lost only if
  Arena starts twice with no import in the meantime. Then the deck still comes back with the next
  login, but as it is by then, without the versions in between.
- **Running in the background is the system's job.** Each one already has a way to start a program
  when the user logs in: a systemd user service on Linux, a scheduled task or the Startup folder on
  Windows, a launch agent on macOS. Turning `dtm` into a service of its own would mean writing that
  three times.
- **Starting at login is offered by the installer, never assumed.** The program reads another
  program's files and stays resident, so the user says yes first. All three are set up for the user
  and not for the machine, so none needs administrator (see *No elevated privileges, ever* below).
- **Uninstalling removes the automatic start and never the history.** The history is the user's
  decks, not part of the program.

Two things are still open. One is whether the installer writes those entries itself or calls a
command such as `dtm autostart on`, which would also serve whoever downloads the binary alone, and
the desktop UI. The other is what happens when `watch` and an `import` run by hand write to the
repository at the same moment: the CLI does not handle that error today.

### Reading a file Arena is writing

`FileLogSource` opens the log with `FileShare.ReadWrite | FileShare.Delete`. Arena holds
`Player.log` open for writing while it runs, and a reader that does not let others write cannot
open it at all: `File.ReadLines` fails there. On launch Arena renames the last session's log to
`Player-prev.log`, and a reader that refused the rename would be what stops it. Windows enforces
both; Linux and macOS do not, so on those the tests pass either way.

The rest of what it guarantees:

- **A last line without its newline is still a line.** Arena may be halfway through writing when
  the log is read; dropping that line could drop the save it carries.
- **`\r\n` is read as a line ending.** Arena on Windows writes CRLF, and a `\r` left at the end
  of a line would end up inside the JSON the parser reads.
- **UTF-8.** Card and deck names are not ASCII: "Æther", "Lim-Dûl", "Jötun".
- **The file is closed as soon as reading stops**, also when the caller stops early, as `First()`
  does, rather than left to the garbage collector. A handle left open would be held for as long
  as the app runs.
- **A missing log is `FileNotFoundException`**, never an empty read. Read as empty, a wrong path
  would look like a session with no saves, and the user would never know.

### The CLI, and every interface after it

The CLI and the desktop UI are both consumers of the core, side by side. The UI never runs the
CLI and reads its output: any change to a printed line would break it, and errors would arrive
as text instead of typed exceptions. So the rule for any interface is that it only translates —
arguments or clicks into calls on the core, results into text or windows. Anything else it
would do is logic, and logic goes in the core, where it has tests and the next interface gets
it for free.

That keeps the CLI thin enough to go without tests of its own: what it could get wrong lives in
the core. It is checked by running it against a real log.

Arguments are read with **System.CommandLine**, Microsoft's parser. Two options could be read by
hand, but the CLI has four commands (`import`, `list`, `diff`, `export`), and the library brings
`--help`, validation and error messages that would otherwise be written and kept up by hand.

The first command is `import`:

```
dtm import [--log <path>] [--repo <path>]
```

1. **Find the log.** `--log` is the locator's configured path, until a configuration file exists
   to hold it. Nothing found exits with code 1 and says how to pass `--log`.
2. **Read the session before, then this one:** `Player-prev.log`, when it exists, then
   `Player.log`, in the order the core gives (see "Locating the log").
3. **Import** each into the repository. `--repo` overrides the default location (see "The
   repository: where it lives and how it is organised"); it is also how a first run against a
   real log is tried without touching the real history.
4. **Report** how many commits each file produced and, under that, one line per commit, and exit
   with 0. Without `--repo`, it also says where the history is: the user did not choose that
   place, and needs it to open the history with `git` or to back it up.

```
Player-prev.log: 0 commits
Player.log: 1 commit
  8334138 DTM import test (name changes)  Renamed DTM import test → DTM import test (name changes)
```

Each line has the short id, the name the deck has in that save, and the first line of the commit's
message. The id is the one `list` and `diff` take, so the next command can be typed from it. A
first import prints a line for every deck too: it happens once, and shows what was found.

A `--log` that names no file fails where the log is read, with `FileNotFoundException`, or with
`DirectoryNotFoundException` when its folder does not exist either. The second does not derive
from the first, so the CLI catches both, reports the path as the user wrote it, and exits with
code 1.

The second is `list`, which only reads:

```
dtm list [<deck>] [--repo <path>]
```

| `<deck>` | Shows | Exit code |
| --- | --- | --- |
| not given | every deck, the most recently saved first | 0 |
| matches one deck | its versions, the newest first | 0 |
| matches several | the candidates with their ids, on stderr | 1 |
| matches none | that nothing matched, on stderr | 1 |

**A deck is found by part of its name, ignoring case, or by the start of its id.** Nobody
remembers an id, but names repeat: the player has an `Esper Agent Blink` and three numbered
copies of it, and only the id tells apart two decks whose names contain the same text.

**Several matches is a failure, although something was found.** The exit code says whether the
command did what it was asked, and it was asked for the versions of one deck. Picking one would
be a guess, and a script that read 0 would carry on without knowing which deck it had. A list
with no decks at all is not a failure: the history is empty, and the command says to import
first.

**Versions are numbered from 1, the oldest**, although the list shows the newest on top. The
number is not stored anywhere: it is the commit's position in the deck's history. Counting from
the oldest means a new version never renumbers the others, so a number can be handed to `diff`
and `export`. Dates are shown as Arena wrote them, not converted to the machine's zone.

`DeckHistory` does the reading, apart from `SnapshotWriter`: the writer creates the repository
when it is missing, and asking what is in the history must not.

The third is `diff`, which finds its deck as `list` does, with the same messages when it cannot:

```
dtm diff <deck> [<from> [<to>]] [--repo <path>]
```

| Numbers given | Compares |
| --- | --- |
| none | the last two versions: the latest change |
| `<from>` | that version with the last one: everything since |
| `<from> <to>` | the first with the second |

```
$ dtm diff raph 1 2
Raph & Mike Reanimator · 1 → 2
Deck
+1 Mana Drain
-1 Show and Tell
```

**The order matters.** It always reads from the first version to the second, so `dtm diff raph 2 1`
lists what to do in Arena to go back from 2 to 1. Going back by hand is what the diff is for, and
it needs no option of its own.

**Printings of a card are added up, by name.** Arena's id belongs to a printing, so swapping a
Counterspell for another with different art is `-1` and `+1` of the same card to `DeckDiff`, and no
change to whoever plays the deck. `NamedChange.From` adds them up and drops what comes to zero.
Adding by name is safe because a name is a card's identity in the rules, and the index holds every
name in English. The snapshot still keeps the exact printing.

**A change of printing is still shown**, after the cards of its section, as in the commit message:
`Duress (XLN 105 → M21 96)`. `PrintingChange.From` gathers the cards whose copies stay the same
and whose printings change. A new art is a change the player made, and going back by hand means
picking the old one again, so it is not hidden. A card that also changes copies shows only its
copies: `-1 Daxos THB, +2 Daxos MUL` is `+1 Daxos, Blessed by the Sun`. A printing without a
collector number shows only its set: `Reanimate (MAR → OTP 18)`.

**Each section is added up apart.** Moving a card to the sideboard is `-1` in one and `+1` in the
other: added together they would cancel out, and the change would disappear. A section without
changes is not shown. `Commander` and `Companion` come first, as in the snapshot, and a new
printing of the commander alone is a change of printings like any other. A new name or format
goes above the cards, as in the commit message.

**A version that does not exist is a failure**, on stderr and with exit code 1, and so is asking for
the latest change of a deck with one version. Comparing a version with itself is not: it says
`No changes.` and exits with 0, because the command did what it was asked.

`DeckHistory.DeckAt` reads a deck as it was in a version, by the number `list` shows. `diff` never
writes to the history, but a card the index does not know can make it download the index again,
under the same limit as an import.

The fourth is `export`, which finds its deck in the same way:

```
dtm export <deck> [<version>] [--print] [--repo <path>]
```

| Case | Says | Exit code |
| --- | --- | --- |
| copied | the deck, and which version of how many | 0 |
| `--print` | nothing but the deck, on stdout | 0 |
| no such version | that the deck does not have it | 1 |
| cards the index does not know | the id of each one | 1 |
| the clipboard cannot be used | to try `--print` | 1 |

**Only the deck goes to stdout, and only with `--print`.** Every message goes to stderr, so the deck
can be sent to a file or to another program as it is.

**The clipboard is the system's own command**: `clip.exe` on Windows, `pbcopy` on macOS, and on
Linux `wl-copy` under Wayland or `xclip` elsewhere. .NET has no clipboard outside its desktop
frameworks, and one of those is a lot to carry for one call. `clip.exe` gets UTF-16 with its byte
order mark, the only way it recognises Unicode.

### Releases are self-contained executables

`scripts/package.sh <version>` publishes the CLI for `linux-x64`, `win-x64` and `osx-arm64`, all from
one machine, and leaves an archive of each in `dist/`. Each carries the .NET runtime and libgit2 in
one file. That makes for a download of about 30 MB, in exchange for asking a player to install
nothing.

### Testing: xUnit, and nothing else

No assertion library, no mocking framework. `Assert.Equal` is sufficient, and the only real
external dependency is the filesystem, which is covered by the small `ILogSource` seam and a
hand-written fake.

**Every test is arrange, act, assert**, three blocks split by blank lines and never labelled. The
act is one line with its result in a variable of its own (`var located = ...`), and a test that
passes by not throwing says so: `Assert.Null(Record.Exception(...))`. There are no comments
inside a test. What a comment would explain, a name says instead — `doubleClick`, `withoutZone`
and `justCreated` are saves, `UnderLutris(UserName)` is a path — and the reason behind a case
lives here, in [player-log.md](player-log.md) or in the fixtures' README, where each test class
points in its XML doc. A test that needs a reason not written down yet adds it to the docs, not
to itself: a comment is read only by whoever opens that test, and goes stale without failing.
Helpers can carry an XML doc, since a name cannot always say why a helper exists.

FluentAssertions is specifically avoided: it moved to a commercial license at v8, which does
not belong in an MIT repository. If an assertion library ever becomes genuinely useful,
Shouldly and AwesomeAssertions are free alternatives.

### No elevated privileges, ever

Deck Time Machine reads a file the user already owns, writes into the user's own data directory,
and configures no remote unless the user gives one. It never needs administrator or `sudo`, and no future feature gets to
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
| Card metadata from Scryfall in v1 | Mana values and colours, a network dependency and a cache, in exchange for sorting by mana curve. Not worth it yet. Names, sets and collector numbers are another matter: the card index takes them from Scryfall in v1, and from 17Lands the names and sets of the ids Scryfall lacks. |
| Writing decks back into Arena | Impossible without modifying or automating the client, which is the line this project does not cross. |
| A generated index file in the deck repo | Proposed to make a directory of UUID-named files browsable. It would be regenerated on every commit, so every commit would touch two files and `git log --stat` would fill with noise — a derived artefact under version control, to solve a problem the `Name:` line already solves. |
| One repository per deck | 78 `.git` directories to store 78 small text files, and no global timeline. Path-filtered history gives the same per-deck view from one repo. |

## Working rules

- Simple and readable beats clever. This repository is public and part of a portfolio; the code
  is meant to be read.
- Build the smallest thing that solves the real case, then extend.
- Real fixtures beat invented ones. The parser is only trustworthy against log fragments that
  actually came out of the game.
