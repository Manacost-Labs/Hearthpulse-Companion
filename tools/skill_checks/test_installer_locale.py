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

    def test_setup_waits_for_the_installed_copy_only(self):
        script = (installer / "windows/hearthpulse.nsi").read_text(encoding="utf-8-sig")
        self.assertNotIn("taskkill", script.lower())
        self.assertEqual(2, script.count("!insertmacro RequireAppClosed"))
        guard = script.split("!macro RequireAppClosed\n", 1)[1].split("!macroend", 1)[0]
        self.assertIn('CreateFileW(w "$INSTDIR\\${APP_EXE}"', guard)
        self.assertIn("CloseHandle", guard)
        self.assertIn("/SD IDCANCEL", guard)
        self.assertIn("SetErrorLevel 1", guard)
        self.assertIn("Abort", guard)

    def test_uninstaller_checks_each_extra_path_before_use(self):
        script = (installer / "windows/hearthpulse.nsi").read_text(encoding="utf-8-sig")
        section = script.split('Section "un.$(UnSecAppName)"', 1)[1].split("SectionEnd", 1)[0]
        self.assertIn("Call un.RemoveRecordedPath", section)
        self.assertNotIn('Delete "$INSTDIR\\$1"', section)
        check = script.split("Function un.RemoveRecordedPath\n", 1)[1].split("FunctionEnd", 1)[0]
        self.assertIn("GetFileAttributesW", check)
        self.assertIn("0x400", check)
        self.assertIn("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._+ -", check)
        self.assertIn("skipContinuation", section)
        self.assertNotIn("RMDir /r", check)
