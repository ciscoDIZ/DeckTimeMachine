<img src="docs/logo.svg" alt="" width="128">

# Deck Time Machine

Version control for your MTG Arena decks, while you are still building them.

> **Status: alpha, run from source.** Importing your decks from Arena's log, listing their
> versions and showing what changed between two of them work today, from the command line. Copying
> an old version to the clipboard and watching the log are next: see
> [docs/roadmap.md](docs/roadmap.md).
> Developed and tested on Linux; Windows and macOS are supported in the code but not yet tried.

## The problem

MTG Arena's deck builder has no undo across sessions. You tune a deck over a week — swap a
creature, cut a land, try a different sideboard — and there is no way to see what it looked
like on Tuesday, or to get back to it. The deck you liked three iterations ago is gone.

Arena keeps no history. So Deck Time Machine keeps it for you.

## How it works

Arena writes a local debug log (`Player.log`). Every time you *save* a deck in the deck
builder, the client logs the full decklist. Deck Time Machine reads that file, and for each
save it writes the deck out as a plain-text snapshot and commits it to a local git repository.
For now you run the import yourself, and Arena only keeps the log of the current session and the
one before: import before starting Arena twice.

```
save in Arena  ->  Player.log line  ->  snapshot file  ->  git commit
```

That gives you, for free and without inventing anything:

- a full, dated history of every deck you have edited,
- a real diff between any two points in time (`+2 Lightning Bolt`, `-1 Counterspell`),
- storage that is just text files in a git repo you own, in a format you can read and
  resolve without this tool.

Snapshots look like this — one file per deck, cards stored by their Arena id:

```
Name: Boros Aggro
Format: Standard

Deck
4 72308
2 86856
...
```

The ids are what Arena sends, so a snapshot only changes when the deck does. Names are filled in
when a version is shown or exported, from a local index built from Scryfall's public data and
completed with 17Lands'.

## Going back

Deck Time Machine cannot write a decklist into Arena. Nothing outside the client can: there is
no external write path, and faking input into the game is off the table (see
[Legal](#legal-and-fair-use)). That is a limit of the platform, not a missing feature here.

So there are two ways back, and the blunter one is not the better one:

**Apply the diff by hand.** Deck Time Machine tells you exactly what changed — *you cut 2
Lightning Bolt and added 1 Counterspell* — and you make those two changes in the deck builder.
It is a few clicks, it keeps the same deck, and your history stays a single continuous line.
This is the intended path, and in practice it is what you want: deckbuilding regret is almost
always about a couple of specific cards, not about restoring a whole 75.

**Revert to the clipboard.** For a wholesale rollback, Deck Time Machine puts the old list on
your clipboard in Arena's import format and you press Import in the client. It is one button —
but Arena's import creates a *new* deck rather than overwriting the current one, so this forks
your history: the imported deck starts its own timeline, under the name that version had.

**The art may change on the way.** When Arena imports a deck it can swap a card for another
printing of the same card, whatever the list asks for. The deck plays the same, but your history
may show changes of printing you did not make, such as `Reanimate (MAR 20 → OTP 18)`. To get your
art back, set a default printing for the card in Arena and use the deck builder's button to apply
styles.

Use the diff when you can. Use the clipboard when the deck has drifted too far to patch by hand.

## Planned: which version was actually good

The same log records match results. Attributing each match to the deck version that was live
when it was played turns the history into something Arena itself cannot give you — not just
*what* you changed, but whether it worked.

This is planned, not built. Win rates will be shown for the deck as a whole and for each
version, always with the raw win–loss record and a confidence interval alongside the
percentage:

```
Boros Aggro                31–24   56%  ├────────┤ 43–69%
  v4 (current)             7–6     54%  ├──────────────┤ 29–77%
  v3                       9–6     60%  ├─────────────┤  36–80%
```

The interval is the point. Twenty games cannot tell a 60% deck from a 40% one, and a bare
percentage hides that; a percentage with its margin shows you, at a glance, when two versions
are indistinguishable. A win rate also measures your rank, the week's metagame and how well you
played — not only the cards you changed. See [docs/roadmap.md](docs/roadmap.md).

## Requirements

- MTG Arena, with **Detailed Logs (Plugin Support)** enabled
  (Options -> Account -> Detailed Logs). It is off by default, and without it the log does
  not contain full decklists.
- .NET 10 runtime, on Linux, Windows or macOS.

No git installation is required — versioning is done in-process through libgit2.

## Usage

There are no packaged builds yet, so run it from the source, with the .NET 10 SDK. Import what
the log holds, then look at your decks:

```
dotnet run --project src/MagicDiff.Cli -- import
dotnet run --project src/MagicDiff.Cli -- list
```

`import` says which decks it saved and what changed in each. Give `list` part of a deck's name, or
the start of its id, to see that deck's versions:

```
$ dotnet run --project src/MagicDiff.Cli -- list raph
Raph & Mike Reanimator · Timeless
  2 2026-12-17 09:38 6428d15 +1 Mana Drain, -1 Show and Tell
  1 2026-12-17 09:33 0a8424e Created Raph & Mike Reanimator (60 + 15)
```

`diff` shows the last change of a deck, or what changed between two of those numbers. The order
matters: from 2 to 1, it tells you what to change in Arena to go back.

```
$ dotnet run --project src/MagicDiff.Cli -- diff raph 2 1
Raph & Mike Reanimator · 2 → 1
Deck
+1 Show and Tell
-1 Mana Drain
```

### Known limitations

- **Alternate card art is not recorded.** Arena keeps it with the deck, but no plain-text
  decklist can carry it, so going back to a version brings back its cards, not their art.

## Documentation

- [docs/architecture.md](docs/architecture.md) — how the code is laid out and why it is that way.
- [docs/player-log.md](docs/player-log.md) — everything known about Arena's log format, and how
  this project reads it.
- [docs/roadmap.md](docs/roadmap.md) — scope of v1 and what comes after.

## Legal and fair use

Deck Time Machine only reads a log file that the game already writes to your own disk, and only
when you have turned that logging on yourself. It never modifies the game client, never injects
into it, never automates play, and never talks to Wizards' servers. This is the same approach
used by long-standing third-party tools such as 17Lands and Untapped.gg.

Deck Time Machine is unofficial Fan Content permitted under the
[Fan Content Policy](https://company.wizards.com/en/legal/fancontentpolicy). Not
approved/endorsed by Wizards. Portions of the materials used are property of Wizards of the
Coast. ©Wizards of the Coast LLC. *Magic: The Gathering* and *MTG Arena* are trademarks of
Wizards of the Coast LLC.

Card names, sets and collector numbers come from [Scryfall](https://scryfall.com). The names and
sets of the cards it has no Arena id for come from the public data sets of
[17Lands](https://www.17lands.com/public_datasets), licensed under
[CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Neither endorses this project.

## License

MIT — see [LICENSE](LICENSE).
