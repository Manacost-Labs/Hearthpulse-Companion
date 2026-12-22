"""installer/check_size.py: the warning and the failure of a grown package."""
import importlib.util
import json
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("check_size", ROOT / "installer/check_size.py")
check_size = importlib.util.module_from_spec(spec)
spec.loader.exec_module(check_size)


class CheckSizeTests(unittest.TestCase):
    def test_warns_over_the_budget_and_fails_far_over_it(self):
        self.assertEqual(check_size.judge("a", 40_000_000, 40), ("a: 40.0 MB, budget 40 MB", False))
        line, failed = check_size.judge("a", 41_000_000, 40)
        self.assertTrue(line.startswith("::warning"))
        self.assertFalse(failed)
        line, failed = check_size.judge("a", 45_000_000, 40)
        self.assertTrue(line.startswith("::error"))
        self.assertTrue(failed)

    def test_every_released_package_has_one_budget(self):
        budgets = json.loads(check_size.BUDGETS.read_text(encoding="utf-8"))["packages"]
        workflow = (ROOT / ".github/workflows/release.yml").read_text(encoding="utf-8")
        listed = workflow.split('for f in "Hearthpulse-Setup', 1)[1].split("; do", 1)[0]
        names = re.findall(r'"([^"]+)"', '"Hearthpulse-Setup' + listed)
        names += [f"Hearthpulse-$V-macOS-{arch}.{ext}" for arch in ("arm64", "x64") for ext in ("pkg", "dmg", "zip")]
        names += [f"Hearthpulse-Portable-$V-macOS-{arch}.zip" for arch in ("arm64", "x64")]
        self.assertEqual(len(names), 21)
        for name in names:
            name = name.replace("${V}", "1.2.3").replace("$V", "1.2.3")
            matches = [pattern for pattern in budgets if check_size.fnmatchcase(name, pattern)]
            self.assertEqual(len(matches), 1, name)


if __name__ == "__main__":
    unittest.main()
