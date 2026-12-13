r"""Move loose timestamped save states into their per-game type folders.

Run on Windows with Nexen closed. The default is a dry run:
    python scripts\migrate_savestate_folders.py "C:\path\to\SaveStates"
Add --apply to move the files. Legacy numbered slots and archives are untouched.
"""

import argparse
from collections import Counter
import os
from pathlib import Path
import re
import subprocess
import sys


TIMESTAMPED_STATE = re.compile(
    r"^(?P<prefix>auto_|recent_)?\d{4}-\d{2}-\d{2}_"
    r"\d{2}-\d{2}-\d{2}(?:_\d+)?\.(?:mss|nexen-save)$"
)


def plan_moves(root: Path) -> list[tuple[Path, Path]]:
    moves = []
    for game in sorted(root.iterdir()):
        if not game.is_dir() or game.is_symlink() or game.is_junction():
            continue
        for state in sorted(game.iterdir()):
            if not state.is_file() or state.is_symlink():
                continue
            match = TIMESTAMPED_STATE.fullmatch(state.name)
            if match:
                folder = {"auto_": "Auto", "recent_": "RecentPlay", None: "Manual"}[
                    match.group("prefix")
                ]
                moves.append((state, game / folder / state.name))
    return moves


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("save_states", type=Path, help="Nexen SaveStates directory")
    parser.add_argument("--apply", action="store_true", help="move files after checking for conflicts")
    args = parser.parse_args()

    if os.name != "nt":
        parser.error("this migration is intended for Windows")
    root = args.save_states.resolve(strict=True)
    if not root.is_dir():
        parser.error("save_states must be a directory")

    moves = plan_moves(root)
    counts = Counter(target.parent.name for _, target in moves)
    print("Planned moves:", ", ".join(f"{key}: {value}" for key, value in sorted(counts.items())) or "none")
    invalid_folders = {
        target.parent for _, target in moves
        if target.parent.is_symlink() or target.parent.is_junction()
        or (target.parent.exists() and not target.parent.is_dir())
    }
    if invalid_folders:
        for folder in sorted(invalid_folders):
            print(f"Invalid destination folder: {folder}", file=sys.stderr)
        print("No files moved. Resolve destination folders before running again.", file=sys.stderr)
        return 1
    conflicts = [target for _, target in moves if target.exists()]
    if conflicts:
        for target in conflicts:
            print(f"Destination already exists: {target}", file=sys.stderr)
        print("No files moved. Resolve conflicts before running again.", file=sys.stderr)
        return 1

    if not args.apply:
        print("Dry run only. Close Nexen and use --apply to move these files.")
        return 0

    check = subprocess.run(
        ["powershell.exe", "-NoProfile", "-NonInteractive", "-Command",
         "if (Get-Process Nexen,Mesen -ErrorAction SilentlyContinue) { exit 1 }"],
        check=False,
    )
    if check.returncode:
        print("Nexen or Mesen may be running; no files moved.", file=sys.stderr)
        return 1

    completed = 0
    try:
        for source, target in moves:
            target.parent.mkdir(exist_ok=True)
            source.rename(target)
            completed += 1
    except OSError as exc:
        print(f"Migration stopped after {completed} moves: {exc}", file=sys.stderr)
        return 1
    print(f"Moved {completed} saves without overwriting existing files.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
