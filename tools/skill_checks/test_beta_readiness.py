import json
import runpy
import unittest
from pathlib import Path

DEV = Path(__file__).resolve().parents[1] / "dev"
blockers = runpy.run_path(str(DEV / "beta_readiness.py"))["blockers"]


class ReadinessTests(unittest.TestCase):
    def setUp(self):
        template = json.loads((DEV / "beta_report.example.json").read_text())
        self.report = dict.fromkeys(template, True)
        self.report.update(constructed_games=60, bg_games=40, sessions=200,
                           crash_free_sessions=199, open_critical=0,
                           cold_seconds=2.9, idle_cpu_percent=0, idle_rss_mib=299)

    def test_every_field_required(self):
        self.assertEqual(blockers(self.report), [])
        for key in self.report:
            with self.subTest(key=key):
                self.assertTrue(blockers({**self.report, key: None}))

    def test_boundary_and_invalid_measurements(self):
        for key, value in (("bg_games", 39), ("bg_games", True), ("crash_free_sessions", 198),
                           ("crash_free_sessions", 201), ("sessions", 0), ("open_critical", False),
                           ("cold_seconds", 3), ("idle_rss_mib", float("nan")), ("idle_cpu_percent", 1)):
            with self.subTest(key=key):
                self.assertTrue(blockers({**self.report, key: value}))
