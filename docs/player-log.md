# Reading decks out of MTG Arena

Notes on where deck data comes from, gathered while building this tool. If you are writing your
own Arena parser, this is most of what you need to know up front.

Everything below marked *observed* was verified against a real `Player.log` from client build
`6000.3.14f1`, September 2026. Everything marked *unverified* comes from third-party parsers and
has **not** been reproduced here yet. The distinction matters: public documentation of this
format is consistently a few client versions behind.

## There is no API

Wizards of the Coast publishes no public API for decklists — no REST endpoint, no GraphQL, no
SDK, and Gatherer offers no programmatic access either. Do not spend time looking for one.

Every third-party Arena tool that exists reads the client's local log file. That is the whole
ecosystem's approach, and it is the approach here.

The one endpoint that ever exposed the player's *collection*, `GetPlayerCardsV3`, was removed in
August 2021 and never replaced. Every tracker broke at once. Treat that as the baseline
expectation for this integration path, not as an anomaly.

## The log file

The file is `Player.log`. (The older `output_log.txt` is dead — it is neither used nor updated
by current clients.)

On Windows and macOS the log has one place. On Linux it lives inside the Wine/Proton prefix,
and there is no canonical path: it depends entirely on how the user installed the game. Below,
`<arena>` stands for `AppData/LocalLow/Wizards Of The Coast/MTGA/Player.log`, the Windows path
as it appears inside a prefix, and every path starts from the user's home directory.

| Install | Path | How we know |
| --- | --- | --- |
| Windows | `<arena>` (that is, `%USERPROFILE%\AppData\LocalLow\...`) | Documented by third parties; checkable on a Windows machine at hand |
| macOS | `Library/Logs/Wizards Of The Coast/MTGA/Player.log` | Documented by third parties, not verified |
| Linux, Steam | `.local/share/Steam/steamapps/compatdata/2141910/pfx/drive_c/users/steamuser/<arena>` | **Verified** on 2026-12-02, Fedora, Steam/Proton |
| Linux, Steam (older layout) | `.steam/steam/steamapps/compatdata/2141910/pfx/drive_c/users/steamuser/<arena>` | Documented; on the machine above, `~/.steam` links into `~/.local/share/Steam` |
| Linux, Steam Flatpak | `.var/app/com.valvesoftware.Steam/.local/share/Steam/steamapps/compatdata/2141910/pfx/drive_c/users/steamuser/<arena>` | Not verified; follows from Flatpak's layout |
| Linux, Lutris | `Games/mtg-arena/drive_c/users/<user>/<arena>` | Documented by third parties, not verified |

`2141910` is Arena's Steam app id. Steam keeps a game's prefix in the library it is installed
in, so a library on another disk puts the log elsewhere; so do Bottles and hand-made prefixes.
Probe the known locations, then always offer a manual path setting as a fallback (see "Locating
the log" in [architecture.md](architecture.md)).

The log is rotated per session: on launch, the previous `Player.log` becomes `Player-prev.log`
and a new one starts. Only one generation is kept, so a restart destroys the session before
last. Anything the tool needs must be captured while the file is live.

## Detailed Logs must be on

Arena writes full decklists only when **Detailed Logs (Plugin Support)** is enabled, in
Options -> Account. It is **off by default**. Without it the log still exists, but the deck
payloads are not there.

This setting is the reason passive log reading is a legitimate integration path rather than a
workaround: the client ships an explicit toggle for third-party tooling, and "plugin support" is
its own name for it. There is no other sanctioned channel.

## Shape of the file

*Observed.* A launch-and-idle session produced 2 MB across **162 lines**. Three lines accounted
for almost all of it — 1 MB, 504 KB and 428 KB. This is not a line-oriented log, and
line-oriented tooling is useless against it: budget for single lines in the megabytes, and never
read the file into memory whole.

Entries come in two forms, both introduced by a `[UnityCrossThreadLogger]` marker.

A **request** carries its JSON inline on the header line:

```
[UnityCrossThreadLogger]==> GetFormats {"id":"d23e035d-...","request":...}
```

A **response** does not. The header line carries only the name and correlation id, and the JSON
body is on the **following line**:

```
[UnityCrossThreadLogger]9/7/2026 8:58:10 AM
<== GraphGetGraphState(97d68008-58bf-4141-b104-3fcc974ec84e)
{"NodeStates":{...}}
```

The date on the marker line is written in the client's language, and is not to be parsed; see
"Timestamps".

That split is the detail that most often trips up a first parser: reading the `<==` line and
looking for a payload on it finds nothing. `==>` is client-to-server, `<==` is server-to-client,
and the UUID pairs them.

In the observed sample every JSON body sat on exactly one line. Older parsers accumulate lines
and count brace depth (respecting string literals, so a `{` in a card name cannot corrupt the
count); that is still the defensive choice, and a new header should close the previous entry
whether or not its JSON ever balanced.

### Endpoint names have lost their dots

*Observed.* Current clients log `DeckGetAllPreconDecksV3`. Every reference parser and every
write-up online spells it `Deck.GetAllPreconDecksV3`. The separator was dropped at some point
before September 2026.

Match endpoint names loosely — normalise away the dot — or the parser will silently match
nothing against a log that is working perfectly.

The ten endpoints seen in a launch-and-idle session: `StartHook`, `GraphGetGraphState`,
`GetFormats`, `DeckGetAllPreconDecksV3`, `EventGetActiveMatches`, `EventGetCoursesV2`,
`QuestGetQuests`, `PeriodicRewardsGetStatus`, `RankGetCombinedRankInfo`,
`RankGetSeasonAndRankDetails`. Editing and saving a deck adds `DeckUpsertDeckV3`; playing
produces more still. This is not a complete catalogue, and no complete catalogue exists.

## `StartHook` — every deck, at login

*Observed.* This is the entry that matters. It is emitted once, during login, and its response
body contains the player's entire deck library. In the sample it was 428 KB and held 171 decks.

Two sibling keys, with **different shapes**:

- **`Decks`** — an *object*, keyed by `DeckId`.
- **`DeckSummaries`** — an *array* of summary objects, each carrying its own `DeckId`.

Join them by `DeckId`. Do not pair them by position: the orderings differ, and a positional join
silently attaches one deck's cards to another deck's name. Both held 171 entries and every
summary id resolved.

A deck, from `Decks[deckId]`:

```json
{
  "MainDeck":    [{ "cardId": 72308, "quantity": 4 }],
  "Sideboard":   [],
  "CommandZone": [],
  "Companions":  [],
  "CardSkins":   [{ "GrpId": 69505, "CCV": "SG" }]
}
```

In September all five keys were present even when empty; by December an empty one is left out
(see "What changed by December 2026"), so a missing section reads as empty. A save still sends
them all, empty ones as `[]`.

**`CommandZone` holds a Brawl deck's commander**, outside `MainDeck`: 59 cards and a commander in
`Brawl`, 99 and a commander in `HistoricBrawl`, both seen in the player's decks. **`Companions`
holds the companion, which is also in `Sideboard`**: seen in Timeless decks, where the sideboard
lists it among its fifteen. A Brawl deck's companion goes there too, by the player's account; no
log has shown one yet. By the rules, a companion is outside the hundred cards of a Brawl deck, and
its condition is checked against the deck with the commander still in it (rule 702.139).
Arena's export puts both sections before `Deck`, under the headers `Commander` and `Companion`.

`CardSkins` records
the alternate art the player has applied — cosmetic, but it is deck state, and no plain-text
decklist format can carry it.

A summary, from `DeckSummaries[]`:

```json
{
  "DeckId": "a5c5a4d8-b076-4d68-a4fb-bdb526dc4b50",
  "Name": "Jace Supermano",
  "Attributes": [
    { "name": "Format",      "value": "Historic" },
    { "name": "Version",     "value": "11" },
    { "name": "TileID",      "value": "69505" },
    { "name": "LastPlayed",  "value": "\"2026-09-07T00:45:55.7664531+01:00\"" },
    { "name": "LastUpdated", "value": "\"2026-09-04T20:21:10.6453333+01:00\"" },
    { "name": "IsFavorite",  "value": "false" }
  ],
  "Description": "",
  "DeckTileId": 69505,
  "DeckArtId": 0,
  "PreferredCosmetics": { "Avatar": "", "Sleeve": "", "Pet": "", "Title": "", "Emotes": [] }
}
```

`Attributes` is a list of name/value pairs, not an object, and every value is a string. The
timestamps arrive **double-quoted inside the string** — the raw value is `"2026-09-04T..."`,
quotes included — so they need unwrapping before parsing.

### Summaries are not uniform

The single most dangerous assumption in this payload. **Arena omits empty fields rather than
sending them as `null`**, so entries in the same array have different key sets. One sample of
171 decks contained five distinct shapes:

| Decks | Keys |
| --- | --- |
| 57 | `Attributes` `DeckArtId` `DeckId` `DeckTileId` `Name` `PreferredCosmetics` |
| 56 | the above + `IsNetDeck` `NetDeckFolderId` `Description` |
| 37 | the above + `IsNetDeck` `NetDeckFolderId` |
| 13 | the base six + `Description` |
| 8 | the base six + `IsCompanionValid` |

**`IsCompanionValid` is Arena's verdict on the companion**, and it is `false` both when the
condition is broken and when no companion is chosen. *Observed on 2026-12-21*, over three saves of
one Brawl deck: `false` while Lurrus sat in the main deck, `true` once it was the companion, with a
commander of mana value 2. It is the oracle to test a companion check against.

Reading the first element and treating its shape as the schema produces a parser that works
until it meets a deck of another shape — an intermittent failure that depends on which decks the
user happens to own. Treat every field as optional.

`IsNetDeck` is worth a specific warning. It marks decks **distributed by Wizards** — precons and
curated lists, grouped into folders by `NetDeckFolderId` — and in the sample it was `true` on
exactly the 93 precons and absent everywhere else. It does **not** mean "imported": in
`StartHook`, a deck brought in through Arena's clipboard import is an ordinary player deck and
carries no flag at all. The import itself does show in the log, when it happens (see "Importing
a deck").

A few more things worth knowing:

- **`Version` is not an edit counter.** It reads `11` for every single player deck in the
  sample. It is a schema version. The field that actually tracks change is `LastUpdated`.
- **Precon decks are mixed in with the player's own**, and there were more of them: 93 precons
  to 78 real decks. They are trivially separable — a precon has only the `Format` attribute,
  with no `LastUpdated`, `Version`, `TileID` or `IsFavorite`, and its `Name` is an untranslated
  localisation key such as `?=?Loc/Decks/Precon/FNM_Brawl_Kaza`. Any of these marks will
  do, and each has its trap. On `LastUpdated`, filter on its presence, not on it holding a
  valid date: some of the player's own decks carry the `0001-01-01` sentinel there (see
  "Timestamps"), and a validity check would drop them without a trace. On the name, match the
  `?=?Loc` prefix and nothing longer: the rest of the path varies (`Precon/Precon_TLA_…`,
  `Precon/CC_ANB_B`, `Precon/2022_WC/Player_GregO`, `Precon/GladiatorSpotlight_U`), and a
  filter on `?=?Loc/Decks/Precon/Precon` let 37 of them through on 2026-12-18.
  `IsNetDeck == true` selects the same 93 by an independent route, which makes it a useful
  cross-check.

  > **Warning.** `StartHookParser` filters on the `?=?Loc` prefix. That prefix is how the client
  > marks a name it has not translated yet, not a documented flag, so a client update that
  > changes it, or that starts translating precon names before logging them, would let every
  > precon through. Checked on 2026-12-18: of the 174 decks with cards in one login, the prefix
  > kept exactly the player's 81, the same ones the presence of `LastUpdated` keeps. If precons
  > ever show up in the history, compare the two filters again on a fresh log. (`DeckGetAllPreconDecksV3` separately returns the whole catalogue —
  702 decks in the sample; the 93 in `StartHook` are the ones this account has been granted.)
- **`LastPlayed` can be `0001-01-01T00:00:00`.** That is `DateTime.MinValue`, and it means the
  deck has never been played — a genuinely useful signal for telling a deck under construction
  from one in use. It is also a trap: parsed naively it reads as a real date in year 1, so an
  oldest-first sort puts every never-played deck at the top, and a newest-first one sinks them
  to the bottom as if long abandoned. Treat it as "never", not as a date.
- **There is no history in it.** `LastUpdated` is a single instant: when, but not what, and
  nothing about what came before. That absence is the entire reason this project exists.

`StartHook` also carries `InventoryInfo` (gold, gems, wildcards, vault progress),
`CardMetadataInfo`, `DeckLimit` (100 in the sample), `TokenDefinitions` and a dozen other
fields that are not relevant here.

### What changed by December 2026

*Observed* in ten sessions, 30 November to 3 December 2026, and checked again on 17 December.
The description above is the September one; the fixture, `start-hook-v3.log`, is the
17 December response.

- **`Decks` is now `DecksInternal`**, and each summary's `DeckId` is `DeckIdInternal`
  (`NetDeckFolderId` became `NetDeckFolderIdInternal`). `DeckUpsertDeckV3` keeps `DeckId`.
- **`StartHook` is no longer emitted once, and most of its responses carry no cards.** Of 51
  responses with `DeckSummaries`, only 8 had a non-empty `DecksInternal`. `DecksCacheVersion` and
  `DeckSummariesCacheVersion` are there too, so the client presumably caches what it already
  has; that cause is unverified. Anything that seeds from `StartHook` has to skip a response
  without cards, not read it as an empty library. A response without cards has no
  `DecksInternal` key at all: it is not empty, it is missing.
- **Empty sections of a deck are left out.** On 17 December, 44 of the player's 81 decks had no
  `Sideboard` key, and `CommandZone`, `Companions` and `CardSkins` are left out the same way.
  A missing section is an empty one. `DeckUpsertDeckV3` does not do the same: on 21 December its
  saves sent an empty `Sideboard` and `Companions` as `[]`. Both parsers read a missing section
  as empty either way.

## `GetFormats` — the rules of every format, at login

*Observed on 2026-12-17*, in both logs of the day. At login, shortly before the first
`StartHook`, the client asks for `GetFormats` and the response lists every format Arena knows,
with its rules: 144 of them, under `Formats`, beside a `FormatGroups` list. A deck's `Format`
attribute is the `name` of one of them: all 81 of the player's decks matched one, `Traditional…`
formats included.

What a format carries, every key optional except the name and the quotas:

| Key | What it holds | Seen in |
| --- | --- | --- |
| `bannedTitleIds` | Banned cards. Historic lists Ancient Tomb, Blood Moon, Brainstorm… | 79 formats |
| `individualCardQuotas` | A maximum number of copies per card: `{"25344": {"max": 1}}`. The restricted list. | 6 formats, all of them Timeless or a variant |
| `mainDeckQuota`, `sideBoardQuota`, `commandZoneQuota` | Deck size: `{"min": 60, "max": 250}`; Brawl is 59 + 1 commander | all 144 |
| `suspendedTitleIds` | Suspended cards, an Alchemy notion | `TraditionalAlchemy` only |
| `legalSets`, `allowedTitleIds`, `supressedTitleIds`, `AllowedCommanderTitleIds`, … | Not needed for a legality check; `supressedTitleIds` is not understood | — |

Timeless has no `bannedTitleIds` at all. Its `individualCardQuotas` hold Channel, Demonic Tutor,
Necropotence, Tibalt's Trickery and Vampiric Tutor, each at one copy: Timeless's restricted list.

**Each format is read on its own.** `TraditionalHistoric` and `TraditionalTimeless` carried the
same banned list as `Historic` and `Timeless`, but `TraditionalExplorer` and
`TraditionalStandard` did not match theirs.

**Nothing marks a deck as breaking these rules**, neither `StartHook` nor a save: it has to be
worked out from the deck's cards and its format.

### Format names are Arena's, not the client's

A deck's `Format` is the `name` Arena keeps for the format, and for Brawl it is not the one its
client shows. Historic Brawl was renamed to just "Brawl" in December 2023, a name the
sixty-card Standard format had used before it; the client follows the rename, the log does not.

| In the log | Shown in the client | Deck |
| --- | --- | --- |
| `Brawl` | Standard Brawl | 59 cards and a commander |
| `HistoricBrawl` | Brawl | 99 cards and a commander |
| `DirectGameBrawl` | not checked: a direct challenge, by its name | 99 cards and a commander |

*Observed on 2026-12-21*: the player's one `Brawl` deck holds 60 cards with its commander, a
deck imported as Brawl of a hundred was saved as `HistoricBrawl`, and the log of the day says
`HistoricBrawl` 143 times, in queue and starter deck names among others. A deck built the same
evening came out `DirectGameBrawl`, and the log also names a `DirectGameBrawlRebalanced`: there
are more Brawls than two, so no rule may be keyed on a name typed by hand. What each format
allows comes from `GetFormats`. Anything that shows a format to a person needs this table;
anything that stores one keeps Arena's name.

### The ids are not card ids

The lists hold **`TitleId`s**, one per card name, where a deck holds `GrpId`s, one per printing.
Reanimate (MAR) 20 is `GrpId` 104871 and `TitleId` 4051. Nothing in the log maps one to the
other. Two sources do:

- **Arena's own card database** (see below): `Cards` has both columns. Through it, every card
  of the player's 81 decks resolved, and the check found the one deck breaking a rule: the
  October version of a Timeless deck held four Vampiric Tutor, and the save that took three of
  them out on 2026-12-17 made it legal. That check counted the main deck, the sideboard and the
  command zone together. Reading this database was declined for the card index on 2026-12-04;
  the reasons there apply here too.
- **Scryfall's `legalities`**, which each card of the bulk file already carries:
  `{"historic": "banned", "timeless": "legal", …}`. No `TitleId` is needed, and the index is
  already downloaded. But it is Scryfall's reading of Arena's rules, not Arena's: there is **no
  `explorer` key**, Scryfall's `brawl` is Arena's `HistoricBrawl` and Arena's `Brawl` is
  Scryfall's `standardbrawl`, and a change to a banned list reaches it after Arena has it.

Either way it is **today's rules**. For an old version of a deck, what can be said is "this is not
legal now", not "this was not legal then".

## Deck saves — `DeckUpsertDeckV3`

*Observed.* Saving an edited deck in the deck builder emits one request carrying the **entire
deck**, not a delta. This is the event the whole project is built on, and it behaves exactly as
needed: one save, one self-contained payload, no state to reconstruct.

```
[UnityCrossThreadLogger]==> DeckUpsertDeckV3 {"id":"47744aa2-...","request":"{\"Summary\":{...}}"}
[UnityCrossThreadLogger]9/7/2026 10:39:50 AM
<== DeckUpsertDeckV3(47744aa2-...)
{"DeckId":"b0c3a886-...","Name":"Jeskai Stella-Copy","Attributes":[...]}
```

Note the name: `DeckUpsertDeckV3`, no dot, as with every other endpoint on current clients.
Reference parsers all spell it `Deck.UpsertDeckV3`.

### The payload is double-encoded

`request` is **a string containing JSON**, not an object. It has to be deserialised twice:

```
entry.request            ->  "{\"Summary\":{...},\"Deck\":{...},\"ActionType\":\"Updated\"}"
JSON.parse(that string)  ->  { Summary, Deck, ActionType }
```

A parser that deserialises once gets a string back. If it is typed loosely it will not throw —
it will simply never see a deck, and deck history will be silently empty. This is the single
easiest thing to get wrong here, which is why `deck-upsert-v3.log` exists as a fixture.

The inner object has three keys:

- **`Deck`** — `MainDeck`, `Sideboard`, `CommandZone`, `Companions`, `CardSkins`, the same shape
  `StartHook` uses.
- **`Summary`** — the deck's metadata, with `LastUpdated` already set to the instant of the save
  when the cards change, but not on a rename (see "Not every edit moves the date").
  It carries **more fields than the `StartHook` summary**: `Mana`, `IsCompanionValid`,
  `IsNetDeck`, `NetDeckFolderId` and `checkInbox`.
- **`ActionType`** — `"Updated"` and `"Imported"` have been observed. There may be others (a
  deletion, plausibly); capture it rather than assuming every event is an edit, because a
  deletion is precisely the case where the history matters.

The response is a compact echo of the summary, useful for confirming the save landed but
carrying no deck contents.

### Not every save is an edit

*Observed, December 2026.* Ten sessions held 49 `DeckUpsertDeckV3`, all `"Updated"`, and only
three distinct contents. Nearly all the rest came with an `EventSetDeckV3` (47 of them),
apparently sent when entering an event. They repeat the deck and its `LastUpdated` unchanged.

### Not every edit moves the date

*Observed on 2026-12-20, twice on the same deck.* Renaming a deck emits a `DeckUpsertDeckV3` with
`ActionType: "Updated"`, the new `Name` and the same cards, and `LastUpdated` stays where it was:
a deck renamed on December 20 still said `2026-12-03T10:15:32.7763498Z`, in the request and in the
response. Editing the cards does move it. Whether changing only the format does is untested.

### Importing a deck

*Observed, December 2026*, by importing two lists from the clipboard. An import emits a
`DeckUpsertDeckV3` at once, without opening or saving the deck:

- `ActionType` is `"Imported"` and `DeckId` is new. **Nothing says which deck it came from**: the
  clipboard only carries text. Whether cloning a deck looks the same is untested.
- `LastUpdated` ends in `Z`, not in a numeric offset (see "Timestamps").
- `About` and `Name` are accepted, and the name is kept. The list without them (a partial copy,
  it seems) was named `Imported Deck`.
- **The name comes back whole**, brackets and dot included: on 2026-12-20,
  `Raph & Mike Reanimator [de9da4a.0a8424e]`, 41 characters. A name of 64 was kept
  too, although the client's box for renaming a deck allows 24. The longest it accepts is unknown.
- `Format` is chosen by Arena: the list gave none, and one import came out `Timeless` and the
  other `Historic`. How it chooses is unknown: a list with four Reanimate, banned in Historic, came
  out `Historic`.
- **The printing is not always kept.** Of 21 lines, 20 came back with the id asked for.
  `4 Reanimate (MAR) 20` came back as three printings: 2 of `90716` (OTP), 1 of `104871` (MAR)
  and 1 of `98032` (OMB).
- **The default printing is not applied on import, but with a button afterwards.** On 2026-12-24
  the same line, with a default printing set for Reanimate, came back in the same three printings.
  The deck builder's button to apply styles then turned all four into the default, `104871`
  (MAR), and saving the deck logged it. No other card of the deck changed, on import or after.
- **The name is what counts; the set and the number may be ignored.** On 2026-12-24 the same list
  was imported three times, with four Llanowar Elves as `(DAR) 168`, as `(DOM) 168`, Scryfall's
  code for the set, and as `(ZZZ) 999`, which does not exist. All three were accepted and came
  back alike: 3 of `67440` (DAR) and 1 of `68310` (M19). Why that split is unknown; it is not for
  lack of copies, since the player owns the four from Dominaria. Whether a set is ever followed is
  unknown too.
- **A line with only the name is accepted.** On 2026-12-24 `4 Chrome Mox` came in, and so did
  Dauthi Voidwalker, Mother of Runes, Desert Cenote and the split card `Life // Death`, all with
  no set and no number.
- **A rebalanced card comes in as the original.** On 2026-12-24 `4 A-Teferi, Time Raveler` and
  `4 Teferi, Time Raveler` were both accepted, in decks Arena made `Historic`, and both came back
  as `69670`, the original, not `81199`, the rebalanced one. The text cannot choose between them,
  so the export does nothing about it. Whether Arena plays the rebalanced one anyway is not in
  these lines.
- **A companion Arena does not read as one becomes a card of the deck.** On 2026-12-21 a list
  whose Lurrus line was not written as Arena expects came in with Lurrus in the main deck, 100
  cards and a commander, `IsCompanionValid` false; the player made it the companion by hand. An
  export has to write it under `Companion`, as Arena's own export does.
- **A card cannot be given by its id.** On 2026-12-22 a list with the line `4 73905`, the id of
  Thoughtseize, was not imported: Arena took the number for the name of a card.
- In one library, imported or cloned decks with a repeated name carry the suffixes `(2)`, `(3)`
  and `(4)`; no `(1)` exists.

Name, similarity, cover card and format do not recover the origin either. Over 79 decks, two
decks named alike shared 30 cards of 60, two with unrelated names shared 97 %, and a `(2)` had
no deck without the suffix.

### What does *not* produce log traffic

*Observed.* Opening the Decks tab emits **nothing** — no `DeckGetDeckListsV3`, no API call at
all. The client serves the library it cached from `StartHook` at login. Two consequences:

- The library is available at login and then not refreshed, so a tool that starts mid-session
  has missed it. `Player-prev.log` will not help either; it belongs to the previous session.
- Any field that appears only in some other deck-list response — mtgatool's types mention
  `UnownedCards`, `DeckValidationSummaries` and `FormatLegalities` — was not obtainable here.
  **No collection or ownership data appears anywhere in the log**, which remains the blocker for
  anything that needs to know which cards the player actually owns.

*Rechecked September 2026, and still true.* `GetPlayerCardsV3` was never replaced, and there is no
incremental route either — the current log carries no pack-opening or cards-gained events from
which a collection could be accumulated. What did come back is the *inventory* (gold, gems,
wildcards, vault progress), inside `StartHook`. So a tool can honestly say "you hold 12 rare
wildcards"; it cannot say "you are three copies short of this card".

The tools that still export a collection read the memory of the running Arena process, which needs
administrator or root and a visit to the Collection tab to force the data into memory. That route
is deliberately not taken here; the reasoning is in
[architecture.md](architecture.md#no-elevated-privileges-ever).

*Checked December 2026.* AetherHub's MTGA Assistant (2.9.23, April 2026) still tells a player
which metagame decks they can build from their collection. It does not read the log for that:
it is an Overwolf app, and Overwolf's Game Events Provider hands its apps an `inventory_cards`
update for Arena, documented only as "Card ID + Quantity" (since GEP 180.0), next to
`inventory_stats` (wildcards, gold, gems, vault), `main_deck_cards`, `sideboard_cards` and
`scene`. Overwolf does not say where the data comes from. Since the log does not carry it, the
likely source is the process memory described above; that is an inference, not something
Overwolf states. Either way it is no route for this project: it is the memory route by another
name, Overwolf's native client is Windows only and closed, and since 1 November 2026 Overwolf
approves only apps that use its own monetisation.
Sources: [the app](https://www.overwolf.com/app/aetherhub-aetherhub_mtga_assistant),
[Overwolf's GEP for Arena](https://dev.overwolf.com/ow-native/live-game-data-gep/supported-games/magic-the-gathering-arena/).

Navigation itself is logged, as `[UnityCrossThreadLogger]Client.SceneChange` entries naming
`fromSceneName` and `toSceneName` (`Home`, `DeckListViewer`, `DeckBuilder`, ...). Cheap context
for knowing what the player is doing, and unrelated to the deck payloads.

## Timestamps

**Only read dates from inside the JSON payloads. Never parse the log's own text lines.**

*Observed on 2026-12-01*, by switching the client from English to Spanish under Steam/Proton on
a Linux system already set to `es_ES.UTF-8`. The log carries dates of two kinds, and they behave
very differently.

### The log's own lines are written in the client's language

The marker before each response, and the startup line, are formatted with the culture of the
running process:

```
English client:  [UnityCrossThreadLogger]9/7/2026 10:39:50 AM     (M/d/yyyy, 12-hour)
Spanish client:  [UnityCrossThreadLogger]01/12/2026 6:39:25        (dd/MM/yyyy, 24-hour)
```

The client's language setting decides it, not the operating system's: the system was Spanish in
both sessions. And a single log does not even hold one format. In the Spanish session the
startup line still came out American, five seconds before the first Spanish marker:

```
Startup Timestamp: 12/1/2026 6:39:20 AM
[UnityCrossThreadLogger]01/12/2026 6:39:25
```

Most likely, the process starts in whatever culture the platform hands it (Wine gave `en-US`)
and switches once the client has loaded its settings. On native Windows the startup line would
presumably follow the OS culture instead. That is unverified.

None of this can be parsed safely. Nothing in the log names the language; it shows up only as
localisation keys such as `EPP/Level/XP`, never translated text. Guessing wrong does not fail
loudly either. For any day from 1 to 12, `01/12/2026` is a valid date in both orders, so a wrong
guess moves an event to another month without an error.

### Dates inside the JSON do not depend on the language

The payloads travel between client and server, so they are serialised the same way on every
machine. One session held dates under more than a dozen keys, in two encodings:

- **ISO 8601** strings: `LastUpdated`, `LastPlayed`, `time`, `ServerTimeInternal`,
  `ProgressedDateTimeUTCInternal` and others.
- **Unix epoch in milliseconds**: `"timestamp": 1796118348041`, 566 times in one session.
  Probably from the match messages; to be confirmed with a match fixture before v2 relies on it.

They still differ from key to key, so each one is parsed for what it is, not by a single
"any log date" parser:

- **The precision varies.** `ServerTimeInternal` carries nine fractional digits
  (`06:39:32.996960500Z`), more than .NET's `DateTimeOffset` holds.
- **Not every one has a zone.** `seasonStartTime` (`2026-11-30T20:05:00`) has neither an offset
  nor `Z`, which makes it as ambiguous as the text lines.
- **`0001-01-01T00:00:00` appears under many keys.** It is `DateTime.MinValue` and means "no
  date", never year 1.

### `LastUpdated`

The date a deck save is committed with, so its format is pinned down exactly:

- ISO 8601 with a numeric offset: `2026-09-07T10:39:42.576882+01:00`. The offset is the player's
  local one at the time of the save. **On an import it is `Z` instead**:
  `2026-12-03T10:08:29.3280922Z`. .NET's `zzz` rejects `Z`. `K` accepts both, but also a date
  with no zone, the `0001-01-01` sentinel included, so neither is enough alone: `zzz` and a
  literal `'Z'` are tried as two formats, with `AssumeUniversal`. A value missing its date or its
  zone reads as missing, not as a guess. A lenient parse fills in today's date for a bare time,
  moving the save to the day the log was read, and the machine's zone for a value with none, so
  the same log would give different instants on different computers.
- Double-encoded: the attribute's value is a JSON string holding a quoted timestamp (see
  `StartHook`).
- **Trailing zeros of the fraction are dropped.** Of 77 values in one session, 65 had seven
  fractional digits, 11 had six and one had five, and **none ended in `0`**. Written at a fixed
  seven digits, about one in ten would. So the fixture's `.576882` is really `.5768820`. This is
  what .NET's `F` specifier does (`.FFFFFFF`), unlike `f`, which always writes every digit. A
  parser that expects a fixed width, such as the round-trip format `"o"`, rejects a share of
  real saves. A value whose fraction is exactly zero would presumably carry no fraction at all.
- **It can be the `0001-01-01T00:00:00` sentinel**, on the player's own decks. Two decks in one
  `StartHook` carried it, both of them played decks with a real `LastPlayed`. It has not yet
  been seen in a `DeckUpsertDeckV3` save.

## Resolving card IDs

Card IDs are Arena's own numeric identifiers (`72308`), not names. Resolving them needs an
external source.

*Observed.* Scryfall resolves them one at a time at `/cards/arena/{arena_id}`, returning
everything needed for a decklist line — `72308` gives `Languish (JMP) 246`. But its bulk
endpoint `/cards/collection` **rejects `arena_id` identifiers** (`Invalid identifier schema`),
so there is no batch lookup. Resolving a library of 78 decks one card at a time is not viable.

The workable approach is a local index, built from **Scryfall bulk data**: the canonical
source, with no third-party dependency in between.
[mtgatool-metadata](https://github.com/mtgatool/mtgatool-metadata) publishes a prebuilt
database and would be less work, but it ties the tool to someone else's uptime and update
cadence.

### Building the index

`GET https://api.scryfall.com/bulk-data` lists the available files; the one to take is
`default_cards`. It has to be that one and not `oracle_cards`: `arena_id` belongs to a
*printing*, and `oracle_cards` keeps a single printing per card.
`GET https://api.scryfall.com/bulk-data/default_cards` answers with that entry alone, so there
is no listing to search.

*Observed on 2026-12-04.* Each entry of the listing carries `type`, `updated_at`, `name`,
`description`, `uri`, `compressed_size` and **`jsonl_download_uri`**. There is no
`download_uri`, and no single JSON array to download: the file is
[JSON Lines](https://jsonlines.org/), gzipped, one card object per line. `default_cards` was
81 MB compressed, at `https://data.scryfall.io/default-cards/default-cards-<timestamp>.jsonl.gz`,
served as `application/gzip`; a line is about 5 KB. The listing answered
`User-Agent: DeckTimeMachine/0.1` with `Accept: application/json`, the headers Scryfall asks
for (see "Terms of use" below).

None of it needs to be kept. It is read as a stream — a `GZipStream`, then one line at a time,
each line deserialised on its own — and each card whose `arena_id` is `null` is dropped on the
fly. Of the first three lines, only the first, a `Forest` from `blb`, had one. Only what a
decklist line needs is written out — `arena_id`, `name`, `set`, `collector_number` — plus the
time of the download. The raw file never reaches the disk.

**`set` comes in lower case** (`blb`), where a decklist line writes it in upper case
(`Languish (JMP) 246`). The index can keep Scryfall's value; upper-casing it is the renderer's
job.

*Measured on the 2026-12-04 file.* Of its 120,279 cards, 19,830 carry an `arena_id`, and every
one of the 25 distinct cards in the history's four decks was among them. What the index has to
be ready for:

- **An `arena_id` is not always unique.** 19,808 distinct ids for 19,830 cards: 22 ids appear
  twice. In 20 of them it is the same card in two printings, often a promo or an Arena-only set
  beside the paper one (Siege Rhino in `ea1` and `ktk`); either gives the same name. In 2 the
  cards differ: 68814 is both Doublecast (`xana`) and Urza's Bauble (`ana`), and 75890 both
  Encroaching Wastes (`pa1`) and Plains (`ana`). Those are errors in Scryfall's data, and which
  one Arena means cannot be told from Scryfall alone. The index needs a rule for a repeated id
  instead of failing on it; the rule is below.
- **`name` is always English.** 76 cards with an `arena_id` are Japanese printings and 10
  Phyrexian; their own-language name is in `printed_name`, and `name` is still the English one.
- **Tokens carry an `arena_id` too**, in sets such as `trix`; so do split and double-faced
  cards, with both halves in `name`.

A sample of these cases is the fixture `scryfall-default-cards-sample.jsonl`.

**A repeated `arena_id` is resolved by name**, decided on 2026-12-04:

- **Same name on every card that has the id**: one of them is kept. The name is what a diff
  shows, and it is not in doubt.
- **Different names**: none is kept, and the id reads as unknown, shown raw, unless 17Lands' card
  list has it (see below). Picking one would risk showing Urza's Bauble in a deck that holds
  Doublecast, and could flip from one download to the next with the order of the file. A visible
  gap is better than a wrong name, as with `Format: unknown`.

Which printing to keep when the name agrees and the set does not (Siege Rhino in `EA1` or
`KTK`) does not matter for a diff, and little for the export: Arena may import another printing
anyway (see "Importing a deck").

### Names are in English

Scryfall serves a card in another language as another printing:
`GET /cards/{set}/{collector_number}/{lang}`, such as `/cards/mar/20/es`. *Observed on
2026-12-04*, with Reanimate (MAR) 20:

- The translated name is in **`printed_name`** ("Reanimar"); `name` stays "Reanimate".
- **The Spanish printing has no `arena_id`.** Only the English one, and Arena's own Japanese
  printings, carry it. Getting from `104871` to "Reanimar" means joining printings, by
  `oracle_id`, which both share, or by set and collector number.
- **Not every card has one.** `/cards/sta/92/es` answers "No card found": Duress was never
  printed in Spanish in that set. Joining by `oracle_id` covers more, since any Spanish printing
  of the card will do, but a card that exists only on Arena never has one.
- `default_cards` holds no other-language printings. `all_cards` does, at 408 MB compressed
  against 81 MB.

**The index keeps the English `name`, decided on 2026-12-04.** It is what the clipboard export
needs: Arena accepts a list with Spanish names, but in the experience of the author, who plays
the client in English partly for that reason, such an import does not work reliably. A
translated name could be added later as an optional field, for display only, never for export.

The index lives in the app's local data folder (`SpecialFolder.LocalApplicationData`), not in
the repository: committed, it would go stale with the next set and force a release just to
update data.

What is kept there is the index already built, one printing per id after the rule for repeated
ids, together with the time of the download. A refresh replaces the whole file; nothing is merged
into an older one. A file that is missing reads as no index, and so does one that cannot be read,
such as one cut short by a crash mid-write: either way the next step is a download, the same as
on a first run, so a broken file costs one download and never stops the tool.

### When to refresh it

Not on every launch, and not by comparing dates. Scryfall regenerates its bulk files daily,
since they carry prices, so their `updated_at` changes every day while the cards themselves
change only when a set releases.

The signal is an **unknown card**. If every id in a save is in the index, there is nothing to
refresh and no network call is made, which covers almost every run. A card that is missing is
almost always one from a set released since the last download, so that is what triggers a new
one:

1. No index yet: download.
2. Resolve a deck's cards against the index, whenever one is shown, exported or described in
   a commit message. A save is never lost to this: on a first run the commit waits for the
   download, and a download that fails commits with raw ids (see
   [architecture.md](architecture.md#the-commit-message)).
3. An id is unknown: download once more and retry.
4. Still unknown: show the raw id, a visible gap rather than a dropped card, the same way a
   missing format degrades. The stored snapshot is unaffected: it holds ids either way.

Step 3 does not run again if the last download is less than a day old. Some Arena cards may
never get an `arena_id` on Scryfall, and without that limit each save containing one would
download the whole file again.

A failed download never takes away names the tool already had. With an older index, it keeps
using that one and leaves the file as it was; with none, every id shows raw and everything else
still works. A failed download is anything that keeps Scryfall's index from arriving whole: a
request that fails or times out, a connection that drops halfway through the bulk file, which is
read as it streams in, a gzip that will not decompress, or a listing that is not JSON or no
longer names the file. Scryfall is a third party, and its format can change as Arena's log does.
A cut in the middle of the bulk file is caught by HTTP, not by the decompression: `GZipStream`
ends quietly on truncated data and returns the lines it has, so it would never report it. Only a
file already broken on Scryfall's side, served whole, would get through, and nothing here can
tell it apart. The downloader reports all of them as one `ScryfallDownloadException`, with the original
exception inside and a message that says which step broke and how many lines of the bulk file
had been read. The lookup catches only that one, and logs a warning naming the ids left
unresolved, so falling back is never silent. A cancellation reaches whoever asked for it, and a
bug is not hidden.

A download that arrives but cannot be saved, for lack of space or permission, is not a failed
download. The new index is used for the rest of the run, and the file on disk stays as it was.

Each run tries to download at most once, whether that attempt worked or not, so a run that
resolves several decks while offline does not retry for each one. The next run tries again.

Split cards come back with both halves in the name — `Sea Gate Restoration // Sea Gate, Reborn`
— and some Arena-only reprints carry set codes such as `EA1` that exist nowhere in paper. Both
render fine; whether they *re-import* into Arena cleanly is untested.

### 17Lands' card list

[17Lands](https://www.17lands.com/public_datasets) publishes a card list of its own among the
helper files of its public data sets, described there only as a map "from the internal MTGA id
used in replay data to more useful data". No description of its columns was found, so this one is
unofficial: it says what the file held, and any of it can change without notice.

`GET https://data.17landscapes.com/analysis_data/cards/cards.csv` answers with a plain CSV, not
compressed, as `text/csv`. *Measured on 2026-12-23*, on the file last modified on 2026-11-26:
1.8 MB, 27,423 cards after a header line, UTF-8 without a byte order mark, lines ending in CRLF.

| Column | Holds | Observed |
| --- | --- | --- |
| `id` | Arena's card id, Scryfall's `arena_id` | An integer, never empty and never repeated. The file is not sorted by it. |
| `expansion` | Set code, in upper case | Never empty. Tokens carry a `T` before the set's code (`TMID`), nearly always. |
| `name` | English name | Never empty. In quotes when it holds a comma or a quote, and an inner quote is doubled. |
| `rarity` | Rarity, in lower case | `common`, `uncommon`, `rare`, `mythic`, `basic` or `token`. |
| `color_identity` | Colours as letters | In alphabetical order, not Magic's: `UW`, `BGRUW`. Empty when colourless. |
| `mana_value` | Mana value | Always an integer, 0 to 15. On a split card, both halves added up. |
| `types` | Type line | With a hyphen: `Creature - Human Cleric`. Empty on 26 cards, such as The Ring. |
| `is_booster` | Not explained | `True` or `False`. |

There is **no collector number**. No field spans two lines, so the file can be read line by line,
but 3,551 names hold a comma, so a line cannot be split on commas alone.

*Compared with the index built from Scryfall on 2026-12-20*, which has 20,572 ids: 20,517 are in
both, 6,906 only in 17Lands' list (1,317 of them tokens) and 55 only in Scryfall's. Where both
have the id, they do not always agree:

- **A double-faced card or one with an adventure has only its first name.** `Search for Azcanta`
  here is `Search for Azcanta // Azcanta, the Sunken Ruin` on Scryfall, and so with 710 cards.
  The second name has a row and an id of its own: `Azcanta, the Sunken Ruin` is 66111. Split
  cards do carry both halves (`Life // Death`).
- **Rebalanced cards start with `A-`**, 359 in all. For 23 of them Scryfall gives the same id to
  the name without it (`A-Unholy Heat`, `Unholy Heat`).
- **Set codes differ on 867 cards.** Alchemy sets go by year (`Y25`, Scryfall's `ydsk` and
  `yblb`), and many reprints carry the original set (`MH2`, Scryfall's `j21`).
- **Three ids name different cards**: 68802 (Goblin Grenade here, Dismember on Scryfall), 69118
  (Ogre Painbringer, Winds of Abandon) and 75567 (Infuriate, Mind Twist). Arena's own
  database, looked at on 2026-12-23, agrees with 17Lands on the three.
- **A few names are not card names**: `[Land]`, `[Face-Down Card]`, `[Day]` and `[Night]`, all
  listed as tokens of `ANA`. Their ids are not in Arena's own database. One name is
  damaged: `Bespoke Bō` reads `Bespoke B?`.

**It completes Scryfall's index, decided on 2026-12-23.** Only the ids that index lacks are taken,
with their name and set and no collector number; where both have one, Scryfall's stays, wrong
names included, since they are three. In the author's decks, 16 ids had no name with Scryfall
alone, Chrome Mox (SPG) among them, and none after completing it. Second faces, tokens and the
names that are not cards come in too: no deck asks for them, so they are not filtered.

It is downloaded with Scryfall's file, never on its own. If it cannot be had, that is not a failed
download: the index is Scryfall's alone, saved as usual, and the cards it lacks show as raw ids
until the next refresh.

A sample is the fixture `17lands-cards-sample.csv`.

### Terms of use

**Wizards of the Coast's Fan Content Policy** (read on 2026-12-04; the page says it was last
updated on 15 November 2017, at
[company.wizards.com/en/legal/fancontentpolicy](https://company.wizards.com/en/legal/fancontentpolicy))
covers anything made from Wizards' IP, which it defines to include cards, text and files. Card
names fall under it, wherever they are read from. What applies here:

- **It must be free**: no payment, subscription or e-mail registration to use it. Donations and
  ads are allowed if they do not get in the way. MIT and free, the project meets that.
- **No implied endorsement, and no Wizards logos or trademarks** — the MTG and MTGA logos and the
  mana symbols among them. Hence the project's name, with no "Magic", "MTG" or "Arena" in it.
- **A notice is required**, saying the work is unofficial Fan Content permitted under the
  policy, not approved or endorsed by Wizards, and that portions of the materials are Wizards'
  property. It is in the README.
- **Software and tools are not mentioned**, nor Arena or game files. The policy says what it does
  not cover needs written approval, and that Wizards may withdraw permission at any time. Tools
  like this one have long relied on it all the same; that is a judgement, not a guarantee.

**Scryfall's terms** (read on 2026-12-04, in a browser: the docs answer automated clients with
`403 Forbidden`, the API does not). Its data is offered free, under the Fan Content Policy, "for
the primary purpose of creating additional Magic software". The rules, from
[scryfall.com/docs/api](https://scryfall.com/docs/api),
[rate-limits](https://scryfall.com/docs/api/rate-limits) and
[bulk-data](https://scryfall.com/docs/api/bulk-data):

- **No implied endorsement**, and no Scryfall logo. Saying where the data comes from is fine; the
  README does.
- **No paywall**: no payment, survey, subscription or sign-up in exchange for the data.
- **No repackaging, republishing or proxying the data.** The software has to add value of its
  own. The index is derived from the bulk file and stays on the user's machine; it is never
  committed or shipped, which keeps it on the right side of that line.
- **No new games** made from the data.
- **Every request to `api.scryfall.com` sends a `User-Agent` naming the application and its
  version**, such as `DeckTimeMachine/0.1`, never one an HTTP library picks, **and an
  `Accept`**, for which `*/*` is enough.
- **Rate limits**: 10 requests a second on the endpoints used here. An `HTTP 429` blocks access
  for 30 seconds and must not be ignored. The files on `*.scryfall.io` have no rate limit.
- **Cache for at least 24 hours.** Bulk files are rebuilt every 12 to 24 hours, mostly for
  prices, and the file's URL changes each time, so it is always taken from the listing. Names and
  other gameplay data change far less: Scryfall suggests once a week or after a set release.
  The refresh rule above, an unknown card and at most once a day, stays within both.
- The bulk files hold every card type, tokens, planar cards and joke cards included. Only those
  with an `arena_id` matter here.
- The image rules (no cropping, no watermarks, the artist kept) do not apply: the tool shows no
  images.

**17Lands' terms** (read on 2026-12-23). Its public data sets are under
[CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) unless otherwise noted: they can be
used and shared, giving credit, linking the licence and saying what was changed. Its
[usage guidelines](https://www.17lands.com/usage_guidelines) discourage automated scraping of the
site's API without explicit permission and point to the public data sets instead, so the card
list is the only thing to take from 17Lands.

### Arena's own card database

*Observed, December 2026.* The client ships one, as SQLite:
`MTGA_Data/Downloads/Raw/Raw_CardDatabase_<hash>.mtga`, under the game's install folder (267 MB,
27,724 cards, 1,342 of them tokens). `Cards.GrpId` is the Arena id; `ExpansionCode` and
`CollectorNumber` are on the same row, and the name is in `Localizations_enUS`, joined by
`TitleId`. One name can have several rows, some with `<nobr>` tags. A list written from it was
imported correctly by the client. It is as private and unstable as the log.

Whether it or Scryfall covers more of a real library has not been measured.

**The index is built from Scryfall, decided on 2026-12-04.** Arena's database is not offered by
the client the way the log is (see "No elevated privileges, ever" in
[architecture.md](architecture.md)), its schema is undocumented and may change with any update,
its file name changes with a hash, and it sits in the install folder, which would need a locator
of its own on every platform. Scryfall's API is public and documented. Its one real advantage,
Arena's own set codes, can be measured once a Scryfall index exists to compare with. The
undocumented schema is also a signal, not only a risk: were Wizards willing to have the database
read, it would at least publish the schema, as it offers a switch for the log.

## Expect it to break

This is debug output, not a contract. The schema changes between client builds with no notice
and no changelog, and several reference parsers have been archived precisely because keeping up
became unsustainable.

Design accordingly:

- Fail soft. An entry you cannot parse is skipped and logged, not fatal.
- Never assume a field exists. Never assume the shape is the shape you saw last patch.
- Keep real log fragments as test fixtures, so a format change surfaces as a failing test
  rather than a silent gap in someone's deck history. The ones this project keeps, with their
  provenance, are in [`tests/MagicDiff.Tests/Fixtures/`](../tests/MagicDiff.Tests/Fixtures/).

## Reference parsers

Worth reading, not necessarily worth depending on — and **check the licence before copying
anything**, since this project is MIT:

- **[mtgatool/mtgatool-desktop](https://github.com/mtgatool/mtgatool-desktop)** (TypeScript,
  **GPL-3.0**) — the most actively maintained tracker as of September 2026. Its
  `src/background/onLabel/` directory is effectively a catalogue of log labels, one file per
  event, and is the fastest way to find out what an event is called. Its labels are reliable
  leads — `DeckUpsertDeckV3` was found this way — but its *types* are not a specification: its
  `StartHook` interface declares no `Decks` key and a `DeckSummary` shape that the live payload
  does not match. GPL: read it, do not port it.
- **[manasight/manasight-parser](https://github.com/manasight/manasight-parser)** (Rust, with
  WASM bindings). Its blog post *"Everything We Know About the MTG Arena Log File in 2026"* is a
  useful orientation, though it already disagrees with the observed payload in places.
- **[rconroy293/mtga-log-client](https://github.com/rconroy293/mtga-log-client)** (Python) — the
  official 17Lands client.
- **MTGAHelper** — MIT, so the only one here whose code could actually be reused.
- **[gathering-gg/parser](https://github.com/gathering-gg/parser)** (Go) — unmaintained since
  2019, but its `ArenaDeck` / `ArenaDeckCard` types document the older structure well.
- Older still: `mtgatracker`, `di-wu/mtga`, `kelesi/mtga-utils`.

Tapps Tracker is AGPL-3.0 and macOS/Windows only; mentioned because it documents the
"Detailed Logs (Plugin Support)" mechanism unusually clearly.

## Staying on the right side of the line

Reading a local log the user opted into writing is passive and well-precedented. The lines this
project does not cross: no modifying or injecting into the client, no automating gameplay, no
redistributing the game's assets, and no naming or branding that implies an official
affiliation.
