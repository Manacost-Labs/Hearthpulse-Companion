import runpy
import unittest
from pathlib import Path

summarize = runpy.run_path(str(Path(__file__).resolve().parents[1] / "dev/beta_cohort.py"))["summarize"]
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
