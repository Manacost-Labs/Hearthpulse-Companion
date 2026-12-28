from __future__ import annotations

from html.parser import HTMLParser
from pathlib import Path
import hashlib
import os
import re
import sys
import stat


class PlayerPage(HTMLParser):
    """The embedded host serves the boot and app modules and one stylesheet from the same directory."""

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
        attribute = "src" if tag == "script" else "href"
        marker = "type" if tag == "script" else "rel"
        kinds = [value for key, value in attrs if key == marker]
        urls = [value for key, value in attrs if key == attribute]
        if len(urls) != 1 or len(kinds) != 1:
            raise ValueError(f"expected a single {marker} and {attribute} for {tag}")
        url = urls[0] or ""
        if tag == "script" and kinds == ["module"]:
            role = "boot" if url.startswith("./assets/boot-") else "app"
            prefix, suffix = role, "js"
        elif tag == "link" and kinds == ["modulepreload"]:
            role, prefix, suffix = "preload", "boot", "js"
        elif tag == "link" and kinds == ["stylesheet"]:
            role, prefix, suffix = "style", "app", "css"
        else:
            raise ValueError(f"unexpected {tag} type")
        if role in self.entries or not re.fullmatch(rf"\./assets/{prefix}-[A-Za-z0-9_-]+\.{suffix}", url):
            raise ValueError(f"expected one local {role} entry")
        if role == "boot" and [v for k, v in attrs if k == "referrerpolicy"] != ["no-referrer"]:
            raise ValueError("the boot module must omit the referrer")
        self.entries[role] = url[2:]


def build_directory(root: Path, configured: str | None) -> Path:
    """Match src/ReplayPlayer.targets for a local installer without an explicit player."""
    if configured:
        return Path(configured)
    return root.parent / "Prometeusz" / "packages" / "player" / "dist"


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
        if path.is_dir() and name in {"assets", "fonts", "ui"}:
            continue
        allowed = r"app\.html|ui/logo\.svg|assets/[\w.-]+\.(js|css)|fonts/([\w-]+\.woff2|OFL\.txt|FONTS\.sha256)"
        if not path.is_file() or not re.fullmatch(allowed, name) or not path.stat().st_size:
            raise ValueError(f"unexpected or empty player file {name}")
        files.add(name)
    return files


def fonts(directory: Path, files: set[str], style: str) -> set[str]:
    """The interface's own fonts: the ones its stylesheet names, as the player's repository lists them, with their licence."""
    named = {f"fonts/{name}" for name in re.findall(r"url\([\"']?\.\./fonts/([\w-]+\.woff2)[\"']?\)", style)}
    if not named:
        return set()
    shipped = named | {"fonts/OFL.txt", "fonts/FONTS.sha256"}
    if not shipped <= files:
        raise ValueError(f"missing player fonts {sorted(shipped - files)}")
    rows = (row.split() for row in (directory / "fonts/FONTS.sha256").read_text(encoding="utf-8").splitlines() if row)
    listed = {f"fonts/{name}": digest for digest, name in rows}
    actual = {name: hashlib.sha256((directory / name).read_bytes()).hexdigest() for name in named}
    if listed != actual:
        raise ValueError("the player's fonts differ from their list")
    return shipped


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
    if page.hosts != 1 or set(page.entries) != {"app", "style", "boot", "preload"} or not entries <= files:
        raise ValueError("the page must link to both modules, preload and stylesheet")
    script = (directory / page.entries["app"]).read_text(encoding="utf-8")
    boot = page.entries["boot"]
    if page.entries["preload"] != boot or f'from"./{Path(boot).name}"' not in script:
        raise ValueError("the app must import the preloaded boot module")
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
    used = required | entries | workers | fonts(directory, files, (directory / page.entries["style"]).read_text(encoding="utf-8"))
    if files != used:
        raise ValueError(f"unreferenced player files {sorted(files - used)}")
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
