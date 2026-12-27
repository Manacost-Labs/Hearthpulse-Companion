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

    def test_windows_publish_without_publisher_certificate(self):
        with tempfile.TemporaryDirectory() as folder:
            result = self.run_script(
                "bash installer/windows/sign.sh --prepare && bash installer/windows/sign.sh --mode",
                HEARTHPULSE_SIGN_DIR=folder + "/sign", PUBLISHING="true")
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertEqual(result.stdout.strip().splitlines()[-1], "none")

    def test_beta_uses_update_key_but_no_paid_signing_credentials(self):
        workflow = (ROOT / ".github/workflows/release.yml").read_text()
        credentials = [line for line in workflow.splitlines()
                       if "secrets.WINDOWS_SIGN_" in line or "secrets.AZURE_" in line]
        self.assertTrue(credentials)
        for line in credentials:
            self.assertIn("inputs.channel != 'Beta'", line)
        self.assertNotIn("MAC_SIGN_P12", workflow)
        self.assertIn("secrets.UPDATE_SIGNING_KEY", workflow)
        self.assertIn("installer/BETA_NOTES.md", workflow)
        self.assertIn("codesign --verify --deep --strict", (ROOT / "installer/macos/build.sh").read_text())

    def test_installer_preserves_mac_signature(self):
        mac = ROOT / "installer/macos"
        postinstall = (mac / "build.sh").read_text().split("<<'SH'", 1)[1].split("\nSH\n", 1)[0]
        for script in (postinstall, (mac / "Install Hearthpulse.command").read_text()):
            self.assertNotIn("codesign --force", script)
            self.assertNotIn("com.apple.quarantine", script)
