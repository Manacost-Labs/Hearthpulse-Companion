"""Make a missing installer translation or privacy paragraph visible in local release checks."""
from pathlib import Path
import re
import unittest


installer = Path(__file__).resolve().parents[2] / "installer"


class SetupTextTests(unittest.TestCase):
    def test_windows_languages_are_complete(self):
        script = (installer / "windows/hearthpulse.nsi").read_text(encoding="utf-8-sig")
        self.assertIn('!insertmacro MUI_LANGUAGE "Russian"', script)
        self.assertIn('!insertmacro MUI_PAGE_LICENSE "$(ProductNotice)"', script)
        for lang in ("ENGLISH", "RUSSIAN", "ITALIAN"):
            with self.subTest(lang=lang):
                keys = re.findall(r'^LangString (\w+) \$\{LANG_' + lang + r'\} "[^\n]+"$', script, re.M)
                self.assertEqual(len(keys), len(set(keys)))
                if lang == "ENGLISH":
                    english = set(keys)
                    self.assertIn("ReceiptFailed", english)
                else:
                    self.assertEqual(english, set(keys))
                notice = "notice.ru.txt" if lang == "RUSSIAN" else "notice.txt"
                expected = rf'LicenseLangString ProductNotice ${{LANG_{lang}}} "${{__FILEDIR__}}\{notice}"'
                self.assertIn(expected, script)

    def test_windows_russian_disclosures_match_the_services_and_shortcuts(self):
        en = (installer / "windows/notice.txt").read_text(encoding="utf-8")
        ru = (installer / "windows/notice.ru.txt").read_text(encoding="utf-8-sig")

        def identifiers(text):
            return set(re.findall(r"(?:[a-z0-9-]+\.)+(?:com|net|ru|org)|Ctrl\+Shift\+\w", text))

        self.assertEqual(identifiers(en), identifiers(ru))
        for value in ("180", "60", "90", "30", "500", "8000", "SHA-256", "Ed25519", "BattleTag", "3D"):
            self.assertIn(value, ru)

    def test_all_platforms_explain_3d_network_use(self):
        for name in ("windows/notice.txt", "windows/notice.ru.txt", "macos/README.txt", "linux/README.txt"):
            with self.subTest(file=name):
                note = (installer / name).read_text(encoding="utf-8-sig")
                for host in ("hearthpulse.net/replay-assets", "cdn.hearthpulse.net", "api.hs-manacost.ru"):
                    self.assertIn(host, note)
                self.assertIn("180", note)
