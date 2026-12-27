import os
from pathlib import Path
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]


@unittest.skipIf(os.name == "nt", "Packaging scripts run on Linux and macOS")
class BetaSigning(unittest.TestCase):
    def run_script(self, command, **env):
        return subprocess.run(["bash", "-eu", "-c", command], cwd=ROOT, capture_output=True,
                              text=True, env={"PATH": os.environ["PATH"], **env})

    def test_mac_rejects_missing_or_partial_config(self):
        cmd = 'ON_MAC=1; source installer/macos/sign.sh; echo "$SIGNED_MAC"'
        self.assertEqual(self.run_script(cmd).stdout.strip(), "0")
        for options in (dict(REQUIRE_BETA_SIGNATURES="true"), dict(MAC_APP_IDENTITY="partial")):
            result = self.run_script(cmd, **options)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("Missing Developer ID", result.stderr)
        result = self.run_script(cmd, MAC_APP_IDENTITY="Developer ID Application: Example",
                                 MAC_INSTALLER_IDENTITY="Developer ID Installer: Example",
                                 MAC_NOTARY_PROFILE="test")
        self.assertEqual(result.stdout.strip(), "1")

    def test_no_unsigned_or_test_windows_beta(self):
        with tempfile.TemporaryDirectory() as folder:
            for test_signing in ("true", "false"):
                result = self.run_script("bash installer/windows/sign.sh --prepare",
                                         HEARTHPULSE_SIGN_DIR=folder + "/sign",
                                         REQUIRE_BETA_SIGNATURES="true", SIGN_SELFTEST=test_signing)
                self.assertNotEqual(result.returncode, 0)
                self.assertIn("production Authenticode", result.stderr)

    def test_installer_preserves_mac_signature(self):
        mac = ROOT / "installer/macos"
        postinstall = (mac / "build.sh").read_text().split("<<'SH'", 1)[1].split("\nSH\n", 1)[0]
        for script in (postinstall, (mac / "Install Hearthpulse.command").read_text()):
            self.assertNotIn("codesign --force", script)
            self.assertNotIn("com.apple.quarantine", script)
