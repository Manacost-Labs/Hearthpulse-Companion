import runpy
import sqlite3
import tempfile
import unittest
from contextlib import closing
from pathlib import Path

snapshot = runpy.run_path(str(Path(__file__).resolve().parents[1] / "dev/beta_profile.py"))["snapshot"]


class ProfileTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.src = self.root / "source"
        self.dst = self.root / "backup"
        self.src.mkdir()
        (self.src / "settings.json").write_text('{"Language":"ru"}')
        (self.src / "hearthpulse.log").write_text("private")
        (self.src / "replays").mkdir()
        (self.src / "replays/game.hpr").write_bytes(b"game")
        with closing(sqlite3.connect(self.src / "history.db")) as db:
            db.execute("create table games as select 42 as id")
            db.commit()

    def test_round_trip(self):
        with closing(sqlite3.connect(self.src / "history.db")) as db:
            db.execute("PRAGMA journal_mode=WAL")
            db.execute("update games set id=43")
            db.commit()
            snapshot(self.src, self.dst)
        restored = self.root / "restored"
        snapshot(self.dst, restored)
        self.assertEqual((restored / "replays/game.hpr").read_bytes(), b"game")
        self.assertFalse((restored / "hearthpulse.log").exists())
        self.assertEqual((restored / "settings.json").read_bytes(), (self.src / "settings.json").read_bytes())
        with closing(sqlite3.connect(restored / "history.db")) as db:
            self.assertEqual(db.execute("select id from games").fetchone(), (43,))

    def test_no_overwrite_or_recursive_copy(self):
        self.dst.mkdir()
        with self.assertRaises(FileExistsError):
            snapshot(self.src, self.dst)
        with self.assertRaises(ValueError):
            snapshot(self.src, self.src / "backup")
        self.assertTrue(self.dst.exists())

    def test_bad_history_leaves_no_copy(self):
        (self.src / "history.db").write_bytes(b"broken")
        with self.assertRaises(sqlite3.DatabaseError):
            snapshot(self.src, self.dst)
        self.assertFalse(self.dst.exists())
