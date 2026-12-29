# Development

See [COMPILING.md](../COMPILING.md) to build Nexen. The commands below are for
Windows and use the Release native library,
`bin\win-x64\Release\NexenCore.dll`.

## Tests

These test harnesses take the path to the native library:

```powershell
$core = "$PWD\bin\win-x64\Release\NexenCore.dll"

dotnet run --project Tests\LabelFormatTests -c Debug -p:Platform=x64 -- $core
dotnet run --project Tests\SaveStatePickerTests -c Debug -p:Platform=x64 -- $core
dotnet run --project Tests\PansyTests -c Debug -p:Platform=x64 -- $core <nes-rom> [snes-rom]

# Quick-slot rotation and legacy compatibility
python scripts\test_quickslots.py $core
# Save-state listing
python scripts\test_savestate_listing.py $core
```

ROMs are not included in the repository.

A manual save-state checklist is in
[~manual-testing/savestate-testing.md](../~manual-testing/savestate-testing.md).

## Pansy benchmark

```powershell
dotnet run --project Tests\PansyTests -c Debug -p:Platform=x64 -- $core <nes-rom> <snes-rom> --benchmark
```

It alternates recording off and on, three samples each, for both games and a
synthetic NES RAM loop. Compare runs on the same machine with no builds running
at the same time.

## Profile-guided optimization

See [PGOHelper/PGOGames](../PGOHelper/PGOGames/readme.md).

## Logging

The UI logs through `Nexen.Utilities.Log` to the console and to `nexen-log.txt`
in the data folder.

## Continuous integration

The [Build Nexen](../.github/workflows/build.yml) workflow runs on every push and
uploads build artifacts for Windows, Linux, AppImage and macOS. See
[COMPILING.md](../COMPILING.md) for the current state of each platform.
