# Save states

## Shortcuts

These are the default bindings. They can be changed in the shortcut key settings.

| Key | Action |
|---|---|
| `F1` | Save State: create a new manual save |
| `Shift+F1` | Load State: open the save-state picker |
| `F2` / `F3` | Quick save / quick load, slot 1 |
| `Shift+F2` / `Shift+F3` | Quick save / quick load, slot 2 |
| `Ctrl+S` / `Ctrl+L` | Save state to a file / load state from a file |

Nexen's old numbered-slot shortcuts are not used, and any bindings they had are
cleared so they cannot collide with the quick slots.

## Types of save

Each game has its own folder, `SaveStates/<game>/`, with a sub-folder per type.

| Type | Folder | Created | Kept | Badge |
|---|---|---|---|---|
| Manual | `Manual` | When you press `F1` | All | Blue |
| Auto-save | `Auto` | Every 20 minutes by default | 20 newest | Green |
| Recent play | `RecentPlay` | Every 5 minutes | 5 newest | Orange |
| Quick slot 1 | `Slot1` | When you press `F2` | 10 newest | Purple |
| Quick slot 2 | `Slot2` | When you press `Shift+F2` | 10 newest | Purple |

Auto-save can be disabled, or its interval changed, in Preferences. Recent play
saves are independent of that setting.

Quick load restores the newest save in the slot. If you delete it, the next
newest is loaded instead.

## The save-state picker

- Saves are listed newest first, each with a screenshot and timestamp.
- The colored buttons at the top left filter the list: All, Manual, Auto-save,
  Recent play and Quick slots.
- Click a save to load it. Right-click it to delete it.
- **Pause Loaded Game** makes the loaded game start paused.

The picker reads save metadata when it opens and loads previews only for the
page on screen. The current game's list is kept up to date in the background,
and changing filters reuses it.

## Files and compatibility

Save files use the `.nexen-save` extension and are named by date and time. Saves
made in the same second get `_02`, `_03`, and so on.

`.mss` states remain loadable. Numbered slot files are still loaded by quick load
while that slot has no saves in its folder. Loose `auto_` and `recent_` files in
a game's folder are moved into `Auto` and `RecentPlay` when its saves are listed.

### Optional migration scripts (Windows)

Both scripts do a dry run unless you add `--apply`. Close Nexen first.

```powershell
# Rename .mss files to .nexen-save
python scripts\migrate_savestate_extensions.py "C:\path\to\SaveStates"

# Move loose timestamped saves into their type folders
python scripts\migrate_savestate_folders.py "C:\path\to\SaveStates"
```
