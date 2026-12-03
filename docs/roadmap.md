# Roadmap

## Where the project is

Step 0 is done: real log fragments are captured and kept as test fixtures. The core can find
Player.log, at a path it is given or where each platform keeps it, read it while Arena holds it
open, parse each deck save out of it, and commit the saves its history does not have yet, each
dated when it was made in Arena. Nothing watches the log yet, there is no configuration to hold
a manual path, the commit messages do not say what changed, and there is no application.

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
- [ ] Read `Player-prev.log` before `Player.log`, so saves from a session the tool missed are
      not lost when Arena rotates the log
- [ ] Watch the log for new saves (watcher with polling fallback)
- [x] Extract deck update entries and parse them into a deck model
- [x] Write deterministic plain-text snapshots, one file per deck, cards stored by Arena id
- [ ] Build the card index from Scryfall bulk data, to show ids as names
- [x] Commit each save not yet in the history, dated by Arena's `LastUpdated`
- [ ] Generate each commit's message from the diff (needs the card index)
- [ ] List the versions of a deck
- [ ] Show the diff between two versions — the primary way back, since applying a couple of
      changes by hand keeps the same deck and one continuous history
- [ ] Copy an old version to the clipboard in Arena's import format — the blunt rollback, for
      when a deck has drifted too far to patch by hand
- [ ] CLI `import`: find the log, read the session before and this one, commit what is new
- [ ] CLI covering all of the above

Explicitly **not** in v1: mana curve sorting, any GUI, any card metadata beyond what a decklist
line needs (name, set, collector number), match results.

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

- **Does importing produce a new `deck_id`?** Arena's import creates a new deck rather than
  overwriting. If the id differs, a clipboard revert forks the history and Deck Time Machine
  will track the result as a separate deck. Current position: let it fork, and document it.
  Stitching histories back together by name or list similarity is guesswork, and guessing wrong
  corrupts the exact thing the user came here to protect.
  It is also what the main use of a revert wants: going back to an old plan, under the name
  that version had, as a deck of its own from there on (see
  [architecture.md](architecture.md#exporting-a-version)).
- **Can a match be attributed to a specific deck in the log?** Very likely — 17Lands does deck
  and match correlation — but unverified. The whole of v2 rests on it.
- **How many games before a percentage is worth showing at all?** Even with the interval
  displayed, there is probably a floor below which the number is just noise with decoration.

## Known hard limits

- **No writing back into Arena.** No external program can push a decklist into the client, and
  automating the client is out of bounds for this project. The clipboard path is the ceiling.
- **The log format is not stable.** It will break on some future Arena patch. The design
  assumption is that it breaks, not that it might.