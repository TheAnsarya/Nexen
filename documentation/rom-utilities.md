# ROM utilities

The standalone ROM Utilities project compares two binary files at matching
offsets. Launch it without arguments for the GUI, or use:

```powershell
dotnet run --project RomUtilities -- <first-file> <second-file> [<first-byte> <second-byte>]
```

The bytes are hexadecimal (for example `29`, `$29`, or `0x29`) and default to
`29` and `28`. Each result shows the hex offset and both values. The GUI
displays up to 10,000 matches and reports the total; the command line prints
all matches to standard output and a summary to standard error. Only offsets
present in both files are compared; different lengths are reported. The
command exits 0 on success, 1 on file errors, and 2 for invalid arguments.

Its tests run with `dotnet run --project Tests\RomUtilitiesTests`.
