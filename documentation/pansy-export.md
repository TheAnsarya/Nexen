# Pansy export

Nexen can record a [Pansy](https://github.com/TheAnsarya/pansy) disassembly file
while you play, without the debugger being open. It is **off by default**.

## Setup

Open the debugger settings and go to **Integration**. The Pansy options are at
the top.

| Option | Default |
|---|---|
| Record data and save a `.pansy` file for the running game | Off |
| Auto-save interval in minutes (0 disables periodic saves) | 5 |
| Save when the game is closed or another game is loaded | On |
| Compress sections | On |

Save on close works independently of the interval.

The file is saved as `<rom name>.pansy` in the Debugger folder
(**Settings > Folders > Pansy exports**). While recording is enabled,
**Debugger > Workspace > Save Pansy data as...** exports to a file you choose.

## What is exported

- Code/data map (CDL) with opcode, jump-target and subroutine-entry flags
- Cross-references: jsr, jmp, branch, read and write
- Labels and comments, including saved debugger workspace data
- Memory regions and metadata
- Source mappings, if the debugger has loaded source files and a symbol provider
  (PRG ROM mappings only)
- SNES CPU state (see below)

### SNES CPU state

The M and X flags, data bank and direct page are recorded at the CPU address of
each executed PRG ROM opcode. The flags are needed to decode variable-width
instructions, and the data bank and direct page help resolve memory references.

Every distinct state seen at an address is kept. The file does not say which
bank mapping or context each one belongs to, so a consumer such as Peony may use
only one state per address.

## Saving and merging

A snapshot is taken on the emulation side, then serialization, merging,
compression and file writes happen in the background. Closing Nexen normally
waits for queued exports to finish.

An export merges with a matching existing file, so observations from earlier
sessions are kept. If the existing file is for a different ROM, is damaged, or
contains something Nexen does not support, it is left unchanged and an error is
reported.

## Performance

When recording is off, the supported CPU hooks only perform a null check. When
it is on, recording runs inline with emulation and has a measurable cost at
uncapped speed. Taking a snapshot also costs some time.

To compare throughput with recording off and on, see
[Development](development.md#pansy-benchmark).

## Limitations

- Only the main CPU is recorded.
- GBA and WonderSwan record no control-flow cross-references.
- GBA ARM/THUMB state, data types and bookmarks are not exported.
- At most 524,288 distinct cross-references are kept per session.
