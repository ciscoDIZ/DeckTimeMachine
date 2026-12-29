# Roadmap

## Where the project is

Step 0 is done: real log fragments are captured and kept as test fixtures. The core can find
Player.log, at a path it is given or where each platform keeps it, tell which files to read and
in what order, read them while Arena holds them open, parse each deck save out of them, and
commit the saves its history does not have yet, each dated when it was made in Arena. Each commit
says what changed, with card names from Scryfall's index: `+2 Thoughtseize, -1 Reanimate`.
Nothing watches the log yet, and there is no configuration to hold a manual path. `dtm import`
does all of that from the command line, and reports which decks it committed and what changed.
`dtm list` shows the decks and their versions, `dtm diff` what changed between two of them, and
`dtm export` copies one to the clipboard for Arena to import.
A Brawl deck's commander and a deck's companion are recorded too, each in a section of its own.

## Step 0 — capture real logs (done)

Captured on 2026-09-07 from Arena under Steam/Proton on Linux, with **Detailed Logs** enabled
and a deck save in the session. The fragments live in `tests/MagicDiff.Tests/Fixtures/`; their
provenance, and exactly how they were trimmed, are in that directory's README.

This was blocking for a reason: without fixtures there is no way to write the parser, and no
way to test it. Further fixtures follow the same rules — real bytes only, trimmed by hand, by
deletion only, to the smallest fragment that still reproduces the real structure. Full logs
stay out of the repository — they are large and carry account identifiers.

## v1 — capture, list, diff

The minimum that is actually a product. Without the diff there is no product at all.

- [x] Locate the log (`ILogLocator`, per-platform probing, a manual path passed in)
- [ ] Read the manual log path from configuration
- [x] Read the log (`ILogSource`, `FileShare.ReadWrite`)
- [x] Read `Player-prev.log` before `Player.log`, so saves from a session the tool missed are
      not lost when Arena rotates the log
- [x] Say which decks an import committed, by id, not only how many commits it made
- [ ] CLI `watch`: import, then watch the log for new saves (watcher with polling fallback)
- [ ] Offer to start `watch` at login when installing, and undo it when uninstalling (see
      [architecture.md](architecture.md#watching-in-the-background))
- [x] Extract deck update entries and parse them into a deck model
- [x] Write deterministic plain-text snapshots, one file per deck, cards stored by Arena id
- [x] Build the card index from Scryfall bulk data, to show ids as names
- [x] Commit each save not yet in the history, dated by Arena's `LastUpdated`
- [x] Accept a `LastUpdated` ending in `Z`, which is how imports write it
- [x] Read `StartHook` under its current names (`DecksInternal`, `DeckIdInternal`), skipping the
      responses without cards, for the initial import
- [x] Generate each commit's message from the diff (needs the card index)
- [x] List the versions of a deck
- [x] Show the diff between two versions — the primary way back, since applying a couple of
      changes by hand keeps the same deck and one continuous history
- [x] Keep a Brawl deck's commander and a deck's companion in the snapshot, written only when
      there is one, so the files of every other deck stay as they are
- [x] Copy an old version to the clipboard in Arena's import format — the blunt rollback, for
      when a deck has drifted too far to patch by hand
- [x] Mark the name of an exported deck with the deck and the version it came from
- [x] Name the cards Scryfall has no Arena id for, from 17Lands' card list
- [x] CLI `import`: find the log, read the session before and this one, commit what is new
- [x] CLI `list`: the decks, or the versions of one, found by name or id
- [x] CLI `diff`: what changed between two versions, or how to go back
- [x] CLI `export`: a version to the clipboard, or to the terminal with `--print`
- [x] Package self-contained executables for Linux, Windows and macOS
- [ ] Try it on Windows and macOS

Explicitly **not** in v1: mana curve sorting, any GUI, any card metadata beyond what a decklist
line needs (name, set, collector number), match results.

## v1.1 — a better way back

v1 is closed to new ideas since 2026-12-22: they come here, unless v1 would be wrong without them.

- [ ] Link a reimported deck to the one it came from, by the mark the export leaves in its name
      (see [architecture.md](architecture.md#continuing-a-deck-after-a-revert))
- [ ] List the decks whose name has a mark that is not linked to anything
- [ ] Find out how Arena chooses the format of an imported deck: the text cannot say it, and a
      linked deck would show a change of format nobody made (see
      [player-log.md](player-log.md#importing-a-deck))
- [ ] Remind the player of the deck's format when exporting it
- [ ] Check a deck against its format and its companion before exporting it (see
      [architecture.md](architecture.md#checking-a-deck-before-exporting-it))
- [ ] Refuse to export an empty deck, which today comes out as a name and nothing else
- [ ] Put the lands together at the end of an export; needs each card's type in the index
- [ ] Take a version by its commit's short id, not only by its number, in `diff` and `export`. An
      id made only of digits reads as a number today

## v2 — did the change actually work?

The same log records match results. Attributing matches to deck versions answers the question
Arena cannot: not just what you changed, but whether it helped.

- [ ] Parse match results from the log
- [ ] Attribute each match to the version that was live when it was played
- [ ] Win rate for the deck as a whole, and per version

**Attribution comes free from git.** A match played at 21:40 belongs to whatever version was
current at 21:40 — that is, the last commit before that timestamp. The history already orders
time; no cross-references need to be stored.

### Presentation rules

These are product decisions, not implementation details. Getting them wrong makes the feature
actively harmful — a user who cuts a good card because of noise is worse off than one who never
saw a number.

- **Always show the raw win–loss record next to the percentage.** `7–5` is honest about its
  size in a way `58%` is not.
- **Always show a confidence interval** (Wilson score — the standard for small-sample
  proportions, a few lines of code, no dependency). The interval is what lets a user compare two
  versions and correctly conclude *"these are indistinguishable"* when the ranges overlap.
- **Never rank versions by win rate, and never label one "best".** That is where noise
  disguises itself as a conclusion.
- **The deck-wide percentage is an anchor, not a baseline.** It *contains* every version, so a
  version is partly being compared against itself. Label it accordingly.
- **Say what a win rate actually measures.** Rank, the week's metagame and play skill are all in
  that number alongside the cards. A version played a month ago faced a different field.

## Later

Roughly in order of expected value, not committed to:

- **The history on another machine** — first in line once v1 is closed. A configured remote is
  cloned on a first run, and fetched before and pushed after each import; with no remote,
  nothing changes. The rule and its traps are in
  [architecture.md](architecture.md#the-history-on-another-machine).
- **A small web view and API** — an idea, not a plan: a separate project, in any language, that
  reads the history from its remote. The snapshot format would become its contract.
- **`link` by hand** — for a deck imported without the export's mark that does continue another.
- **Odds of assembling the pieces, per turn** — to compare versions of a deck without match
  noise. The user declares recipes, such as `Entomb + (Reanimate | Persist)`, kept outside the
  snapshot and applied to every version; several recipes for one goal count as "at least one",
  never as a sum. It starts as an exact formula over the cards seen. Adding lands and colours
  (Monte Carlo) comes only if that falls short. Playing the game out is out of scope: the
  decisions depend on the opponent, and the number would measure the pilot as much as the deck.
  It must say what it leaves out: mana, card selection and mulligans.
- **Flag banned and restricted cards** — mark a version whose deck breaks its format's current
  rules, such as four copies of a card Timeless restricts to one. Arena logs every format's rules
  at login (`GetFormats`), but by `TitleId`, which only Arena's own card database maps to the
  ids in a deck; reading that database would reopen the decision of 2026-12-04. Scryfall's
  `legalities` need no new source but have no Explorer. Which route is still open; see
  [player-log.md](player-log.md#getformats--the-rules-of-every-format-at-login). The export
  needs the same rules before copying a deck, and they vary along more than one axis: size,
  copies, a sideboard of fifteen or, in best of one, of seven (to be confirmed in the client), a
  commander. Small rules combined per format are the idea to try first, rather than one class
  per format.
- **Collector numbers for the cards 17Lands completes** — known debt, perhaps not worth paying. A
  card whose id only 17Lands has comes without its number, so it is exported by name alone. That
  is enough: Arena picks the printing itself, and accepted a set and a number that
  do not exist as if they were right (see [player-log.md](player-log.md#importing-a-deck)). What
  is left to gain is showing the number in a change of printing. Scryfall does have many of those
  cards, only without an `arena_id`: they would be matched by name, with the set just to choose
  among printings.
- **Manual checkpoints** — name a version you want to come back to, stored as a git tag.
- **Avalonia desktop UI** — once the core logic is solid. Never before.
- **Richer diff presentation** — additions, removals and quantity changes rendered distinctly.
  Still undecided: a before/after mana curve, which would pull in Scryfall and a local card
  cache. Worth it only if the diff genuinely reads better with it.
- **Native AOT** — deferred; trimming across Avalonia and LibGit2Sharp is a fight with little
  payoff.

## Open questions

To be settled against a real client, not by reasoning — each answer should come with a fixture
that shows it.

- **Does importing produce a new `deck_id`?** Answered on 2026-12-03: yes, and the save says
  `"Imported"` without saying from what (see [player-log.md](player-log.md#importing-a-deck)).
  It forks, which is what going back to an old plan wants; for the rest, the export marks the
  name (see [architecture.md](architecture.md#continuing-a-deck-after-a-revert)).
  The fixture is `deck-import-v3.log`.
- **Which source for the card index, Scryfall or Arena's own database?** Settled on 2026-12-04:
  Scryfall (see [player-log.md](player-log.md#arenas-own-card-database)), completed since
  2026-12-23 with [17Lands' card list](player-log.md#17lands-card-list). Still open: how many
  ids of a real library each one resolves, to know what Arena's set codes would be worth. Either
  way the index is a small JSON file loaded into a dictionary: a database of our own is more
  than one lookup by id needs.
- **Can a match be attributed to a specific deck in the log?** Very likely — 17Lands does deck
  and match correlation — but unverified. The whole of v2 rests on it.
- **How many games before a percentage is worth showing at all?** Even with the interval
  displayed, there is probably a floor below which the number is just noise with decoration.

## Known hard limits

- **No writing back into Arena.** No external program can push a decklist into the client, and
  automating the client is out of bounds for this project. The clipboard path is the ceiling.
- **The log format is not stable.** It will break on some future Arena patch. The design
  assumption is that it breaks, not that it might.
