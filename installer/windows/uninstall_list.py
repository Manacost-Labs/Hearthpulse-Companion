"""Build the uninstaller list, remember versioned files across full upgrades and list the files setup removes."""
import os
from pathlib import Path, PureWindowsPath
import re
import runpy
import sys

safe = runpy.run_path(str(Path(__file__).with_name('delta.py')))['safe']

root, out = sys.argv[1], sys.argv[2]
files, dirs = [], []
for base, subdirs, names in os.walk(root):
    rel = os.path.relpath(base, root)
    for n in sorted(names):
        path = n if rel == "." else os.path.join(rel, n)
        if not safe(Path(path).as_posix()):
            sys.exit(f"Invalid installation path: {path}")
        files.append(path.replace("/", "\\"))
    if rel != ".":
        if not safe(Path(rel).as_posix()):
            sys.exit(f"Invalid installation folder: {rel}")
        dirs.append(rel.replace("/", "\\"))

# Files earlier releases installed and this one does not carry: setup deletes them after copying the new files, the
# uninstaller tries again (a file busy during the upgrade). A name that came back is skipped.
retired = (Path(__file__).with_name("retired_files.txt")).read_text(encoding="ascii").split("\n")
retired = [line.replace("/", "\\") for line in retired if line and not line.startswith("#")]
if bad := [path for path in retired if not safe(path.replace("\\", "/"))]:
    sys.exit(f"Invalid retired path: {bad}")
shipped = {path.lower() for path in files}
retired = [path for path in retired if path.lower() not in shipped]
shipped_dirs = {path.lower() for path in dirs}
retired_dirs = sorted({str(parent) for path in retired for parent in PureWindowsPath(path).parents if str(parent) != "."
                       and str(parent).lower() not in shipped_dirs}, reverse=True)  # a folder after what is in it
with open(out + ".retired", "w", encoding="utf-8") as f:
    for p in retired:
        f.write(f'  Delete "$INSTDIR\\{p}"\n')
    for d in retired_dirs:
        f.write(f'  RMDir "$INSTDIR\\{d}"\n')

with open(out, "w", encoding="utf-8") as f:
    for p in retired + files:
        f.write(f'  StrCpy $1 "{p}"\n  Call un.RemoveRecordedPath\n')
    for d in retired_dirs + sorted(dirs, key=lambda d: d.count("\\"), reverse=True):
        f.write(f'  StrCpy $1 "{d}\\"\n  Call un.RemoveRecordedPath\n')
print(f"uninstall list: {len(files)} files, {len(dirs)} folders, {len(retired)} retired files")
# A later full setup replaces this uninstaller. Remember these names like delta updates remember
# their additions, so even a future uninstaller can remove the old bundles without using wildcards.
player = r"replay-player\\assets\\(?:app-[A-Za-z0-9_-]+\.(?:js|css)|(?:boot|decode\.worker)-[A-Za-z0-9_-]+\.js)"
with open(out + ".player", "w", encoding="utf-8") as receipt:
    for name in sorted(files):
        if re.fullmatch(player, name) or re.fullmatch(r"mscordaccore_amd64_amd64_\d+\.\d+\.\d+\.\d+\.dll", name):
            receipt.write(f'  FileWrite $0 "{name}$\\r$\\n"\n')
