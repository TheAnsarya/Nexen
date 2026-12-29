# Nexen

**Nexen is not Mesen.**

Nexen is a multi-system emulator (NES, SNES, Game Boy, Game Boy Advance, PC Engine, SMS/Game Gear, WonderSwan).

Nexen uses its own executable, native library, application identifiers and
`Nexen2` data folder. Settings and integrations from the earlier names are not
migrated automatically.

## Platform status

| Platform | Status |
|---|---|
| Windows x64 | Builds |
| Linux x64 and ARM64, including AppImage | Builds |
| macOS Intel and Apple silicon | Builds |

## Downloads

No release has been published from the current code. The versions on the
[releases page](https://github.com/TheAnsarya/Nexen/releases), up to v1.4.43,
were built from the earlier codebase (the `old-work` branch) and do not match
this documentation.

To run the current code, [build it](COMPILING.md), or download an artifact from a
[Build Nexen](https://github.com/TheAnsarya/Nexen/actions/workflows/build.yml)
run. Pushing a `v*` tag builds every platform and creates a draft release.

## Features

- **[Save states](documentation/save-states.md)**: timestamped saves, two quick
  slots with history, auto-save and recent play saves, and a picker with type
  filters.
- **[Pansy export](documentation/pansy-export.md)**: record code/data maps,
  cross-references, labels and SNES CPU state while you play.
- **[Debugger](documentation/debugger.md)**: label colors, `.nexen-labels` files,
  selectable tooltips and on-demand profiling.
- **[Interface and settings](documentation/interface.md)**: Game Select, several
  inputs per controller button, a Folders menu and Nexen's own data folder.
- **[ROM utilities](documentation/rom-utilities.md)**: a standalone binary file
  comparison tool.

## Documentation

- [Compiling](COMPILING.md)
- [Development: tests, benchmarks and CI](documentation/development.md)
- [`.nexen-labels` format](UI/Debugger/Labels/nexen-labels-format.md)
- [SteamOS](SteamOS.md)

## License

Nexen's project code is available under the [Unlicense](LICENSE).
Third-party components retain their own licenses and notices, including GPL
and LGPL terms where applicable; see the application's About window and
the notices in their source files.
