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
Quick slot 1 uses `F2` to save and `F3` to load; quick slot 2 uses
`Shift+F2` and `Shift+F3`. Each quick slot keeps its ten newest saves in
`SaveStates/<game>/Slot1` or `Slot2`; older entries can be loaded or deleted
from the picker. Existing quick-slot files remain loadable whenever that
slot's new history is empty.
On Windows, run `python scripts\test_quickslots.py` after building the Release
native library to check rotation and legacy-slot compatibility.

## License

Nexen is available under the GPL V3 license.  Full text here: <http://www.gnu.org/licenses/gpl-3.0.en.html>

Copyright (C) 2014-2025 Sour

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program.  If not, see <http://www.gnu.org/licenses/>.
