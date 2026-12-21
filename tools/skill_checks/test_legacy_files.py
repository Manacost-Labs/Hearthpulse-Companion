"""Run the legacy-file checks from the Windows installer with tiny test files and no registry."""
import hashlib
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest


COMPILER = shutil.which("makensis.exe")
LEGACY = Path(__file__).resolve().parents[2] / "installer" / "windows" / "legacy_files.nsh"


@unittest.skipUnless(sys.platform == "win32" and COMPILER, "requires Windows and makensis.exe")
class LegacyFileTests(unittest.TestCase):
    def test_exact_hash_busy_retry_and_replacement(self):
        with tempfile.TemporaryDirectory() as work:
            folder = Path(work)
            first = folder / "mscordaccore_amd64_amd64_10.0.1326.50504.dll"
            second = folder / "mscordaccore_amd64_amd64_10.0.1426.52326.dll"
            third = folder / "mscordaccore_amd64_amd64_10.0.1526.53008.dll"
            content = b"exact test component"
            for path in (first, second, third):
                path.write_bytes(content)
            source = LEGACY.read_text(encoding="utf-8").splitlines()
            for index, line in enumerate(source):
                if "!insertmacro CheckRetired" in line and "Runtime" in line:
                    fields = line.rsplit(" ", 2)
                    source[index] = f"{fields[0]} {len(content)} {hashlib.sha256(content).hexdigest()}"
            (folder / "legacy_files.nsh").write_text("\n".join(source), encoding="utf-8")
            (folder / "probe.nsi").write_text(r'''
Unicode true
RequestExecutionLevel user
SilentInstall silent
OutFile "probe.exe"
!include "LogicLib.nsh"
!include "legacy_files.nsh"
Section
  StrCpy $INSTDIR "$EXEDIR"
  StrCpy $1 "0.15.0"
  Call PrepareRetiredFiles
  ${If} $R5 == 0
    SetErrorLevel 1
    Abort
  ${EndIf}
  IfFileExists "$EXEDIR\cancel" 0 commit
    StrCpy $R5 0
    Call CloseRetiredFiles
    SetErrorLevel 3
    Abort
  commit:
  Call CloseRetiredFiles
  FileOpen $0 "$EXEDIR\receipt.txt" r
  ${Do}
    ClearErrors
    FileRead $0 $1
    IfErrors done
    StrCpy $1 $1 -2
    !insertmacro SkipRetiredEntries
    ; A known name in an old delta receipt should never reach the delete step.
    SetErrorLevel 2
    Abort
  ${Loop}
  done:
  FileClose $0
SectionEnd
''', encoding="utf-8")
            subprocess.run([COMPILER, "/V2", "probe.nsi"], cwd=folder, check=True, timeout=30)
            (folder / "receipt.txt").write_bytes(
                f"{first.name.upper()}\r\n{second.name}\r\nHearthpulse.Core.pdb\r\n".encode("ascii"))

            def probe():
                return subprocess.run([str(folder / "probe.exe"), "/S"], cwd=folder, timeout=30).returncode

            # An open file without FILE_SHARE_DELETE must leave earlier matches untouched.
            with third.open("rb"):
                self.assertEqual(probe(), 1)
            # A busy receipt must cancel the pending removal of every verified component.
            cancel = folder / "cancel"
            cancel.touch()
            self.assertEqual(probe(), 3)
            cancel.unlink()
            for path in (first, second, third):
                self.assertEqual(path.read_bytes(), content)
            first.write_bytes(content + b" extra")
            second.write_bytes(content[:-1] + b"!")
            self.assertEqual(probe(), 0)
            self.assertEqual(first.read_bytes(), content + b" extra")
            self.assertEqual(second.read_bytes(), content[:-1] + b"!")
            self.assertFalse(third.exists())
            third.write_bytes(content)
            third.chmod(0o444)
            first.write_bytes(content)
            try:
                self.assertEqual(probe(), 1)
                self.assertEqual(first.read_bytes(), content)
                self.assertEqual(third.read_bytes(), content)
            finally:
                third.chmod(0o666)
            self.assertEqual(probe(), 0)
            self.assertFalse(first.exists())
            self.assertFalse(third.exists())
            self.assertEqual(probe(), 0)
