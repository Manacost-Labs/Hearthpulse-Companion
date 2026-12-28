"""The publish must contain one complete copy of the exact approved player."""
import hashlib
import importlib.util
from pathlib import Path
import subprocess
import sys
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
                '<script type="module" src="./assets/boot-hash.js" referrerpolicy="no-referrer"></script>'
                '<link rel="modulepreload" href="./assets/boot-hash.js">'
                '<script type="module" src="./assets/app-hash.js"></script>'
                '<link rel="stylesheet" href="./assets/app-hash.css"><div id="app"></div>', encoding="utf-8")
            (root / "assets/boot-hash.js").write_text("export const ready = true;", encoding="utf-8")
            (root / "assets/app-hash.js").write_text(
                'import{ready}from"./boot-hash.js";'
                'new Worker(new URL(new URL("decode.worker-hash.js",import.meta.url).href,import.meta.url))', encoding="utf-8")
            (root / "assets/app-hash.css").write_text("body {}", encoding="utf-8")
            (root / "assets/decode.worker-hash.js").write_text("self.onmessage = () => {};", encoding="utf-8")
            (root / "ui/logo.svg").write_text("<svg/>", encoding="utf-8")

    def test_next_setup_can_remove_only_the_previously_installed_bundles(self):
        # The next uninstaller knows only the next hashes. Keep these alongside the delta additions.
        with tempfile.TemporaryDirectory() as work:
            app = Path(work) / "app"
            app.mkdir()
            self.publish.rename(app / "replay-player")
            (app / "Hearthpulse.exe").touch()
            out = Path(work) / "files.nsh"
            generate = script.with_name("windows") / "uninstall_list.py"
            subprocess.run([sys.executable, "-B", "-I", str(generate), str(app), str(out)], check=True,
                           capture_output=True)
            removes = out.read_text(encoding="utf-8")
            self.assertIn('  StrCpy $1 "Hearthpulse.exe"\n  Call un.RemoveRecordedPath', removes)
            self.assertIn('  StrCpy $1 "replay-player\\ui\\"\n  Call un.RemoveRecordedPath', removes)
            self.assertNotIn('Delete "$INSTDIR', removes)
            self.assertNotIn("RMDir ", removes)
            receipt = Path(str(out) + ".player").read_text(encoding="utf-8").splitlines()
            self.assertEqual(len(receipt), 4)
            for name in ("boot-hash.js", "app-hash.js", "app-hash.css", "decode.worker-hash.js"):
                self.assertIn(f'  FileWrite $0 "replay-player\\assets\\{name}$\\r$\\n"', receipt)

    def test_full_upgrades_remember_the_versioned_runtime_file_without_wildcards(self):
        with tempfile.TemporaryDirectory() as work:
            app = Path(work) / "app"
            app.mkdir()
            runtime = "mscordaccore_amd64_amd64_10.0.1626.57010.dll"
            for filename in (runtime, "mscordaccore_custom.dll", "notes.txt"):
                (app / filename).touch()
            out = Path(work) / "files.nsh"
            generate = script.with_name("windows") / "uninstall_list.py"
            subprocess.run([sys.executable, "-B", "-I", str(generate), str(app), str(out)], check=True,
                           capture_output=True)
            receipt = Path(str(out) + ".player").read_text(encoding="utf-8").splitlines()
            self.assertEqual(receipt, [f'  FileWrite $0 "{runtime}$\\r$\\n"'])

    def test_uninstaller_stops_before_removing_shortcuts_if_the_list_is_locked(self):
        setup = (script.parent / "windows/hearthpulse.nsi").read_text(encoding="utf-8")
        uninstall = setup.split('Section "un.$(UnSecAppName)"', 1)[1].split('SectionEnd', 1)[0]
        before_delete = uninstall.split('Delete "', 1)[0]
        self.assertLess(before_delete.index('openReceipt:'), before_delete.index('!insertmacro RequireAppClosed'))
        self.assertIn('CreateFileW(w "$INSTDIR\\uninstall-extra.txt", i 0x80010000, i 0', before_delete)
        self.assertIn('FileSeek $0 0 END', before_delete)
        self.assertIn('FileSeek $0 0 CUR', before_delete)
        preflight = before_delete.split('Call un.RemoveRecordedPath', 1)[0]
        self.assertIn('Call un.RemoveRecordedPath', before_delete)
        self.assertIn('FileSeek $0 0 CUR $R5\n    IfErrors closeReceipt\n'
                      '    StrCmp $R5 $R4 0 closeReceipt\n'
                      '    FileSeek $0 0 SET\n    IfErrors closeReceipt', preflight)
        self.assertIn('IfErrors receiptFailed', uninstall.split('Delete "$INSTDIR\\uninstall-extra.txt"', 1)[1].split('Delete "', 1)[0])
        failure = uninstall.split('receiptFailed:', 1)[1].split('receiptDone:', 1)[0]
        self.assertIn('/SD IDCANCEL IDRETRY openReceipt', failure)
        self.assertIn('Abort', failure)

    def test_setup_uses_delta_names_for_every_generated_entry(self):
        generate = script.with_name("windows") / "uninstall_list.py"
        with tempfile.TemporaryDirectory() as work:
            app = Path(work) / "app"
            app.mkdir()
            (app / "amp&.dll").touch()
            out = Path(work) / "files.nsh"
            result = subprocess.run([sys.executable, "-B", "-I", str(generate), str(app), str(out)],
                                    capture_output=True)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn(b"amp&.dll", result.stderr)
            self.assertFalse(out.exists())

    def test_setup_checks_the_receipt_before_installing_files(self):
        setup = (script.parent / "windows/hearthpulse.nsi").read_text(encoding="utf-8")
        install = setup.split('Section "$(SecAppName)" SecApp', 1)[1].split('SectionEnd', 1)[0]
        self.assertLess(install.index('Call RecordPlayerFiles'), install.index('File /r'))
        receipt = setup.split('Function RecordPlayerFiles\n', 1)[1].split('FunctionEnd', 1)[0]
        self.assertRegex(receipt, r'FileOpen .*uninstall-extra\.txt" a\s+IfErrors')
        self.assertRegex(receipt, r'!include "\$\{UNINSTALL_LIST\}\.player"\s+IfErrors')
        self.assertLess(receipt.index('retryReceipt:'), receipt.index('!insertmacro RequireAppClosed'))
        self.assertIn('IDRETRY retryReceipt', receipt)
        self.assertIn('/SD IDCANCEL', receipt)
        self.assertIn('Abort', receipt)

    def test_legacy_files_are_scoped_to_the_registered_upgrade_and_known_builds(self):
        setup = (script.parent / "windows/hearthpulse.nsi").read_text(encoding="utf-8")
        legacy = (script.parent / "windows/legacy_files.nsh").read_text(encoding="utf-8")
        self.assertIn('!include "${__FILEDIR__}\\legacy_files.nsh"', setup)
        receipt = setup.split("Function RecordPlayerFiles\n", 1)[1].split("FunctionEnd", 1)[0]
        self.assertLess(receipt.index('$2 == $INSTDIR'), receipt.index("Call PrepareRetiredFiles"))
        self.assertLess(receipt.index("Call PrepareRetiredFiles"), receipt.index("FileOpen $0"))
        self.assertLess(receipt.index("FileClose $0"), receipt.index("Call CloseRetiredFiles"))
        self.assertIn("Call CloseRetiredFiles", receipt.split("receiptFailed:", 1)[1])
        self.assertIn("!insertmacro SkipRetiredEntries", setup)
        for build in ["1326.50504", "1426.52326", "1526.53008"]:
            self.assertIn(f'"mscordaccore_amd64_amd64_10.0.{build}.dll"', legacy)
        cases = [row for row in legacy.splitlines() if row.lstrip().startswith("!insertmacro CheckRetired ")]
        self.assertEqual(len(cases), 7)
        for row in cases:
            self.assertRegex(row, r" \d+ [0-9A-F]{64}$")
        self.assertIn("bcrypt::BCryptHash", legacy)
        self.assertIn("kernel32::SetFileInformationByHandle", legacy)
        self.assertNotIn('Delete "$INSTDIR\\Hearthpulse.pdb"', setup)
        self.assertNotIn('Delete "$INSTDIR\\Hearthpulse.Core.pdb"', setup)

    def test_exact_copy(self):
        player.check(self.publish, self.source)

    def test_changed_script(self):
        with (self.publish / "assets/app-hash.js").open("a", encoding="utf-8") as file:
            file.write("/* different content */")
        with self.assertRaisesRegex(ValueError, "differs from the build"):
            player.check(self.publish, self.source)

    def test_required_attributes_and_host(self):
        page = self.publish / "app.html"
        html = page.read_text(encoding="utf-8")
        for missing in ('type="module"', 'rel="stylesheet"', 'id="app"'):
            with self.subTest(missing=missing):
                page.write_text(html.replace(missing, ""), encoding="utf-8")
                with self.assertRaises(ValueError):
                    player.check(self.publish)

    def test_boot_module_must_match_preload_and_import(self):
        page = self.publish / "app.html"
        html = page.read_text(encoding="utf-8")
        for changed in (html.replace('referrerpolicy="no-referrer"', ''),
                        html.replace('rel="modulepreload"', 'rel="stylesheet"'),
                        html.replace('href="./assets/boot-', 'href="./assets/other-'),
                        html + '<link rel="modulepreload" href="./assets/boot-hash.js">'):
            page.write_text(changed, encoding="utf-8")
            with self.assertRaises(ValueError):
                player.check(self.publish)
        page.write_text(html, encoding="utf-8")
        js = self.publish / "assets/app-hash.js"
        js.write_text(js.read_text(encoding="utf-8").replace("boot-hash", "boot-old"), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "import"):
            player.check(self.publish)

    def test_invalid_decoder_paths(self):
        js = self.publish / "assets/app-hash.js"
        legitimate = js.read_text(encoding="utf-8")
        for code in (legitimate.replace(".href", ".origin"), legitimate.replace(".href", ".pathname"),
                     '/* decode.worker-hash.js */',
                     'new Worker("./decode.worker-hash.js")',
                     'new Worker(new URL("../decode.worker-hash.js",import.meta.url))'):
            with self.subTest(code=code):
                js.write_text(code, encoding="utf-8")
                with self.assertRaises(ValueError):
                    player.check(self.publish)

    def test_symlink_in_original_build(self):
        link = self.source / "ui"
        (link / "logo.svg").unlink()
        link.rmdir()
        target = self.publish / "ui"
        if sys.platform == "win32":
            # Junctions do not require Developer Mode. Cleanup removes only the directory entry.
            import _winapi
            _winapi.CreateJunction(str(target), str(link))
            self.addCleanup(link.rmdir)
        else:
            link.symlink_to(target, target_is_directory=True)
        with self.assertRaisesRegex(ValueError, "symlink"):
            player.check(self.publish, self.source)

    def test_unset_source_uses_the_same_sibling_as_msbuild(self):
        self.assertEqual(self.source, player.build_directory(self.publish, str(self.source)))
        folder = self.publish.parent / "Prometeusz" / "packages" / "player" / "dist"
        self.assertEqual(folder, player.build_directory(self.publish, ""))

    def test_incomplete_or_unexpected_package(self):
        for file in ("app.html", "ui/logo.svg", "assets/boot-hash.js", "assets/app-hash.js", "assets/app-hash.css", "assets/decode.worker-hash.js"):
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

    def test_fonts_are_the_listed_ones_with_their_licence(self):
        fonts = self.publish / "fonts"
        fonts.mkdir()
        font, listing, licence = fonts / "manrope-latin.woff2", fonts / "FONTS.sha256", fonts / "OFL.txt"
        digest = hashlib.sha256(b"font").hexdigest()

        def reset():
            font.write_bytes(b"font")
            listing.write_text(f"{digest}  {font.name}\n", encoding="utf-8")
            licence.write_text("OFL", encoding="utf-8")

        reset()
        with self.assertRaisesRegex(ValueError, "unreferenced"):
            player.check(self.publish)
        (self.publish / "assets/app-hash.css").write_text(
            "@font-face{src:url(../fonts/manrope-latin.woff2) format('woff2')}", encoding="utf-8")
        player.check(self.publish)
        for break_it in (font.unlink, listing.unlink, licence.unlink, lambda: font.write_bytes(b"other"),
                         lambda: (fonts / "game.woff2").write_bytes(b"font"), lambda: (fonts / "game.ttf").write_bytes(b"font")):
            break_it()
            with self.assertRaises(ValueError):
                player.check(self.publish)
            for extra in ("game.woff2", "game.ttf"):
                (fonts / extra).unlink(missing_ok=True)
            reset()
        player.check(self.publish)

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
