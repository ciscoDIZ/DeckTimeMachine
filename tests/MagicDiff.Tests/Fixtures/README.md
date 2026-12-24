# Fixtures

Real fragments of `Player.log`, captured from a running client, and of Scryfall's bulk data.
Invented fixtures are not accepted here: a parser is only trustworthy against bytes its source
actually produced.

**Provenance.** MTG Arena on Linux (Steam/Proton, app id 2141910), Unity build `6000.3.14f1`,
captured with **Detailed Logs (Plugin Support)** enabled: `deck-upsert-v3.log` on 2026-09-07,
`deck-import-v3.log` on 2026-12-03, `start-hook-v3.log` on 2026-12-17 and
`deck-upsert-brawl-v3.log` on 2026-12-21. No file contains
account identifiers — the payloads were checked for e-mail addresses and for `playerId`,
`accountId`, `userId`, `personaId`, `screenName` and `displayName` fields, and have none.

| File | Contents |
| --- | --- |
| `deck-upsert-v3.log` | **Verbatim, unmodified.** Lines 160-168 of a session in which one deck was edited and saved. |
| `deck-import-v3.log` | **Verbatim, unmodified.** Lines 267-271 of a session in which one deck was imported from the clipboard. |
| `deck-upsert-brawl-v3.log` | **Verbatim, unmodified.** Lines 724-731 of a session in which a Brawl deck was imported, then renamed. |
| `start-hook-v3.log` | A real `StartHook` response and the save after it, **reduced by deletion only**. |
| `scryfall-default-cards-sample.jsonl` | 12 whole lines of Scryfall's `default_cards` bulk file, **verbatim, in their original order**. |
| `scryfall-bulk-data-default-cards.json` | The `default_cards` entry of Scryfall's bulk listing, **verbatim, unmodified**. |

## `deck-upsert-v3.log`

One `DeckUpsertDeckV3` round trip — the event this project is built on — surrounded by the
`Client.SceneChange` entries and the plain Unity noise that really sat around it. That noise is
kept deliberately: a parser has to skip it, and a fixture containing only the interesting lines
would never prove that it does.

The edit it captures is `-1 Shore Up`, taking the mainboard from 61 cards to 60: 22 distinct
cards and 60 in all in the main deck, 7 and 15 in the sideboard, in the order Arena sent them.
The parser keeps that order; sorting is `SnapshotFormat`'s job.

The parser's edge cases are derived from its save line by deletion alone. A request to another
endpoint is one of them: deleting `Upsert` gives `==> DeckDeckV3 {...}`. A real `GetFormats`
line should replace it once one has been captured.

Note that `request` is a **string containing JSON**, not an object. It has to be deserialised
twice. This fixture exists mostly to keep that from regressing.

## `deck-import-v3.log`

The save Arena emits by itself when a deck is imported, with the `Client.SceneChange` before it.
Two things set it apart from an edit: `ActionType` is `"Imported"`, and `LastUpdated` ends in `Z`
instead of a numeric offset.

The imported list asked for `4 Reanimate (MAR) 20`; the save holds three printings of the card.

## `deck-upsert-brawl-v3.log`

Two `DeckUpsertDeckV3` round trips for one deck: a Brawl deck of 100 cards imported from the
clipboard, and the rename that followed, 41 seconds later.

- **`Format` is `HistoricBrawl`**, the name Arena keeps for what its client shows as "Brawl".
- **The commander is in `CommandZone`**, `104990`, and the main deck holds the other 99 cards.
- **Empty sections are sent as `[]`**: `Sideboard` and `Companions` are there, unlike in
  `StartHook`, which leaves them out.
- **The rename keeps `LastUpdated`** to the tick: both saves say `2026-12-21T06:30:39.4784506Z`.
  The first save's `ActionType` is `"Imported"`, the second's `"Updated"`.

## `start-hook-v3.log`

The login payload, which carries the player's whole deck library, and the first save of the same
session. The original response is 443 KB and held 174 decks; committing it would be unreadable
and would put the author's entire collection into a public repository.

The four lines are lines 101-103 (timestamp header, `<==` correlation line, JSON body) and line
277 (a `DeckUpsertDeckV3` request) of the session's `Player.log`, with Arena's CRLF line endings.
The save line is **verbatim, unmodified**. In the response, nothing was rewritten, invented or
renamed. Entries were **removed**, and only these:

- **Decks reduced from 174 to 6**, one per case a reader has to handle. `DeckSummaries` and
  `DecksInternal` were filtered to the same ids, in their original order.

  | Deck | Why it is here |
  | --- | --- |
  | grixis control | `LastUpdated` is the `0001-01-01T00:00:00` sentinel. |
  | Esper Agent Blink (3) | No `Sideboard` key: Arena omits empty sections. |
  | Lurrus Tempo | A companion, and `IsCompanionValid` in its summary. |
  | Baron Helmut Zemo | Brawl: the commander is in `CommandZone`, and the main deck has 59 cards. |
  | Raph & Mike Reanimator | A sideboard, and the save on line 4 edits it: `+2 99609`, `-3 77761`, `+1 88914`. |
  | `?=?Loc/Decks/Precon/Precon_TLA_StoryDeck_Book1` | A precon: `IsNetDeck`, and no `LastUpdated`. |

- **Keys unrelated to decks dropped**: `InventoryInfo.Cosmetics`, and the top-level
  `TokenDefinitions`, `CardMetadataInfo`, `ClientPeriodicRewards`, `UpdatedGraphs`,
  `HomePageAchievements` and `PreferredCosmetics`, with the `…CacheVersion` keys of the three that
  have one.

The response was cut with a script that parses the JSON and writes it back; it was checked to
reproduce the untrimmed response byte for byte before anything was removed, numbers included, so
what is left is still exactly what the server sent.

The remaining `InventoryInfo` fields — wildcard counts, `WcTrackPosition`, `TotalVaultProgress`,
`CustomTokens` — are kept on purpose: they are in-game currency counts, not personal data, and
cutting them would only make the payload less representative. (They were once earmarked for a
deck-completion cost feature. That is not on the roadmap: it would also need to know which cards
the player owns, and the log does not say — see [docs/player-log.md](../../../docs/player-log.md).)

The later `StartHook` responses of a session carry no `DecksInternal` key at all. That case needs
no fixture of its own: it is derived from this one by deleting the key.

See [docs/player-log.md](../../../docs/player-log.md) for what any of these fields mean.

## `scryfall-default-cards-sample.jsonl`

Downloaded on 2026-12-04 from `default-cards-20261204100628.jsonl.gz`, the file
`GET https://api.scryfall.com/bulk-data/default_cards` pointed to, with
`User-Agent: DeckTimeMachine/0.1`. It is not from Arena and holds no account data: card objects
only. Twelve of the file's 120,279 lines were kept, whole and unmodified, and the rest deleted;
the original line number of each is given below. The file is stored uncompressed, so the
fixture can be read in a diff; the real one is gzipped.

| Line | `arena_id` | Card | Why it is here |
| --- | --- | --- | --- |
| 2 | — | Fury Sliver (TSP) 157 | No `arena_id`: dropped from the index. |
| 100 | 69358 | Consecrate // Consume (RNA) 224 | A split card: both halves in `name`. |
| 613 | 73227 | Skyclave Cleric // Skyclave Basilica (ZNR) 40 | A modal double-faced card. |
| 8612 | 77571 | Duress (STA) 92 | A Japanese printing: `lang` is `ja`, `name` is still English, `printed_name` is not. |
| 24831 | 68814 | Doublecast (XANA) 37 | Shares its `arena_id` with line 69513, a different card. |
| 29284 | 104871 | Reanimate (MAR) 20 | From a real deck in the history; the printing `docs/player-log.md` quotes. |
| 36130 | 58337 | Siege Rhino (EA1) 16 | Shares its `arena_id` with line 67528, the same card. `EA1` exists only on Arena. |
| 52517 | 73905 | Thoughtseize (AKR) 127 | From a real deck; `AKR` is a digital-only set. |
| 67528 | 58337 | Siege Rhino (KTK) 200 | The other printing for 58337. |
| 69513 | 68814 | Urza's Bauble (ANA) 38 | The other card for 68814. |
| 78164 | 84803 | Troll of Khazad-dûm (LTR) 111 | From a real deck; a name that is not ASCII. |
| 87659 | 67082 | City's Blessing (TRIX) 6 | A token, which carries an `arena_id` too. |

Twelve card objects are a test sample, not a republication of Scryfall's data, which its terms
forbid (see [docs/player-log.md](../../../docs/player-log.md#terms-of-use)). The index built
from the real file is never committed.

## `scryfall-bulk-data-default-cards.json`

The whole answer to `GET https://api.scryfall.com/bulk-data/default_cards` on 2026-12-10, sent
with `User-Agent: DeckTimeMachine/0.1` and `Accept: application/json`: 515 bytes, no trailing
newline. It is the listing's entry for one file, not a card, and holds no account data.

Its `jsonl_download_uri` names the 2026-12-10 file, while the twelve lines above come from the
2026-12-04 one. The tests serve those lines, gzipped, at that URI; the two fixtures are paired
there and nowhere else, and nothing in them depends on the dates matching.

## `17lands-cards-sample.csv`

Downloaded on 2026-12-23 from `https://data.17landscapes.com/analysis_data/cards/cards.csv`, last
modified on 2026-11-26. It holds no account data: cards only. The header and nine of the file's
27,423 cards were kept, whole and unmodified, in the file's order.

| `id` | Card | Why it is here |
| --- | --- | --- |
| 68814 | Doublecast (ANA) | Scryfall gives the id to two cards; this list, to one. |
| 76955, 95114, 97070, 12553 | Dauthi Voidwalker, Chrome Mox, Desert Cenote, Mother of Runes | From real decks, and Scryfall has no `arena_id` for them. |
| 51281 | Emrakul, the Aeons Torn (ROE) | The same, and a comma in the name, so it comes in quotes. |
| 99609 | Life // Death (DMR) | The same, and a split card. |
| 104871 | Reanimate (MAR) | In the Scryfall sample too, there with its collector number. |
| 106774 | Dr. Leonard "Bones" McCoy (TRK) | Quotes in the name, doubled in the file. |

The card list is by [17Lands](https://www.17lands.com/public_datasets), whose public data sets are
licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) unless otherwise noted.
