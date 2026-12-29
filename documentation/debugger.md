# Debugger

## Label colors

A label can have its own color. In the label editor, turn on **Custom** next to
**Label color** and pick from:

- **Theme colors** and **Standard colors**, laid out like an office color picker
- **Recent colors**
- **Colors in labels**: colors already used by the current labels

The Labels pane uses each label's color as its row background. In Memory Viewer,
enable label highlighting to see the colors; adjacent labels are separated by a
small gap.

## Label files

Labels can be exported as `.nexen-labels` files, which keep their colors. `.mlb`
files can also be imported. See the
[format specification](../UI/Debugger/Labels/nexen-labels-format.md).

## Tooltips

Tooltip text can be selected and copied.

## Profiling and access counters

The profiler and memory access counters collect data only while enabled by a
tool that uses it, so they cost less the rest of the time.

## Related

- [Pansy export](pansy-export.md)
