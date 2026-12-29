This folder is used when compiling Nexen with profile-guided optimization (PGO).
Each supported ROM put here is run for a few seconds to build the profile. Using
a variety of consoles and mappers is recommended.

Once you have added a few ROMs, run `make pgo` to produce a PGO-optimized binary
(it takes several minutes). `make pgo` uses the Linux build, which
[currently fails](../../COMPILING.md#linux).

A temporary `PGONexenHome` folder is created alongside this one for the files
written by the instrumented run.

The `PGOHelper` program trains with the debugger enabled. Passing
`--no-debugger` as its second argument, after the ROM folder, trains without it.