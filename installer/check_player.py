from __future__ import annotations

from html.parser import HTMLParser
from pathlib import Path
import os
import re
import sys
import stat


class PlayerPage(HTMLParser):
    """The embedded host serves one module and one stylesheet from the same directory."""

    def __init__(self) -> None:
        super().__init__()
        self.entries: dict[str, str] = {}
        self.hosts = 0

    def handle_starttag(self, tag, attrs) -> None:
        if ("id", "app") in attrs:
            if tag != "div":
                raise ValueError("the player needs a div with id=app")
            self.hosts += 1
        if tag == "base":
            raise ValueError("the player must use relative paths")
        if tag not in {"script", "link"}:
            return
        attribute, suffix = ("src", ".js") if tag == "script" else ("href", ".css")
        marker, required = ("type", "module") if tag == "script" else ("rel", "stylesheet")
        if [value for key, value in attrs if key == marker] != [required]:
            raise ValueError(f"expected {marker}={required} for {tag}")
        urls = [value for key, value in attrs if key == attribute]
        if len(urls) != 1 or tag in self.entries:
            raise ValueError(f"expected a single {tag} entry")
        url = urls[0] or ""
        if not re.fullmatch(r"\./assets/app-[\w-]+\.(js|css)", url) or not url.endswith(suffix):
            raise ValueError(f"expected local {tag} entry")
        self.entries[tag] = url[2:]


def build_directory(root: Path, configured: str | None) -> Path:
    """Match src/ReplayPlayer.targets for a local installer without an explicit player."""
    if configured:
        return Path(configured)
    current = root.parent / "Prometeusz" / "packages" / "player" / "dist"
    if (current / "app.html").is_file():
        return current
    return root.parent / "hearthpulse-replay" / "packages" / "player" / "dist"


def linked(path: Path) -> bool:
    # A Windows junction can redirect a whole asset tree and is not reported by is_symlink.
    return path.is_symlink() or bool(getattr(path.lstat(), "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT)


def contents(directory: Path) -> set[str]:
    if not directory.is_dir() or linked(directory):
        raise ValueError(f"missing player directory or symlink {directory}")
    files = set()
    for path in directory.rglob("*"):
        name = path.relative_to(directory).as_posix()
        if linked(path):
            raise ValueError(f"player symlink {name}")
        if path.is_dir() and name in {"assets", "ui"}:
            continue
        if (not path.is_file() or not re.fullmatch(r"app\.html|ui/logo\.svg|assets/[\w.-]+\.(js|css)", name)
                or not path.stat().st_size):
            raise ValueError(f"unexpected or empty player file {name}")
        files.add(name)
    return files


def check(directory: Path, expected: Path | None = None) -> None:
    """Only serve the bundled player. Reject logs, maps, game assets and incomplete publishes."""
    files = contents(directory)
    required = {"app.html", "ui/logo.svg"}
    if not required <= files:
        raise ValueError(f"missing player files {sorted(required - files)}")
    page = PlayerPage()
    page.feed((directory / "app.html").read_text(encoding="utf-8"))
    page.close()
    entries = set(page.entries.values())
    if page.hosts != 1 or len(entries) != 2 or not entries <= files:
        raise ValueError("the page must link to the packaged script and stylesheet")
    script = (directory / page.entries["script"]).read_text(encoding="utf-8")
    workers = {s for s in files if s.startswith("assets/decode.worker-") and s.endswith(".js")}
    # Vite resolves the worker relative to the script URL in assets/, not the containing HTML page.
    if len(workers) != 1:
        raise ValueError("the player needs one replay decoder")
    name = re.escape(Path(next(iter(workers))).name)
    # Accept both the direct relative URL and Vite's nested URL with an absolute href.
    address = (r"""new\s+URL\(\s*(['"`])(?:\./)?""" + name + r"\1\s*,\s*import\.meta\.url\s*\)")
    nested = r"new\s+URL\(\s*" + address + r"\.href\s*,\s*(?:``\s*\+\s*)?import\.meta\.url\s*\)"
    if not any(re.search(r"new\s+Worker\(\s*" + source + r"\s*[,)]", script) for source in (address, nested)):
        raise ValueError("missing or stale replay decoder")
    if files != required | entries | workers:
        raise ValueError(f"unreferenced player files {sorted(files - required - entries - workers)}")
    if expected is not None:
        source = contents(expected)
        if source != files:
            raise ValueError("published player file list differs from the build")
        for name in sorted(files):
            if (directory / name).read_bytes() != (expected / name).read_bytes():
                raise ValueError(f"published player file differs from the build: {name}")


if __name__ == "__main__":
    source = None
    if sys.argv[1:2] == ["--published"]:
        source = build_directory(Path(__file__).resolve().parents[1], os.environ.get("HpReplayPlayerDist"))
    check(Path(sys.argv[-1]), source)
    print("Replay player verified")
