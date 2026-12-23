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

## ROM utilities

The standalone ROM Utilities project compares two binary files at matching
offsets. Launch it without arguments for the GUI, or use:

```
dotnet run --project RomUtilities -- <first-file> <second-file> [<first-byte> <second-byte>]
```

The bytes are hexadecimal (for example `29`, `$29`, or `0x29`) and default to
`29` and `28`. Each result shows the hex offset and both values. The GUI
displays up to 10,000 matches and reports the total; the command line prints
all matches to standard output and a summary to standard error. Only offsets
present in both files are compared; different lengths are reported. The
command exits 0 on success, 1 on file errors, and 2 for invalid arguments.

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
cross-references (jsr/jmp/branch/read/write), labels, comments, memory regions
and metadata.

Configure it under Debugger Settings > Integration: enable/disable, auto-save
interval in minutes (0 = only on game unload), save on unload, and compression.
It is off by default. When off, the emulation hot path costs a single null
check; when on, recording runs inline (roughly 15% in an uncapped benchmark)
and all file building and writing happens on background threads.

Limitations: only the main CPU is recorded; GBA/WS record no control-flow
cross-references; CPU state (SNES M/X, GBA ARM/THUMB), source maps, data types
and bookmarks are not exported.

## License

Nexen's project code is available under the [Unlicense](LICENSE).
Third-party components retain their own licenses and notices, including GPL
and LGPL terms where applicable; see the application's About window and
the notices in their source files.
