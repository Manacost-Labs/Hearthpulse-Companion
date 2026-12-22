"""The icon font both UIs ship: Material Design Icons cut down to the glyphs the sources use.

  subset_icons.py           writes src/Hearthpulse.{App,UI}/Assets/Fonts/MaterialDesignIcons.ttf (needs fonttools)
  subset_icons.py --check   fails when a used glyph is missing from them (no packages needed; CI runs it as a test)

MaterialDesignIcons.ttf beside this script is the full font (7 400 glyphs, 1.3 MB; the UIs use some 160). Run it after
adding an icon. Glyphs are found as code points in the text: &#xF0140;, "\\U000F0140" or the character itself.
"""
from __future__ import annotations

from pathlib import Path
import re
import struct
import sys

ROOT = Path(__file__).resolve().parents[2]
FULL = Path(__file__).with_name("MaterialDesignIcons.ttf")
SHIPPED = [ROOT / "src" / ui / "Assets/Fonts/MaterialDesignIcons.ttf" for ui in ("Hearthpulse.App", "Hearthpulse.UI")]
GLYPH = re.compile("&#x([Ff][0-9A-Fa-f]{4});|\\\\U000([Ff][0-9A-Fa-f]{4})|([\U000F0000-\U000FFFFD])")


def used(root: Path = ROOT) -> dict[int, str]:
    """Code point -> a file that uses it."""
    found = {}
    for path in sorted((root / "src").rglob("*")):
        if path.suffix in {".cs", ".xaml", ".axaml", ".json"} and not {"bin", "obj"} & set(path.relative_to(root).parts):
            for match in GLYPH.finditer(path.read_text(encoding="utf-8-sig")):
                code = ord(match[3]) if match[3] else int(match[1] or match[2], 16)
                found.setdefault(code, path.relative_to(root).as_posix())
    return found


def glyphs(font: Path) -> set[int]:
    """Code points of the font's cmap (format 12, the only one that reaches the icons' plane)."""
    data = font.read_bytes()
    tables = {data[at:at + 4]: struct.unpack_from(">I", data, at + 8)[0]
              for at in range(12, 12 + 16 * struct.unpack_from(">H", data, 4)[0], 16)}
    cmap, found = tables[b"cmap"], set()
    for i in range(struct.unpack_from(">H", data, cmap + 2)[0]):
        table = cmap + struct.unpack_from(">I", data, cmap + 4 + 8 * i + 4)[0]
        if struct.unpack_from(">H", data, table)[0] == 12:
            for group in range(struct.unpack_from(">I", data, table + 12)[0]):
                first, last = struct.unpack_from(">II", data, table + 16 + 12 * group)
                found.update(range(first, last + 1))
    return found


def check() -> list[str]:
    wanted, known = used(), glyphs(FULL)
    problems = [f"{path} uses U+{code:X}, which Material Design Icons does not have"
                for code, path in wanted.items() if code not in known]
    for font in SHIPPED:
        missing = sorted(wanted.keys() & known - glyphs(font))
        problems += [f"{font.relative_to(ROOT).as_posix()} lacks U+{code:X} ({wanted[code]}): run tools/fonts/subset_icons.py"
                     for code in missing]
    return problems


def write() -> None:
    from fontTools import subset

    options = subset.Options()
    options.name_IDs = ["*"]
    options.notdef_outline = True
    # Line height and position must stay those of the full font.
    options.recalc_bounds = False
    options.prune_unicode_ranges = False
    font = subset.load_font(str(FULL), options)
    cut = subset.Subsetter(options)
    cut.populate(unicodes=used())
    cut.subset(font)
    for path in SHIPPED:
        subset.save_font(font, str(path), options)
        print(f"{path.relative_to(ROOT).as_posix()}: {path.stat().st_size} bytes")


if __name__ == "__main__":
    if sys.argv[1:] == ["--check"]:
        if found := check():
            sys.exit("\n".join(found))
    elif len(sys.argv) == 1:
        write()
    else:
        sys.exit(__doc__)
