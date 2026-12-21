"""The publish must contain one complete copy of the exact approved player."""
import importlib.util
from pathlib import Path
import tempfile
import unittest


script = Path(__file__).resolve().parents[2] / "installer" / "check_player.py"
spec = importlib.util.spec_from_file_location("check_player", script)
player = importlib.util.module_from_spec(spec)
spec.loader.exec_module(player)


class PlayerPublishTests(unittest.TestCase):
    def setUp(self):
        work = tempfile.TemporaryDirectory()
        self.addCleanup(work.cleanup)
        self.source = Path(work.name) / "dist"
        self.publish = Path(work.name) / "replay-player"
        for root in (self.source, self.publish):
            (root / "assets").mkdir(parents=True)
            (root / "ui").mkdir()
            (root / "app.html").write_text(
                '<script src="./assets/app-hash.js"></script><link href="./assets/app-hash.css">', encoding="utf-8")
            (root / "assets/app-hash.js").write_text('new Worker("./decode.worker-hash.js")', encoding="utf-8")
            (root / "assets/app-hash.css").write_text("body {}", encoding="utf-8")
            (root / "assets/decode.worker-hash.js").write_text("self.onmessage = () => {};", encoding="utf-8")
            (root / "ui/logo.svg").write_text("<svg/>", encoding="utf-8")

    def test_exact_copy(self):
        player.check(self.publish, self.source)

    def test_changed_script(self):
        (self.publish / "assets/app-hash.js").write_text("/* decode.worker-hash.js */", encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "differs from the build"):
            player.check(self.publish, self.source)

    def test_incomplete_or_unexpected_package(self):
        for file in ("app.html", "ui/logo.svg", "assets/app-hash.js", "assets/app-hash.css", "assets/decode.worker-hash.js"):
            with self.subTest(file=file):
                path = self.publish / file
                original = path.read_bytes()
                path.unlink()
                with self.assertRaises(ValueError):
                    player.check(self.publish)
                path.write_bytes(original)
        for file in ("assets/app-old.js", "assets/app-hash.js.map", "private.hpr", "assets/board.glb"):
            with self.subTest(file=file):
                path = self.publish / file
                path.write_bytes(b"fixture")
                with self.assertRaises(ValueError):
                    player.check(self.publish)
                path.unlink()

    def test_rejects_a_page_with_duplicate_or_external_entries(self):
        page = self.publish / "app.html"
        html = page.read_text(encoding="utf-8")
        for extra in ('<script src="https://invalid.example/x.js"></script>',
                      '<link href="/assets/style.css">',
                      '<script src="./assets/app-hash.js"></script>',
                      '<base href="https://invalid.example/">'):
            with self.subTest(extra=extra):
                page.write_text(html + extra, encoding="utf-8")
                with self.assertRaises(ValueError):
                    player.check(self.publish)

    def test_rejects_a_copied_player_with_only_the_worker_as_its_entry(self):
        page = self.publish / "app.html"
        html = page.read_text(encoding="utf-8")
        (self.publish / "assets/app-hash.js").unlink()
        worker = self.publish / "assets/decode.worker-hash.js"
        worker.write_text("self.name = 'decode.worker-hash.js'", encoding="utf-8")
        page.write_text(html.replace("app-hash.js", worker.name), encoding="utf-8")
        with self.assertRaises(ValueError):
            player.check(self.publish)

    def test_decoder_with_another_hash_is_rejected(self):
        (self.publish / "assets/decode.worker-hash.js").rename(self.publish / "assets/decode.worker-other.js")
        with self.assertRaisesRegex(ValueError, "decoder"):
            player.check(self.publish)
