from html.parser import HTMLParser
from pathlib import Path
import os
import re
import sys


class PlayerPage(HTMLParser):
    """The embedded host serves one module and one stylesheet from the same directory."""

    def __init__(self) -> None:
        super().__init__()
        self.entries: dict[str, str] = {}

    def handle_starttag(self, tag, attrs) -> None:
        if tag == "base":
            raise ValueError("the player must use relative paths")
        if tag not in {"script", "link"}:
            return
        attribute, suffix = ("src", ".js") if tag == "script" else ("href", ".css")
        urls = [value for key, value in attrs if key == attribute]
        if len(urls) != 1 or tag in self.entries:
            raise ValueError(f"expected a single {tag} entry")
        url = urls[0] or ""
        if not re.fullmatch(r"\./assets/app-[\w-]+\.(js|css)", url) or not url.endswith(suffix):
            raise ValueError(f"expected local {tag} entry")
        self.entries[tag] = url[2:]


def check(directory: Path, expected: Path | None = None) -> None:
    """Check the files the app serves. Do not package source maps, logs or the game asset pack."""
    if directory.is_symlink() or not directory.is_dir():
        raise ValueError(f"missing player directory {directory}")
    files = set()
    for path in directory.rglob("*"):
        name = path.relative_to(directory).as_posix()
        if path.is_symlink():
            raise ValueError(f"player symlink {name}")
        if path.is_dir():
            continue
        if not re.fullmatch(r"app\.html|ui/logo\.svg|assets/[\w.-]+\.(js|css)", name) or not path.stat().st_size:
            raise ValueError(f"unexpected or empty player file {name}")
        files.add(name)

    required = {"app.html", "ui/logo.svg"}
    if not required <= files:
        raise ValueError(f"missing player files {sorted(required - files)}")
    page = PlayerPage()
    page.feed((directory / "app.html").read_text(encoding="utf-8"))
    page.close()
    entries = set(page.entries.values())
    if len(entries) != 2 or not entries <= files:
        raise ValueError("the page must link to the packaged script and stylesheet")
    script = (directory / page.entries["script"]).read_text(encoding="utf-8")
    workers = {s for s in files if s.startswith("assets/decode.worker-") and s.endswith(".js")}
    if len(workers) != 1 or Path(next(iter(workers))).name not in script:
        raise ValueError("missing or stale replay decoder")
    if files != required | entries | workers:
        raise ValueError(f"unreferenced player files {sorted(files - required - entries - workers)}")
    if expected is not None:
        source = {p.relative_to(expected).as_posix() for p in expected.rglob("*") if p.is_file()}
        if source != files:
            raise ValueError("published player file list differs from the build")
        for name in sorted(files):
            if (directory / name).read_bytes() != (expected / name).read_bytes():
                raise ValueError(f"published player file differs from the build: {name}")


if __name__ == "__main__":
    original = os.environ.get("HpReplayPlayerDist")
    check(Path(sys.argv[1]), Path(original) if original else None)
    print("Replay player verified")
