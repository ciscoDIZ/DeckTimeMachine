# Fixtures

Real fragments of `Player.log`, captured from a running client. Invented fixtures are not
accepted here: a parser is only trustworthy against bytes the game actually produced.

**Provenance.** MTG Arena on Linux (Steam/Proton, app id 2141910), Unity build `6000.3.14f1`,
captured with **Detailed Logs (Plugin Support)** enabled: `deck-import-v3.log` on 2026-12-03, the
others on 2026-09-07. No file contains
account identifiers — the payloads were checked for e-mail addresses and for `playerId`,
`accountId`, `userId`, `personaId`, `screenName` and `displayName` fields, and have none.

| File | Contents |
| --- | --- |
| `deck-upsert-v3.log` | **Verbatim, unmodified.** Lines 160-168 of a session in which one deck was edited and saved. |
| `deck-import-v3.log` | **Verbatim, unmodified.** Lines 267-271 of a session in which one deck was imported from the clipboard. |
| `start-hook-trimmed.log` | A real `StartHook` response, **reduced by deletion only**. |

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

## `start-hook-trimmed.log`

The login payload, which carries the player's whole deck library. The original is 428 KB and
held 171 decks; committing it would be unreadable and would put the author's entire collection
into a public repository.

Nothing was rewritten, invented or renamed. Entries were **removed**, and only these:

- **Decks reduced from 171 to 5**, chosen as one per distinct `DeckSummaries` shape. The
  summaries are not uniform — Arena omits empty fields rather than sending them as `null` — so
  keeping one of each preserves the property a parser is most likely to get wrong. `Decks` was
  filtered to match the surviving ids.
- **`InventoryInfo.Cosmetics` dropped**, along with the top-level `CardMetadataInfo`,
  `ClientPeriodicRewards`, `TokenDefinitions`, `HomePageAchievements`, `SystemMessages`,
  `UpdatedGraphs` and `TimewalkInfo` keys. Large, and unrelated to decks.

Everything left is byte-for-byte what the server sent, including the three-line log structure
(timestamp header, `<==` correlation line, JSON body on the next line).

The remaining `InventoryInfo` fields — wildcard counts, `wcTrackPosition`, `TotalVaultProgress`
— are kept on purpose: they are in-game currency counts, not personal data, and cutting them
would only make the payload less representative. (They were once earmarked for a
deck-completion cost feature. That is not on the roadmap: it would also need to know which cards
the player owns, and the log does not say — see [docs/player-log.md](../../../docs/player-log.md).)

See [docs/player-log.md](../../../docs/player-log.md) for what any of these fields mean.
