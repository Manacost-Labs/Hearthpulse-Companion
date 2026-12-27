"""Offline copy of settings, history and local replays into a NEW private folder.

Close Hearthpulse before copying. Use the same command with the backup as source
and another new folder as destination to rehearse restore. Never send this folder.
"""
import argparse
import json
import shutil
import sqlite3
from contextlib import closing
from pathlib import Path


def snapshot(source: Path, destination: Path) -> None:
    source = source.resolve(strict=True)
    destination = destination.resolve()
    if destination == source or source in destination.parents:
        raise ValueError("Choose a destination outside the profile")
    settings = source / "settings.json"
    database = source / "history.db"
    if settings.is_symlink() or database.is_symlink() or not database.is_file():
        raise ValueError("Expected local settings.json and history.db")
    contents = settings.read_bytes()
    if not isinstance(json.loads(contents), dict):
        raise ValueError("Expected a settings object")
    destination.mkdir(mode=0o700, exist_ok=False)
    try:
        (destination / settings.name).write_bytes(contents)
        with closing(sqlite3.connect(database.as_uri() + "?mode=ro", uri=True)) as src, \
                closing(sqlite3.connect(destination / database.name)) as dst:
            src.backup(dst)
            if dst.execute("PRAGMA quick_check").fetchall() != [("ok",)]:
                raise ValueError("History check failed")
        for name in ("replays", "library"):
            folder = source / name
            if folder.is_symlink():
                raise ValueError("Expected a local replay folder")
            if folder.is_dir():
                shutil.copytree(folder, destination / name, symlinks=True)
                if any(path.is_symlink() for path in (destination / name).rglob("*")):
                    raise ValueError("Linked replay files are not supported")
    except BaseException:
        shutil.rmtree(destination)
        raise


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    snapshot(args.source, args.destination)
    print("Private profile copy verified. Do not share it.")
