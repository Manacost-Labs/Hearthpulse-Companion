import json
import runpy
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

module = runpy.run_path(str(Path(__file__).resolve().parents[1] / "dev/beta_cohort.py"))
summarize, record = module["summarize"], module["record"]
SHA = "a" * 40
COMMON = dict(sha=SHA, patch="test", live=True, consent=True, session="1" * 32)
SESSION = dict(COMMON, crashed=False)
MATCH = dict(COMMON, match="2" * 32, mode="bg", verified=True)


class CohortTests(unittest.TestCase):
    def test_reconnect_and_repeat_do_not_inflate_counts(self):
        second = "3" * 32
        counts, repeats = summarize([
            SESSION, MATCH, SESSION, dict(SESSION, session=second, crashed=True),
            dict(MATCH, session=second), dict(MATCH, match="4" * 32, mode="constructed"),
        ], SHA, "test")
        self.assertEqual(repeats, 2)
        self.assertEqual(counts, dict(bg_games=1, constructed_games=1, sessions=2, crash_free_sessions=1))

    def test_reject_conflicts_unverified_and_unexpected_data(self):
        for change in (dict(sha="b" * 40), dict(patch="old"), dict(verified=False), dict(consent=1),
                       dict(live=False), dict(player="private"), dict(session="0" * 32),
                       dict(mode="constructed"), dict(match="")):
            with self.subTest(change=change), self.assertRaises(ValueError):
                summarize([SESSION, MATCH, dict(MATCH, **change)], SHA, "test")
        for rows in ([], [MATCH], [SESSION, dict(SESSION, crashed=True)], [dict(SESSION, crashed=0)]):
            with self.assertRaises(ValueError):
                summarize(rows, SHA, "test")


class RecordTests(unittest.TestCase):
    def setUp(self):
        folder = TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.path = Path(folder.name) / "observations.jsonl"

    def record(self, **args):
        return record(self.path, SHA, "test", **args)

    def totals(self):
        return summarize(map(json.loads, self.path.read_text().splitlines()), SHA, "test")

    def test_interrupted_session_and_reconnect(self):
        first = self.record(start=True, consent=True)
        match = self.record(verified="bg")
        self.record(finish="crashed")
        second = self.record(start=True, consent=True)
        self.assertNotEqual(first["session"], second["session"])
        with self.assertRaisesRegex(ValueError, "Missing session"):
            self.totals()  # Even an interrupted launch with no game needs an outcome.
        self.record(verified="bg", reconnect=match["match"])
        self.record(verified="constructed")
        self.record(finish="clean")
        self.assertEqual(self.totals(), (dict(constructed_games=1, bg_games=1, sessions=2, crash_free_sessions=1), 1))

    def test_refuse_missing_consent_conflicts_and_corruption_before_append(self):
        for args in (dict(start=True), dict(verified="bg"), dict(finish="clean"), dict(consent=True)):
            with self.assertRaises(ValueError):
                self.record(**args)
        self.assertFalse(self.path.exists())
        self.record(start=True, consent=True)
        match = self.record(verified="bg")
        saved = self.path.read_bytes()
        for args in (dict(start=True, consent=True), dict(verified="bg", reconnect=""),
                     dict(verified="constructed", reconnect=match["match"]), dict(finish="unknown")):
            with self.assertRaises(ValueError):
                self.record(**args)
        with self.assertRaises(ValueError):
            record(self.path, SHA, "another", finish="clean")
        self.assertEqual(self.path.read_bytes(), saved)
        self.path.write_bytes(saved + b"{")
        with self.assertRaises(ValueError):
            self.record(finish="clean")
        self.assertEqual(self.path.read_bytes(), saved + b"{")

    def test_new_records_can_follow_legacy_data_without_final_newline(self):
        self.path.write_text(json.dumps(SESSION))
        self.record(start=True, consent=True)
        self.record(finish="clean")
        self.assertEqual(self.totals()[0]["sessions"], 2)
        with self.assertRaises(ValueError):
            self.record(finish="crashed")
        with self.assertRaises(ValueError):
            summarize([SESSION, dict(COMMON, started=1)], SHA, "test")
