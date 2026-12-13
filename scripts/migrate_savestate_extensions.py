r"""Rename standalone .mss files to .nexen-save on Windows.

Dry run: python scripts\migrate_savestate_extensions.py "C:\path\to\SaveStates"
Add --apply with Nexen closed to perform the migration.
"""

import argparse
from collections import defaultdict
import os
from pathlib import Path
import re
import subprocess
import sys


TIMESTAMP = re.compile(
    r"^(?P<base>(?:auto_|recent_)?\d{4}-\d{2}-\d{2}_\d{2}-\d{2}-\d{2})"
    r"(?:_(?P<counter>\d+))?$"
)


def plan_moves(root: Path) -> list[tuple[Path, Path]]:
    moves = []

    def fail(error: OSError) -> None:
        raise error

    for current, dirs, filenames in os.walk(root, onerror=fail, followlinks=False):
        folder = Path(current)
        dirs[:] = [name for name in dirs if not (folder / name).is_junction()
                   and not (folder / name).is_symlink()]
        reserved = {name.casefold() for name in filenames}
        groups = defaultdict(list)
        for name in filenames:
            path = folder / name
            if path.suffix.lower() != ".mss":
                continue
            if path.is_symlink():
                raise ValueError(f"Cannot safely rename symbolic link: {path}")
            match = TIMESTAMP.fullmatch(path.stem)
            if match:
                number = int(match.group("counter") or "1")
                groups[match.group("base")].append((number, path))
            else:
                target = path.with_suffix(".nexen-save")
                if target.name.casefold() in reserved:
                    raise ValueError(f"Destination already exists: {target}")
                reserved.add(target.name.casefold())
                moves.append((path, target))

        for base, states in sorted(groups.items()):
            for number, path in sorted(states, key=lambda item: (item[0], len(item[1].stem), item[1].name)):
                number = max(1, number)
                while True:
                    suffix = "" if number == 1 else f"_{number:02d}"
                    target = folder / f"{base}{suffix}.nexen-save"
                    if target.name.casefold() not in reserved:
                        break
                    number += 1
                reserved.add(target.name.casefold())
                moves.append((path, target))
    return moves


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("save_states", type=Path)
    parser.add_argument("--apply", action="store_true")
    args = parser.parse_args()
    if os.name != "nt":
        parser.error("this migration is intended for Windows")
    try:
        root = args.save_states.resolve(strict=True)
        if not root.is_dir():
            raise ValueError("save_states must be a directory")
        moves = plan_moves(root)
    except (OSError, ValueError) as exc:
        print(f"Cannot plan migration: {exc}", file=sys.stderr)
        return 1
    print(f"Planned renames: {len(moves)}")
    if not args.apply:
        print("Dry run only. Close Nexen and use --apply to rename files.")
        return 0
    check = subprocess.run(
        ["powershell.exe", "-NoProfile", "-NonInteractive", "-Command",
         "if (Get-Process Nexen,Mesen -ErrorAction SilentlyContinue) { exit 1 }"],
        check=False,
    )
    if check.returncode:
        print("Nexen or Mesen may be running; no files renamed.", file=sys.stderr)
        return 1
    completed = 0
    try:
        for source, target in moves:
            source.rename(target)
            completed += 1
    except OSError as exc:
        print(f"Migration stopped after {completed} renames: {exc}", file=sys.stderr)
        return 1
    print(f"Renamed {completed} saves without overwriting existing files.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
