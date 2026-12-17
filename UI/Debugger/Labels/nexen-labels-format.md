# Native `.nexen-labels` format

Integers are unsigned and little-endian. Strings are a `u16` UTF-8 byte
length followed by exactly that many UTF-8 bytes (maximum 65535 bytes).

## Header and metadata

| Offset | Size | Field |
|---|---:|---|
| 0 | 8 | ASCII `NXLABEL` followed by NUL |
| 8 | 2 | Version: `0x0200` (v2) |
| 10 | 1 | Console type |
| 11 | 1 | Flags: bit 0 means gzip-compressed label data |
| 12 | 4 | ROM PRG CRC32; zero means unknown |
| 16 | 4 | Label count |
| 20 | 4 | Absolute offset of label data |
| 24 | 4 | Uncompressed label data size |
| 28 | 4 | Reserved |
| 32 | variable | ROM name string, then ROM filename string |

Label data extends from its declared offset to the 8-byte footer. The footer
contains the CRC-32/ISO-HDLC of all preceding file bytes as a little-endian
`u32`, followed by ASCII `NXLE`. Gzip uses its usual CRC32 and size trailer.

## Label records

Exactly the header's label count records occur in the uncompressed data. Each
v2 record contains `u32` address, `u32` length, a memory type name string
(for example `NesInternalRam`), `u16` label flags, label string, comment
string, and a color marker byte. The marker is `0` for no color, or `1`
followed by a little-endian `u32` color in `0xAARRGGBB` form. Thus transparent
black (`0x00000000`) is distinct from no color. Memory type names avoid
depending on enum numbering across branches; unknown names are rejected.

The reader accepts v2 gzip or uncompressed data. The writer emits uncompressed
v2, including ROM name, filename, and console type; its ROM CRC is zero
(unknown). Historical v1 (`0x0100`) files are rejected because their numeric
memory type assignments changed between branches without a version change.
Import an `.mlb` file instead. Older v1-only readers cannot read v2 files.
