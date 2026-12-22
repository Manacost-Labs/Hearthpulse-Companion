"""Warn when a package grows past its budget (installer/size-budget.json, megabytes of 10^6 bytes).

  check_size.py app <budget-name> <app-dir>     the published folder: unpacked size
  check_size.py packages <dist-dir>             every package there against the entry whose pattern matches its name

Over budget is a GitHub warning with the largest files; more than FAIL_OVER past it fails the job (a library's symbols or
a second copy of the runtime, not a feature). Growth that is meant: raise the number in the same change and say why.
"""
from __future__ import annotations

from fnmatch import fnmatchcase
import json
from pathlib import Path
import sys

BUDGETS = Path(__file__).with_name("size-budget.json")
FAIL_OVER = 1.10
MB = 1_000_000


def judge(name: str, size: int, budget: float) -> tuple[str, bool]:
    """The line to print, and whether the job fails."""
    line = f"{name}: {size / MB:.1f} MB, budget {budget:g} MB"
    if size <= budget * MB:
        return line, False
    if size <= budget * MB * FAIL_OVER:
        return f"::warning title=Package size::{line} (installer/size-budget.json)", False
    return f"::error title=Package size::{line}, over by {size / MB / budget - 1:.0%} (installer/size-budget.json)", True


def check_app(name: str, folder: Path, budgets: dict[str, float]) -> bool:
    files = sorted(((path.stat().st_size, path.relative_to(folder).as_posix())
                    for path in folder.rglob("*") if path.is_file()), reverse=True)
    if not files:
        sys.exit(f"{folder} has no files")
    total = sum(size for size, _ in files)
    line, failed = judge(f"{name} ({len(files)} files)", total, budgets[name])
    print(line)
    if total > budgets[name] * MB:
        print("\n".join(f"  {size / MB:6.1f} MB  {path}" for size, path in files[:20]))
    return failed


def check_packages(folder: Path, budgets: dict[str, float]) -> bool:
    failed = found = False
    for path in sorted(folder.iterdir()):
        budget = next((value for pattern, value in budgets.items() if fnmatchcase(path.name, pattern)), None)
        if path.is_file() and budget is not None:
            line, over = judge(path.name, path.stat().st_size, budget)
            print(line)
            failed, found = failed or over, True
    if not found:
        sys.exit(f"no package in {folder} has a budget")
    return failed


if __name__ == "__main__":
    known = json.loads(BUDGETS.read_text(encoding="utf-8"))
    if len(sys.argv) == 4 and sys.argv[1] == "app":
        sys.exit(check_app(sys.argv[2], Path(sys.argv[3]), known["apps"]))
    if len(sys.argv) == 3 and sys.argv[1] == "packages":
        sys.exit(check_packages(Path(sys.argv[2]), known["packages"]))
    sys.exit(__doc__)
