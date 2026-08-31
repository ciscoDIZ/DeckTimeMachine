# Reading decks out of MTG Arena

Notes on where deck data comes from, gathered while building this tool. If you are writing your
own Arena parser, this is most of what you need to know up front.

## There is no API

Wizards of the Coast publishes no public API for decklists — no REST endpoint, no GraphQL, no
SDK, and Gatherer offers no programmatic access either. Do not spend time looking for one.

Every third-party Arena tool that exists reads the client's local log file. That is the whole
ecosystem's approach, and it is the approach here.

## The log file

The file is `Player.log`. (The older `output_log.txt` is dead — it is neither used nor updated
by current clients.)

| OS | Path |
| --- | --- |
| Windows | `%USERPROFILE%\AppData\LocalLow\Wizards Of The Coast\MTGA\Player.log` |
| macOS | `~/Library/Logs/Wizards Of The Coast/MTGA/Player.log` |
| Linux | Inside the Wine/Proton prefix, e.g. `~/Games/mtg-arena/drive_c/users/<user>/AppData/LocalLow/Wizards Of The Coast/MTGA/Player.log` or `~/.steam/steam/steamapps/compatdata/<appid>/pfx/drive_c/users/steamuser/AppData/LocalLow/...` |

On Linux there is no canonical path: it depends entirely on how the user installed the game.
Probe the known locations, then always offer a manual path setting as a fallback.

## Detailed Logs must be on

Arena writes full decklists only when **Detailed Logs (Plugin Support)** is enabled, in
Options -> Account. It is **off by default**. Without it the log still exists, but the deck
payloads are not there.

This setting is the reason passive log reading is a legitimate integration path rather than a
workaround: the client ships an explicit toggle for third-party tooling.

## Format

The log interleaves plain Unity output with JSON from the GRE (the game engine protocol),
delimited by `[UnityCrossThreadLogger]` headers. A single logical entry is a header line
followed by a JSON body that may span many lines.

The standard way to parse it:

1. Scan for a `[UnityCrossThreadLogger]` header and read the event name from it.
2. Accumulate the following lines and extract the JSON body by **counting brace depth**, while
   respecting string literals so that a `{` inside a card name does not corrupt the count.
3. A new header closes the previous entry, whether or not its JSON ever balanced.

The event of interest is the deck update event, emitted **on each save** in the deck builder —
not on every keystroke. It carries the complete deck: mainboard and sideboard, as card IDs with
quantities. One save maps naturally to one commit.

Card IDs are Arena's own numeric identifiers. Resolving them to names requires either the
client's local card database or an external source such as Scryfall.

## Expect it to break

This is debug output, not a contract. The schema changes between client builds with no notice
and no changelog, and several reference parsers have been archived precisely because keeping up
became unsustainable.

Design accordingly:

- Fail soft. An entry you cannot parse is skipped and logged, not fatal.
- Never assume a field exists. Never assume the shape is the shape you saw last patch.
- Keep real log fragments as test fixtures, so a format change surfaces as a failing test
  rather than a silent gap in someone's deck history.

## Reference parsers

Worth reading, not necessarily worth depending on:

- **[manasight/manasight-parser](https://github.com/manasight/manasight-parser)** (Rust, with
  WASM bindings) — the most modern and actively maintained as of mid-2026. Its blog post
  *"Everything We Know About the MTG Arena Log File in 2026"* is the first place to check for
  current format details.
- **[rconroy293/mtga-log-client](https://github.com/rconroy293/mtga-log-client)** (Python) — the
  official 17Lands client.
- **[gathering-gg/parser](https://github.com/gathering-gg/parser)** (Go) — unmaintained since
  2019, but its `ArenaDeck` / `ArenaDeckCard` types document the structure well, including the
  two historical deck payload variants.
- Older still: `mtgatracker`, `di-wu/mtga`, `kelesi/mtga-utils`.

## Staying on the right side of the line

Reading a local log the user opted into writing is passive and well-precedented. The lines this
project does not cross: no modifying or injecting into the client, no automating gameplay, no
redistributing the game's assets, and no naming or branding that implies an official
affiliation.