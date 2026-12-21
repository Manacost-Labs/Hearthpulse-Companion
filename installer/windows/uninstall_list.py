"""Build the uninstaller list and record changing player names for future upgrades."""
import os
import re
import sys

root, out = sys.argv[1], sys.argv[2]
files, dirs = [], []
for base, subdirs, names in os.walk(root):
    rel = os.path.relpath(base, root)
    for n in sorted(names):
        path = n if rel == "." else os.path.join(rel, n)
        files.append(path.replace("/", "\\"))
    if rel != ".":
        dirs.append(rel.replace("/", "\\"))
with open(out, "w", encoding="utf-8") as f:
    for p in files:
        f.write(f'  Delete "$INSTDIR\\{p}"\n')
    for d in sorted(dirs, key=lambda d: d.count("\\"), reverse=True):
        f.write(f'  RMDir "$INSTDIR\\{d}"\n')
print(f"uninstall list: {len(files)} files, {len(dirs)} folders")
# A later full setup replaces this uninstaller. Remember these names like delta updates remember
# their additions, so even a future uninstaller can remove the old bundles without using wildcards.
with open(out + ".player", "w", encoding="utf-8") as receipt:
    for name in sorted(files):
        if re.fullmatch(r"replay-player\\assets\\(?:app-[A-Za-z0-9_-]+\.(?:js|css)|decode\.worker-[A-Za-z0-9_-]+\.js)", name):
            receipt.write(f'  FileWrite $0 "{name}$\\r$\\n"\n')
