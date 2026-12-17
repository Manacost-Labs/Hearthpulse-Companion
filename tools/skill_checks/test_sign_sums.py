"""installer/sign-sums.sh signs SHA256SUMS.txt the way the updater reads it, and refuses a release clients could not check.

Run from the repository root: python -B -I -m unittest discover -s tools/skill_checks -v
Needs bash and OpenSSL 3 (Ed25519 with -rawin): Linux CI, or Git Bash on Windows; skipped otherwise.
"""
import base64
import os
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "installer" / "sign-sums.sh"


def find_bash():
    # On Windows, System32\bash.exe is WSL's launcher and does not see this checkout's paths; prefer Git Bash.
    for candidate in (r"C:\Program Files\Git\bin\bash.exe", shutil.which("bash")):
        if candidate and os.path.isfile(candidate) and "system32" not in candidate.lower():
            return candidate
    return None


BASH = find_bash()


def sh(command, cwd):
    return subprocess.run([BASH, "-c", command], cwd=cwd, capture_output=True, text=True)


def usable():
    if not BASH:
        return False
    with tempfile.TemporaryDirectory() as tmp:
        probe = sh("openssl genpkey -algorithm ed25519 -out k.pem && echo x > m && "
                   "openssl pkeyutl -sign -inkey k.pem -rawin -in m -out s.bin", tmp)
        return probe.returncode == 0


@unittest.skipUnless(usable(), "bash with OpenSSL 3 (Ed25519) is not available")
class SignSumsTests(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.dir = Path(self._tmp.name)
        dist = self.dir / "dist"
        dist.mkdir()
        (dist / "Hearthpulse-Setup-0.15.0-win-x64.exe").write_bytes(b"setup")
        (dist / "SHA256SUMS.txt").write_bytes(b"0" * 64 + b"  Hearthpulse-Setup-0.15.0-win-x64.exe\n")
        for name in ("signing", "other"):
            self.assertEqual(sh(f"openssl genpkey -algorithm ed25519 -out {name}.pem && "
                                f"openssl pkey -in {name}.pem -pubout -out {name}.pub", self.dir).returncode, 0)
        (self.dir / "empty.pub").write_text("# no key yet\n", encoding="utf-8")
        # Rotation: the file may hold several blocks; comments around them are ignored.
        (self.dir / "both.pub").write_text("# old key\n" + (self.dir / "other.pub").read_text() + "# new key\n"
                                           + (self.dir / "signing.pub").read_text(), encoding="utf-8")
        # As the shipped file: the second block is marked as the one that signs releases.
        (self.dir / "marked.pub").write_text("# primary, kept offline\n" + (self.dir / "other.pub").read_text()
                                             + "# backup, signs releases: secret UPDATE_SIGNING_KEY\n"
                                             + (self.dir / "signing.pub").read_text(), encoding="utf-8")

    def tearDown(self):
        self._tmp.cleanup()

    def run_script(self, keyfile, secret=None, publishing=False, selftest=False, required=False):
        env = ["KEY_FILE_REQUIRED=true"] if required else []
        if secret:
            env.append(f'UPDATE_SIGNING_KEY="$(cat {secret})"')
        env.append(f"PUBLISHING={'true' if publishing else 'false'}")
        env.append(f"SIGN_SELFTEST={'true' if selftest else 'false'}")
        script = SCRIPT.as_posix()
        return sh(f'{" ".join(env)} bash "{script}" dist {keyfile}', self.dir)

    @property
    def sig(self):
        return self.dir / "dist" / "SHA256SUMS.txt.sig"

    def verify(self, pub):
        raw = base64.b64decode(self.sig.read_text().strip())
        (self.dir / "sig.bin").write_bytes(raw)
        return sh(f"openssl pkeyutl -verify -pubin -inkey {pub} -rawin -in dist/SHA256SUMS.txt -sigfile sig.bin",
                  self.dir).returncode == 0

    def test_the_secret_signs_and_an_embedded_key_verifies(self):
        result = self.run_script("both.pub", secret="signing.pem", publishing=True)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        text = self.sig.read_text()
        self.assertEqual(len(text.strip()), 88)
        self.assertTrue(text.endswith("\n"))
        self.assertEqual(len(base64.b64decode(text.strip())), 64)
        self.assertTrue(self.verify("signing.pub"))
        self.assertFalse(self.verify("other.pub"))
        self.assertIn("signature verified", result.stdout)

    def test_only_the_key_marked_as_signing_may_sign_a_release(self):
        result = self.run_script("marked.pub", secret="signing.pem", publishing=True)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertTrue(self.verify("signing.pub"))
        self.sig.unlink()

        # The other embedded key verifies too, but clients that trust only the marked key would refuse it.
        refused = self.run_script("marked.pub", secret="other.pem", publishing=True)
        self.assertNotEqual(refused.returncode, 0)
        self.assertIn("signs releases", refused.stdout + refused.stderr)
        self.assertFalse(self.sig.exists())
        trial = self.run_script("marked.pub", secret="other.pem", publishing=False)
        self.assertEqual(trial.returncode, 0, trial.stdout + trial.stderr)
        self.assertIn("a release would fail", trial.stdout)

    def test_a_secret_that_is_not_the_embedded_key_stops_the_release(self):
        result = self.run_script("other.pub", secret="signing.pem", publishing=True)
        self.assertNotEqual(result.returncode, 0)
        self.assertFalse(self.sig.exists())

    def test_an_embedded_key_without_the_secret_stops_publishing_but_not_a_trial_run(self):
        self.assertNotEqual(self.run_script("both.pub", publishing=True).returncode, 0)
        trial = self.run_script("both.pub", publishing=False)
        self.assertEqual(trial.returncode, 0, trial.stderr)
        self.assertIn("not signed", trial.stdout)
        self.assertFalse(self.sig.exists())

    def test_no_key_and_no_secret_publishes_unsigned_with_a_warning(self):
        result = self.run_script("empty.pub", publishing=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("not signed", result.stdout)
        self.assertFalse(self.sig.exists())
        self.assertEqual(self.run_script("missing.pub", publishing=True).returncode, 0)

    def test_a_missing_key_file_fails_publishing_once_core_embeds_it(self):
        self.assertNotEqual(self.run_script("missing.pub", publishing=True, required=True).returncode, 0)
        self.assertNotEqual(self.run_script("missing.pub", secret="signing.pem", publishing=True, required=True)
                            .returncode, 0)
        self.assertFalse(self.sig.exists())
        trial = self.run_script("missing.pub", publishing=False, required=True)
        self.assertEqual(trial.returncode, 0, trial.stderr)
        self.assertIn("a release would fail", trial.stdout)
        self.assertEqual(self.run_script("empty.pub", publishing=True, required=True).returncode, 0)

    def test_a_secret_with_no_embedded_key_signs_and_warns(self):
        result = self.run_script("empty.pub", secret="signing.pem", publishing=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("carries no update key", result.stdout)
        self.assertTrue(self.verify("signing.pub"))

    def test_the_selftest_signs_with_a_throwaway_key_and_only_in_trial_runs(self):
        result = self.run_script("both.pub", selftest=True)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn("a changed byte and another key rejected", result.stdout)
        self.assertTrue(self.sig.exists())
        self.assertFalse(self.verify("signing.pub"))
        self.sig.unlink()
        self.assertNotEqual(self.run_script("both.pub", selftest=True, publishing=True).returncode, 0)

    # ---- latest.json, the fallback feed: signed with the same key, refused with the wrong one -------------------

    @property
    def manifest_sig(self):
        return self.dir / "dist" / "latest.json.sig"

    def verify_manifest(self, pub):
        raw = base64.b64decode(self.manifest_sig.read_text().strip())
        (self.dir / "msig.bin").write_bytes(raw)
        return sh(f"openssl pkeyutl -verify -pubin -inkey {pub} -rawin -in dist/latest.json -sigfile msig.bin",
                  self.dir).returncode == 0

    def write_manifest(self):
        (self.dir / "dist" / "latest.json").write_bytes(b'{"schema":1,"version":"0.15.0"}\n')

    def test_the_fallback_feed_is_signed_with_the_release_key(self):
        self.write_manifest()
        result = self.run_script("marked.pub", secret="signing.pem", publishing=True)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn("latest.json signature verified", result.stdout)
        self.assertEqual(len(self.manifest_sig.read_text().strip()), 88)
        self.assertTrue(self.verify_manifest("signing.pub"))
        self.assertFalse(self.verify_manifest("other.pub"))
        # The two signatures are bound to their own files.
        self.assertNotEqual(self.sig.read_text(), self.manifest_sig.read_text())

    def test_a_release_refused_for_its_key_leaves_no_feed_signature(self):
        self.write_manifest()
        refused = self.run_script("marked.pub", secret="other.pem", publishing=True)
        self.assertNotEqual(refused.returncode, 0)
        self.assertFalse(self.sig.exists())
        self.assertFalse(self.manifest_sig.exists())

    def test_the_selftest_signs_the_feed_too(self):
        self.write_manifest()
        result = self.run_script("both.pub", selftest=True)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn("latest.json signature verified and bound to its file", result.stdout)
        self.assertTrue(self.manifest_sig.exists())
        self.assertFalse(self.verify_manifest("signing.pub"))

    def test_without_a_feed_nothing_else_is_written(self):
        result = self.run_script("marked.pub", secret="signing.pem", publishing=True)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertFalse(self.manifest_sig.exists())


class ReleaseManifestTests(unittest.TestCase):
    """installer/release-manifest.py: latest.json from SHA256SUMS.txt, in the shape UpdateManifest.Parse accepts."""

    SCRIPT = ROOT / "installer" / "release-manifest.py"

    def setUp(self):
        import hashlib
        self._tmp = tempfile.TemporaryDirectory()
        self.dir = Path(self._tmp.name)
        self.dist = self.dir / "dist"
        self.dist.mkdir()
        files = {"Hearthpulse-Setup-0.17.0-win-x64.exe": b"setup", "hearthpulse_0.17.0_amd64.deb": b"deb"}
        lines = []
        for name, data in files.items():
            (self.dist / name).write_bytes(data)
            lines.append(f"{hashlib.sha256(data).hexdigest()}  {name}\n")
        (self.dist / "SHA256SUMS.txt").write_text("".join(lines), encoding="utf-8", newline="\n")
        (self.dir / "notes.md").write_text("## 0.17.0\n- Fallback feed\n", encoding="utf-8")

    def tearDown(self):
        self._tmp.cleanup()

    def run_manifest(self, version="0.17.0", repo="Zulut30/Hearthpulse-Companion"):
        import sys
        return subprocess.run([sys.executable, "-I", str(self.SCRIPT), str(self.dist), version, repo,
                               str(self.dir / "notes.md")], capture_output=True, text=True)

    def test_lists_every_checksummed_file_with_size_and_hash(self):
        import hashlib
        import json
        result = self.run_manifest()
        self.assertEqual(result.returncode, 0, result.stderr)
        raw = (self.dist / "latest.json").read_bytes()
        self.assertTrue(raw.endswith(b"\n"))
        manifest = json.loads(raw)
        self.assertEqual(manifest["schema"], 1)
        self.assertEqual(manifest["version"], "0.17.0")
        self.assertEqual(manifest["tag"], "v0.17.0")
        self.assertEqual(manifest["page"], "https://github.com/Zulut30/Hearthpulse-Companion/releases/tag/v0.17.0")
        self.assertEqual(manifest["notes"], "## 0.17.0\n- Fallback feed")
        names = [a["name"] for a in manifest["assets"]]
        self.assertEqual(names, sorted(["Hearthpulse-Setup-0.17.0-win-x64.exe", "hearthpulse_0.17.0_amd64.deb", "SHA256SUMS.txt"]))
        setup = next(a for a in manifest["assets"] if a["name"].startswith("Hearthpulse-Setup"))
        self.assertEqual(setup["size"], 5)
        self.assertEqual(setup["sha256"], hashlib.sha256(b"setup").hexdigest())

    def test_a_file_that_does_not_match_its_checksum_stops_the_release(self):
        (self.dist / "hearthpulse_0.17.0_amd64.deb").write_bytes(b"changed")
        result = self.run_manifest()
        self.assertNotEqual(result.returncode, 0)
        self.assertFalse((self.dist / "latest.json").exists())

    def test_a_bad_version_or_repo_is_refused(self):
        self.assertNotEqual(self.run_manifest(version="0.17").returncode, 0)
        self.assertNotEqual(self.run_manifest(repo="not a repo").returncode, 0)
        self.assertFalse((self.dist / "latest.json").exists())


if __name__ == "__main__":
    unittest.main()
