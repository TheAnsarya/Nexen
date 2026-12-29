## Windows

Requirements:

- Visual Studio 2026 with the C++ desktop workload and the v143 toolset
- [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0)

In Visual Studio:

1) Open `Nexen.sln`
2) Compile as `Release`/`x64`
3) Set the startup project to the `UI` project and run

Or from a Developer PowerShell:

```powershell
msbuild Nexen.sln /restore /m /p:Configuration=Release /p:Platform=x64
.\bin\win-x64\Release\Nexen.exe
```

## Linux

**The Linux build currently fails**, with both Clang and GCC, on C++20 `char8_t`
errors in `Utilities/FolderUtilities.cpp`. The steps below are how the build is
run.

To build under Linux you need a version of Clang or GCC that supports C++20.

Additionally, SDL2 and the [.NET 11 SDK](https://learn.microsoft.com/en-us/dotnet/core/install/linux) must also be installed.

Once SDL2 and the .NET 11 SDK are installed, run `make` to compile with Clang.
To compile with GCC instead, use `USE_GCC=true make`.  
**Note:** Nexen usually runs faster when built with Clang instead of GCC.


## macOS

The macOS build has not been verified against the current code. It uses the same
`makefile` as Linux.

To build macOS, install SDL2 (i.e via Homebrew) and the [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0).

Once SDL2 and the .NET 11 SDK are installed, run `make`.