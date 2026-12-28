# Nexen

Nexen is a multi-system emulator (NES, SNES, Game Boy, Game Boy Advance, PC Engine, SMS/Game Gear, WonderSwan) for Windows, Linux and macOS.

## Releases

Releases are available on the [Nexen releases page](https://github.com/TheAnsarya/Nexen/releases).

## Development Builds

[Development builds](https://github.com/TheAnsarya/Nexen/actions/workflows/build.yml) are available from GitHub Actions when the workflow has run.

Nexen uses its own executable, native library, application identifiers, and default `Nexen2` data folder. Existing settings and integrations using the previous names are not migrated automatically. Check for updates opens the Nexen releases page; automatic updates are not currently available.

**SteamOS**: See [SteamOS.md](SteamOS.md)

## Compiling

See [COMPILING.md](COMPILING.md)

## Save states

`F1` creates a manual save, and `Shift+F1` opens the save-state picker.
These will be in the `Manual` sub-folder and tagged as `Manual` saves.
Quick slot 1 uses `F2` to save and `F3` to load; quick slot 2 uses
`Shift+F2` and `Shift+F3`. Each quick slot keeps its ten newest saves in
`SaveStates/<game>/Slot1` or `Slot2`; older entries can be loaded or deleted
from the picker. Existing quick-slot files remain loadable whenever that
slot's new history is empty. Every 5 minutes there is a `Recent PLay` save.
Every 30 minutes (adjustable) there is an `Auto-save`.
New save states use the `.nexen-save` extension; legacy `.mss` states remain
loadable. Saves in the same second use `_02`, `_03`, and so on.
On Windows, run `python scripts\test_quickslots.py` after building the Release
native library to check rotation and legacy-slot compatibility.
The load-state picker reads save metadata when opened and loads previews only
for the current page. The current game's list is kept up to date in the
background, including while the picker is closed. Opening the picker also
refreshes the list, and filter changes reuse it.

Debugger labels can be exported as `.nexen-labels` files, including optional
label colors. Enable label highlighting in Memory Viewer to see their colors
and separation. Legacy `.mlb` files can still be imported; older v1 binary
`.nexen-labels` files cannot be imported safely.
The [label format specification](UI/Debugger/Labels/nexen-labels-format.md)
describes the binary format and its version compatibility.

## Pansy export

Nexen can record a [Pansy](https://github.com/TheAnsarya/pansy) disassembly
file (`<rom name>.pansy`, saved in the Debugger folder) while you play. It
contains the code/data map (CDL with opcode, jump-target and sub-entry flags),
cross-references (jsr/jmp/branch/read/write), labels, comments, memory regions,
available source mappings from the debugger's loaded symbol provider, and metadata.
Saved debugger workspace labels and comments are included even when the
debugger is closed. Use Settings > Folders > Pansy exports to open their folder.

Configure it at the top of Debugger Settings > Integration: enable/disable,
auto-save interval in minutes (0 disables periodic saves), save on unload, and
compression. Save on unload is independent of the periodic interval.
While recording is enabled, use Debugger > Workspace > Save Pansy data as...
to export to a chosen file.
It is off by default. When off, supported CPU hooks perform a null check;
when on, recording runs inline and has measurable uncapped performance overhead.
Snapshots are captured before a game unloads; serialization, merging,
compression and file writes run in the background. Normal application shutdown
waits for queued exports. Snapshot capture and recording still take time.
Exports merge supported sections from existing matching Pansy files, retaining
earlier observations. An incompatible, malformed, or unsupported existing file
is left unchanged and an error is reported instead of discarding its data.

Limitations: only the main CPU is recorded; GBA/WS record no control-flow
cross-references, and GBA ARM/THUMB state, data types and bookmarks are not
exported. SNES CPU state is recorded at executed PRG ROM opcode CPU addresses;
its M/X flags are needed to decode variable-width instructions, and its data
bank and direct page help resolve memory references. Distinct states observed at
the same CPU address are retained, but the file does not identify their bank
mapping or select a context; consumers such as Peony may use only one state per
address. Source mappings
require source files and a symbol provider loaded in the debugger, and include
only mappings to PRG ROM. The recorder retains at most 524,288 distinct
cross-references per session.

For a repeatable uncapped throughput comparison, run
`dotnet run --project Tests\PansyTests\PansyTests.csproj -c Debug -p:Platform=x64 -- <NexenCore.dll> <nes-rom> <snes-rom> --benchmark`.
It alternates recording off/on for three samples each on both games and a
synthetic NES RAM loop; compare runs on the same machine without concurrent builds.

## License

Nexen's project code is available under the [Unlicense](LICENSE).
Third-party components retain their own licenses and notices, including GPL
and LGPL terms where applicable; see the application's About window and
the notices in their source files.
