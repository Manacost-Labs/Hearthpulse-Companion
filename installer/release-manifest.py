#!/usr/bin/env python3
"""Writes latest.json, the signed fallback feed of a release, from its SHA256SUMS.txt.

    release-manifest.py <dist folder> <version> <owner/repo> <release notes file>

The app reads it from https://github.com/<repo>/releases/latest/download/latest.json when the GitHub API is out of
reach or rate-limited (src/Hearthpulse.Core/Updates/UpdateManifest.cs). installer/sign-sums.sh signs it with the
same Ed25519 key as SHA256SUMS.txt (latest.json.sig); an unsigned or changed manifest is refused by the app.

Format (schema 1): {"schema":1,"version":"0.17.0","tag":"v0.17.0","page":"https://github.com/<repo>/releases/tag/v0.17.0",
"notes":"<markdown>","assets":[{"name":…,"size":…,"sha256":…}, …]}: every file of SHA256SUMS.txt plus SHA256SUMS.txt
itself, sorted by name. Neither latest.json nor its .sig is listed (they cannot hash themselves).
"""

import hashlib
import json
import os
import re
import sys

NAME = re.compile(r"^[A-Za-z0-9][A-Za-z0-9._+-]{0,199}$")
VERSION = re.compile(r"^[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}$")
SUM_LINE = re.compile(r"^([0-9a-f]{64}) [ *]?(.+)$")


def fail(message):
    print(f"::error::{message}" if os.environ.get("GITHUB_ACTIONS") else f"error: {message}", file=sys.stderr)
    sys.exit(1)


def sha256(path):
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        for block in iter(lambda: handle.read(1 << 20), b""):
            digest.update(block)
    return digest.hexdigest()


def build(dist, version, repo, notes):
    if not VERSION.match(version):
        fail(f"{version!r} is not a version like 0.17.0")
    if not re.match(r"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$", repo):
        fail(f"{repo!r} is not owner/repo")
    sums_path = os.path.join(dist, "SHA256SUMS.txt")
    if not os.path.isfile(sums_path):
        fail(f"{sums_path} is missing: run after \"Checksums\"")

    assets = {}
    with open(sums_path, encoding="utf-8") as sums:
        for number, line in enumerate(sums, 1):
            line = line.rstrip("\r\n")
            if not line:
                continue
            match = SUM_LINE.match(line)
            if not match:
                fail(f"SHA256SUMS.txt line {number} is not '<sha256>  <name>'")
            digest, name = match.groups()
            path = os.path.join(dist, name)
            if not NAME.match(name) or not os.path.isfile(path):
                fail(f"SHA256SUMS.txt lists {name!r}, which is not a release file")
            if name in assets:
                fail(f"SHA256SUMS.txt lists {name} twice")
            if sha256(path) != digest:
                fail(f"{name} does not match its line in SHA256SUMS.txt")
            assets[name] = {"name": name, "size": os.path.getsize(path), "sha256": digest}

    if not assets:
        fail("SHA256SUMS.txt lists no files")
    assets["SHA256SUMS.txt"] = {"name": "SHA256SUMS.txt", "size": os.path.getsize(sums_path), "sha256": sha256(sums_path)}

    tag = "v" + version
    return {
        "schema": 1,
        "version": version,
        "tag": tag,
        "page": f"https://github.com/{repo}/releases/tag/{tag}",
        "notes": notes,
        "assets": [assets[name] for name in sorted(assets)],
    }


def main(argv):
    if len(argv) != 5:
        fail("usage: release-manifest.py <dist folder> <version> <owner/repo> <release notes file>")
    dist, version, repo, notes_path = argv[1:]
    out = os.path.join(dist, "latest.json")
    if os.path.exists(out):
        fail(f"{out} already exists")
    with open(notes_path, encoding="utf-8") as handle:
        notes = handle.read().strip()
    manifest = build(dist, version, repo, notes)
    # Compact, UTF-8, one trailing newline: the signature covers these exact bytes.
    with open(out, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(json.dumps(manifest, ensure_ascii=False, separators=(",", ":")) + "\n")
    print(f"latest.json: {version}, {len(manifest['assets'])} files")


if __name__ == "__main__":
    main(sys.argv)
