"""Check a published app after src/UnusedRuntimeFiles.targets left files out of it.

  check_app.py <app-dir>

Reads the metadata of every shipped assembly (ECMA-335, no .NET needed) and fails when one uses a type of an assembly
that is not shipped, when compiled XAML (BAML) names one, or when deps.json names a missing file.
"""
from __future__ import annotations

from dataclasses import dataclass, field
import json
from pathlib import Path
import re
import struct
import sys

# A coded index: its tag bits and the tables a tag stands for, in tag order.
CODED = {
    "TypeDefOrRef": (2, (0x02, 0x01, 0x1B)),
    "HasConstant": (2, (0x04, 0x08, 0x17)),
    "HasCustomAttribute": (5, (0x06, 0x04, 0x01, 0x02, 0x08, 0x09, 0x0A, 0x00, 0x0E, 0x17, 0x14, 0x11, 0x1A, 0x1B, 0x20,
                               0x23, 0x26, 0x27, 0x28, 0x2A, 0x2C, 0x2B)),
    "HasFieldMarshal": (1, (0x04, 0x08)),
    "HasDeclSecurity": (2, (0x02, 0x06, 0x20)),
    "MemberRefParent": (3, (0x02, 0x01, 0x1A, 0x06, 0x1B)),
    "HasSemantics": (1, (0x14, 0x17)),
    "MethodDefOrRef": (1, (0x06, 0x0A)),
    "MemberForwarded": (1, (0x04, 0x06)),
    "Implementation": (2, (0x26, 0x23, 0x27)),
    "CustomAttributeType": (3, (0x06, 0x0A)),
    "ResolutionScope": (2, (0x00, 0x1A, 0x23, 0x01)),
}

# Columns of the tables up to ExportedType: bytes, a heap (S strings, G guids, B blobs), a coded index or (table,).
TABLES = {
    0x00: (2, "S", "G", "G", "G"),
    0x01: ("ResolutionScope", "S", "S"),
    0x02: (4, "S", "S", "TypeDefOrRef", (0x04,), (0x06,)),
    0x03: ((0x04,),),
    0x04: (2, "S", "B"),
    0x05: ((0x06,),),
    0x06: (4, 2, 2, "S", "B", (0x08,)),
    0x07: ((0x08,),),
    0x08: (2, 2, "S"),
    0x09: ((0x02,), "TypeDefOrRef"),
    0x0A: ("MemberRefParent", "S", "B"),
    0x0B: (2, "HasConstant", "B"),
    0x0C: ("HasCustomAttribute", "CustomAttributeType", "B"),
    0x0D: ("HasFieldMarshal", "B"),
    0x0E: (2, "HasDeclSecurity", "B"),
    0x0F: (2, 4, (0x02,)),
    0x10: (4, (0x04,)),
    0x11: ("B",),
    0x12: ((0x02,), (0x14,)),
    0x13: ((0x14,),),
    0x14: (2, "S", "TypeDefOrRef"),
    0x15: ((0x02,), (0x17,)),
    0x16: ((0x17,),),
    0x17: (2, "S", "B"),
    0x18: (2, (0x06,), "HasSemantics"),
    0x19: ((0x02,), "MethodDefOrRef", "MethodDefOrRef"),
    0x1A: ("S",),
    0x1B: ("B",),
    0x1C: (2, "MemberForwarded", "S", (0x1A,)),
    0x1D: (4, (0x04,)),
    0x1E: (4, 4),
    0x1F: (4,),
    0x20: (4, 2, 2, 2, 2, 4, "B", "S", "S"),
    0x21: (4,),
    0x22: (4, 4, 4),
    0x23: (2, 2, 2, 2, 4, "B", "S", "S", "B"),
    0x24: (4, (0x23,)),
    0x25: (4, 4, 4, (0x23,)),
    0x26: (4, "S", "B"),
    0x27: (4, 4, "S", "S", "Implementation"),
}
TYPE_REF, ASSEMBLY_REF, EXPORTED_TYPE = 0x01, 0x23, 0x27

# (user, assembly left out): code of <user> that cannot run in this app.
NEVER_REACHED = {
    # Screen capture through WinRT (CoreWebView2CompositionController): only with the WinRT projection referenced.
    ("Microsoft.Web.WebView2.Wpf", "Microsoft.Windows.SDK.NET"),
    ("Microsoft.Web.WebView2.Wpf", "WinRT.Runtime"),
    # Signing and rights management of XPS documents (DocumentViewer in a browser): Windows Forms dialogs.
    ("PresentationUI", "System.DirectoryServices"),
    ("PresentationUI", "System.Drawing.Common"),
    ("PresentationUI", "System.Windows.Forms"),
    ("PresentationUI", "System.Windows.Forms.Primitives"),
}


@dataclass
class Assembly:
    """The types an assembly uses from others, the types it only forwards, and the assemblies its BAML names."""

    uses: dict[str, set[str]] = field(default_factory=dict)
    forwards: dict[str, str] = field(default_factory=dict)
    xaml: set[str] = field(default_factory=set)


def baml_assemblies(data: bytes) -> set[str]:
    """Assemblies in BAML's AssemblyInfo records: 0x1C, record size, id (2 bytes), name length, full name."""
    found = set()
    for match in re.finditer(rb"([\w.-]{1,100}), Version=[\d.]+, Culture=[\w-]+, PublicKeyToken=(?:null|[0-9a-f]{16})", data):
        for start in range(match.start(1), match.end(1)):
            size = match.end() - start
            if size < 124 and start > 4 and data[start - 1] == size and data[start - 5:start - 3] == bytes((0x1C, size + 4)):
                found.add(data[start:match.end(1)].decode("ascii"))
                break
    return found


def read(path: Path) -> Assembly | None:
    """None for a native library or any other file without .NET metadata."""
    data = path.read_bytes()
    if data[:2] != b"MZ":
        return None
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    if data[pe:pe + 4] != b"PE\0\0":
        return None
    count, optional = struct.unpack_from("<H", data, pe + 6)[0], struct.unpack_from("<H", data, pe + 20)[0]
    directories = pe + 24 + (112 if struct.unpack_from("<H", data, pe + 24)[0] == 0x20B else 96)
    sections = [struct.unpack_from("<4I", data, pe + 24 + optional + 40 * i + 8) for i in range(count)]
    cli = struct.unpack_from("<I", data, directories + 14 * 8)[0]
    if not cli:
        return None

    def offset(rva: int) -> int:
        for size, start, raw, pointer in sections:
            if start <= rva < start + max(size, raw):
                return pointer + rva - start
        raise ValueError(f"{path.name}: address {rva:#x} is in no section")

    root = offset(struct.unpack_from("<I", data, offset(cli) + 8)[0])
    at = root + 16 + struct.unpack_from("<I", data, root + 12)[0]
    streams = {}
    number = struct.unpack_from("<H", data, at + 2)[0]
    at += 4
    for _ in range(number):
        start = struct.unpack_from("<I", data, at)[0]
        end = data.index(b"\0", at + 8)
        streams[data[at + 8:end].decode("ascii")] = root + start
        at += 8 + ((end - at - 8) // 4 + 1) * 4

    tables, strings = streams["#~"], streams["#Strings"]
    heaps, valid = data[tables + 6], struct.unpack_from("<Q", data, tables + 8)[0]
    rows, at = {}, tables + 24
    for table in range(64):
        if valid >> table & 1:
            rows[table] = struct.unpack_from("<I", data, at)[0]
            at += 4
    if heaps & 0x40:
        at += 4

    def width(column) -> int:
        if isinstance(column, int):
            return column
        if isinstance(column, tuple):
            return 4 if rows.get(column[0], 0) > 0xFFFF else 2
        if column in ("S", "G", "B"):
            return 4 if heaps & {"S": 1, "G": 2, "B": 4}[column] else 2
        bits, targets = CODED[column]
        return 4 if max(rows.get(t, 0) for t in targets) >= 1 << (16 - bits) else 2

    starts = {}
    for table in range(EXPORTED_TYPE + 1):
        if table in rows:
            starts[table] = at
            at += rows[table] * sum(map(width, TABLES[table]))

    def values(table: int):
        widths = [width(c) for c in TABLES[table]]
        position = starts.get(table, 0)
        for _ in range(rows.get(table, 0)):
            row = []
            for w in widths:
                row.append(int.from_bytes(data[position:position + w], "little"))
                position += w
            yield row

    def text(index: int) -> str:
        return data[strings + index:data.index(b"\0", strings + index)].decode("utf-8")

    def target(column: str, value: int) -> tuple[int, int]:
        bits, targets = CODED[column]
        return targets[value & (1 << bits) - 1], value >> bits

    # Nested types (scope: another TypeRef / ExportedType) live where their outer type does.
    names = [text(row[6]) for row in values(ASSEMBLY_REF)]
    result = Assembly(xaml=baml_assemblies(data))
    for scope, name, space in values(TYPE_REF):
        table, row = target("ResolutionScope", scope)
        if table == ASSEMBLY_REF:
            result.uses.setdefault(names[row - 1], set()).add(f"{text(space)}.{text(name)}")
    for _, _, name, space, implementation in values(EXPORTED_TYPE):
        table, row = target("Implementation", implementation)
        if table == ASSEMBLY_REF:
            result.forwards[f"{text(space)}.{text(name)}"] = names[row - 1]
    return result


def read_app(directory: Path) -> dict[str, Assembly]:
    """Every managed assembly next to the exe by simple name (satellite assemblies hold only resources)."""
    found = {path.stem: read(path) for path in sorted(directory.glob("*.dll"))}
    return {name: assembly for name, assembly in found.items() if assembly is not None}


def missing_types(app: dict[str, Assembly]) -> dict[tuple[str, str], set[str]]:
    """(user, assembly that is not there) -> the types it wants from it, followed through type forwarding."""
    found: dict[tuple[str, str], set[str]] = {}
    for user, assembly in app.items():
        for home, types in assembly.uses.items():
            for used in types:
                at, passed = home, set()
                while at in app and used in app[at].forwards and at not in passed:
                    passed.add(at)
                    at = app[at].forwards[used]
                if at not in app:
                    found.setdefault((user, at), set()).add(used)
    return found


def missing_files(directory: Path) -> list[str]:
    """Files deps.json lists for this app that are not in the folder."""
    lost = []
    for deps in directory.glob("*.deps.json"):
        document = json.loads(deps.read_text(encoding="utf-8"))
        for library in document["targets"][document["runtimeTarget"]["name"]].values():
            for kind in ("runtime", "native", "resources"):
                for name, about in library.get(kind, {}).items():
                    path = Path(about["locale"], Path(name).name) if kind == "resources" else Path(Path(name).name)
                    # Native symbols: Directory.Build.targets drops them from the publish only; nothing loads them.
                    if path.suffix != ".pdb" and not (directory / path).is_file():
                        lost.append(path.as_posix())
    return sorted(lost)


def check(directory: Path) -> list[str]:
    app = read_app(directory)
    if "System.Private.CoreLib" not in app:
        return [f"{directory} is not a self-contained app"]
    problems = [f"{user} uses {', '.join(sorted(types)[:5])} of {home}, which is not shipped"
                for (user, home), types in sorted(missing_types(app).items()) if (user, home) not in NEVER_REACHED]
    problems += [f"compiled XAML of {user} names {home}, which is not shipped"
                 for user, assembly in sorted(app.items()) for home in sorted(assembly.xaml - app.keys())]
    return problems + [f"deps.json names {name}, which is not shipped" for name in missing_files(directory)]


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    found = check(Path(sys.argv[1]))
    if found:
        sys.exit("The published app is incomplete (src/UnusedRuntimeFiles.targets):\n  " + "\n  ".join(found))
    print("published app: every type used is shipped")
