"""Build the uninstaller list and remember versioned files across full upgrades."""
import os
from pathlib import Path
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
with open(out, "w", encoding="utf-8") as f:
    for p in files:
        f.write(f'  StrCpy $1 "{p}"\n  Call un.RemoveRecordedPath\n')
    for d in sorted(dirs, key=lambda d: d.count("\\"), reverse=True):
        f.write(f'  StrCpy $1 "{d}\\"\n  Call un.RemoveRecordedPath\n')
print(f"uninstall list: {len(files)} files, {len(dirs)} folders")
# A later full setup replaces this uninstaller. Remember these names like delta updates remember
# their additions, so even a future uninstaller can remove the old bundles without using wildcards.
player = r"replay-player\\assets\\(?:app-[A-Za-z0-9_-]+\.(?:js|css)|decode\.worker-[A-Za-z0-9_-]+\.js)"
with open(out + ".player", "w", encoding="utf-8") as receipt:
    for name in sorted(files):
        if re.fullmatch(player, name) or re.fullmatch(r"mscordaccore_amd64_amd64_\d+\.\d+\.\d+\.\d+\.dll", name):
            receipt.write(f'  FileWrite $0 "{name}$\\r$\\n"\n')
