"""The shipped icon font has every glyph the sources use (tools/fonts/subset_icons.py)."""
import importlib.util
from pathlib import Path
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("subset_icons", ROOT / "tools/fonts/subset_icons.py")
subset_icons = importlib.util.module_from_spec(spec)
spec.loader.exec_module(subset_icons)


class IconFontTests(unittest.TestCase):
    def test_every_used_icon_is_in_the_shipped_fonts(self):
        self.assertEqual(subset_icons.check(), [])

    def test_both_uis_ship_the_same_font_without_the_unused_glyphs(self):
        app, ui = subset_icons.SHIPPED
        self.assertEqual(app.read_bytes(), ui.read_bytes())
        self.assertLess(len(subset_icons.glyphs(app)), len(subset_icons.glyphs(subset_icons.FULL)) / 10)

    def test_finds_icons_in_every_notation(self):
        with tempfile.TemporaryDirectory() as work:
            source = Path(work, "src", "obj")
            source.mkdir(parents=True)
            (source / "Old.cs").write_text('"\\U000F0003"', encoding="utf-8")
            (source.parent / "A.xaml").write_text('Text="&#xF0001;" Color="#FFF0000A"', encoding="utf-8")
            (source.parent / "B.cs").write_text('"\\U000F0002" + "\U000F0004"', encoding="utf-8")
            self.assertEqual(subset_icons.used(Path(work)),
                             {0xF0001: "src/A.xaml", 0xF0002: "src/B.cs", 0xF0004: "src/B.cs"})


if __name__ == "__main__":
    unittest.main()
