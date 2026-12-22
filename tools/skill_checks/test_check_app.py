"""installer/check_app.py: what a publish may leave out (src/UnusedRuntimeFiles.targets), and what setup deletes for it."""
import importlib.util
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("check_app", ROOT / "installer" / "check_app.py")
check_app = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = check_app
spec.loader.exec_module(check_app)
Assembly = check_app.Assembly


def runtime_folder():
    """The newest shared .NET runtime on this machine, or None."""
    if not shutil.which("dotnet"):
        return None
    lines = subprocess.run(["dotnet", "--list-runtimes"], capture_output=True, text=True, check=True).stdout.splitlines()
    found = [line.split(" ", 2) for line in lines if line.startswith("Microsoft.NETCore.App ")]
    return Path(found[-1][2].strip("[]")) / found[-1][1] if found else None


class CheckAppTests(unittest.TestCase):
    def test_a_type_behind_a_facade_needs_the_assembly_that_defines_it(self):
        app = {"App": Assembly(uses={"netstandard": {"System.Net.Mail.MailAddress", "System.Uri"}}),
               "netstandard": Assembly(forwards={"System.Net.Mail.MailAddress": "System.Net.Mail", "System.Uri": "Uri"}),
               "Uri": Assembly()}
        self.assertEqual(check_app.missing_types(app), {("App", "System.Net.Mail"): {"System.Net.Mail.MailAddress"}})
        app["System.Net.Mail"] = Assembly()
        self.assertEqual(check_app.missing_types(app), {})

    def test_a_facade_may_forward_to_an_assembly_nobody_uses(self):
        self.assertEqual(check_app.missing_types({"netstandard": Assembly(forwards={"A.B": "Gone"})}), {})

    def test_compiled_xaml_names_the_assemblies_it_loads(self):
        name = b"System.Windows.Controls.Ribbon, Version=10.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089"
        record = bytes((0x1C, len(name) + 4, 3, 0, len(name))) + name
        self.assertEqual(check_app.baml_assemblies(b"\x07" + record), {"System.Windows.Controls.Ribbon"})
        self.assertEqual(check_app.baml_assemblies(b"\x01T" + name), set(), "a type name in an attribute is no record")

    def test_deps_json_may_only_name_shipped_files(self):
        with tempfile.TemporaryDirectory() as work:
            folder = Path(work)
            (folder / "here.dll").touch()
            files = {"runtime": {"lib/net10.0/here.dll": {}, "gone.dll": {}}, "native": {"runtimes/x/native/skia.pdb": {}},
                     "resources": {"lib/ru/a.resources.dll": {"locale": "ru"}}}
            (folder / "app.deps.json").write_text(json.dumps(
                {"runtimeTarget": {"name": "net/x"}, "targets": {"net": {}, "net/x": {"pack/1": files}}}), encoding="utf-8")
            self.assertEqual(check_app.missing_files(folder), ["gone.dll", "ru/a.resources.dll"])

    @unittest.skipUnless(runtime_folder(), "needs an installed .NET runtime")
    def test_reads_the_real_runtime(self):
        folder = runtime_folder()
        linq = check_app.read(folder / "System.Linq.dll")
        self.assertIn("System.Runtime", linq.uses)
        self.assertEqual(check_app.read(folder / "System.Runtime.dll").forwards["System.String"], "System.Private.CoreLib")
        app = check_app.read_app(folder)
        self.assertEqual(check_app.missing_types(app), {})
        del app["System.Linq"]
        self.assertIn("System.Linq", {home for _, home in check_app.missing_types(app)})


class RetiredFileTests(unittest.TestCase):
    def generate(self, *shipped):
        work = tempfile.TemporaryDirectory()
        self.addCleanup(work.cleanup)
        app, out = Path(work.name, "app"), Path(work.name, "files.nsh")
        for name in ("Hearthpulse.exe", *shipped):
            path = app / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.touch()
        subprocess.run([sys.executable, "-B", "-I", str(ROOT / "installer/windows/uninstall_list.py"), str(app), str(out)],
                       check=True, capture_output=True)
        return Path(f"{out}.retired").read_text(encoding="utf-8"), out.read_text(encoding="utf-8")

    def test_an_upgrade_deletes_what_left_the_app_and_the_uninstaller_tries_again(self):
        setup, uninstall = self.generate()
        self.assertIn('  Delete "$INSTDIR\\mscordbi.dll"\n', setup)
        self.assertIn('  RMDir "$INSTDIR\\runtimes\\win-x64\\native"\n  RMDir "$INSTDIR\\runtimes\\win-x64"\n', setup)
        self.assertNotIn("RMDir /r", setup)
        self.assertIn('  StrCpy $1 "mscordbi.dll"\n  Call un.RemoveRecordedPath', uninstall)

    def test_a_file_that_came_back_is_never_deleted(self):
        setup, _ = self.generate("MSCORDBI.dll", "runtimes/win-x64/native/other.dll")
        self.assertNotIn("mscordbi", setup.lower())
        self.assertNotIn('RMDir "$INSTDIR\\runtimes', setup)

    def test_setup_deletes_only_in_its_own_folder_and_after_the_new_files_are_there(self):
        text = (ROOT / "installer/windows/hearthpulse.nsi").read_text(encoding="utf-8-sig")
        install = text.split('Section "$(SecAppName)" SecApp', 1)[1].split("SectionEnd", 1)[0]
        copied, checked = install.index("File /r"), install.index("${If} $2 == $INSTDIR")
        deleted, registered = install.index('"${UNINSTALL_LIST}.retired"'), install.index("WriteRegStr")
        self.assertLess(copied, checked)
        self.assertLess(checked, deleted)
        self.assertLess(deleted, registered)


if __name__ == "__main__":
    unittest.main()
