#!/usr/bin/env bash
# Windows packages, buildable on Windows (Git Bash), Linux or macOS with the .NET 10 SDK and NSIS (makensis):
#   dist/Hearthpulse-Setup-<version>-win-x64.exe        setup wizard for the Windows app
#   dist/Hearthpulse-Portable-<version>-win-x64.zip     the Windows app as a zip: no setup, data kept next to it
#   dist/Hearthpulse-Preview-<version>-win-x64.zip      portable build of the cross-platform app, to try on Windows
#   dist/Hearthpulse-Files-<version>-win-x64.json       every file of the Windows app with its SHA-256 (delta updates)
#   dist/Hearthpulse-Delta-<prev>-<version>-win-x64.zip changed files, when smaller than setup and <prev> has a manifest
# Usage: build.sh [version] [all|app|preview]; app is the setup and portable zip, preview the cross-platform zip
# (the release workflow builds the two on separate runners at the same time).
set -euo pipefail

VERSION="${1:-0.16.0}"
PART="${2:-all}"
case "$PART" in all|app|preview) ;; *) echo "unknown part '$PART' (all, app or preview)" >&2; exit 2 ;; esac
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
git -C "$ROOT" submodule update --init --recursive -- external/Logix
DIST="$ROOT/dist"
WORK="$DIST/work/windows"
rm -rf "$WORK"
mkdir -p "$WORK" "$DIST"

# Authenticode (sign.sh): with signing secrets every Hearthpulse.exe, the uninstaller and the setup are signed with a
# timestamp; without them the packages are built unsigned and the log says so once.
SIGN="$ROOT/installer/windows/sign.sh"
export HEARTHPULSE_SIGN_DIR="$WORK/sign"
trap 'rm -rf "$HEARTHPULSE_SIGN_DIR"' EXIT
bash "$SIGN" --prepare
SIGN_MODE="$(bash "$SIGN" --mode)"

if [ "$PART" != preview ]; then
echo "== Publishing the Windows app (win-x64, self-contained)"
dotnet publish "$ROOT/src/Hearthpulse.App/Hearthpulse.App.csproj" -c Release -r win-x64 --self-contained true \
  -p:EnableWindowsTargeting=true -p:Version="$VERSION" -o "$WORK/app" -nologo -v q
python3 -B -I "$ROOT/installer/check_player.py" --published "$WORK/app/replay-player"
python3 -B -I "$ROOT/installer/check_app.py" "$WORK/app"
# Before the manifest, the portable zip and the setup: all three must carry the signed exe.
bash "$SIGN" "$WORK/app/Hearthpulse.exe"

# The uninstaller removes exactly the files the setup installed (deepest folders last), never a whole folder.
python3 -B -I "$ROOT/installer/windows/uninstall_list.py" "$WORK/app" "$WORK/uninstall-files.nsh"

# Delta updates (src/Hearthpulse.Core/Updates/DeltaUpdate.cs): this version's file list, and the files changed since
# the previous release when that release has a list too (CI only: previous.sh asks GitHub).
echo "== Manifest and delta package"
MANIFEST="$DIST/Hearthpulse-Files-$VERSION-win-x64.json"
python3 "$ROOT/installer/windows/delta.py" manifest "$WORK/app" "$VERSION" "$MANIFEST"
PREV=""
if [ -n "${GITHUB_REPOSITORY:-}" ]; then
  PREV="$("$ROOT/installer/windows/previous.sh" "$VERSION" "$WORK/previous")"
fi
if [ -n "$PREV" ]; then
  PREV_MANIFEST="$WORK/previous/Hearthpulse-Files-$PREV-win-x64.json"
  if [ "${SIMULATE_PREVIOUS:-}" = "true" ]; then
    mkdir -p "$WORK/previous"
    python3 "$ROOT/installer/windows/delta.py" simulate "$MANIFEST" "$PREV" "$PREV_MANIFEST"
  fi
  DELTA="$DIST/Hearthpulse-Delta-$PREV-$VERSION-win-x64.zip"
  python3 "$ROOT/installer/windows/delta.py" delta "$PREV_MANIFEST" "$MANIFEST" "$WORK/app" "$DELTA"
else
  echo "no previous release with a manifest: only the full setup"
fi
# The setup (about a minute of LZMA) and the portable zip read the same published folder: built at the same time.
echo "== Packing the portable Windows app"
(
rm -rf "$WORK/portable"
mkdir -p "$WORK/portable"
cp -r "$WORK/app" "$WORK/portable/Hearthpulse"
# portable.txt makes Hearthpulse keep its settings and history in a "data" folder next to Hearthpulse.exe.
printf 'Portable Hearthpulse: settings and match history are kept in the "data" folder next to Hearthpulse.exe.\r\nIt tells you when a new version is out but does not update itself.\r\n' > "$WORK/portable/Hearthpulse/portable.txt"
PORTABLE="$DIST/Hearthpulse-Portable-$VERSION-win-x64.zip"
rm -f "$PORTABLE"
(cd "$WORK/portable" && zip -qr -9 "$PORTABLE" Hearthpulse)
echo "wrote $PORTABLE"
) &
PORTABLE_PID=$!

echo "== Building the setup wizard"
SETUP="$DIST/Hearthpulse-Setup-$VERSION-win-x64.exe"
NSIS_SIGN=()
# The uninstaller is signed inside makensis (!uninstfinalize, NSIS 3.08+) before it is packed into the setup.
[ "$SIGN_MODE" = none ] || NSIS_SIGN=(-DSIGN_SCRIPT="$SIGN")
makensis -V2 -DVERSION="$VERSION" -DSOURCE_DIR="$WORK/app" -DOUT_FILE="$SETUP" \
  -DUNINSTALL_LIST="$WORK/uninstall-files.nsh" ${NSIS_SIGN[@]+"${NSIS_SIGN[@]}"} "$ROOT/installer/windows/hearthpulse.nsi"
bash "$SIGN" "$SETUP"
bash "$SIGN" --show "$SETUP" "$WORK/app/Hearthpulse.exe"

# A runtime update can change nearly every file. Compare against the final signed installer.
if [ -n "$PREV" ]; then
  PREV="$(python3 -B -I "$ROOT/installer/windows/delta.py" offer "$PREV" "$DELTA" "$SETUP" "$WORK/checked-delta.zip")"
fi
# The release job checks this marker against the archive names. An empty marker means full setup only.
printf '%s\n' "$PREV" > "$DIST/work/delta-previous.txt"
echo "wrote $SETUP"
wait "$PORTABLE_PID" || { echo "the portable zip was not built" >&2; exit 1; }
fi

if [ "$PART" != app ]; then
echo "== Publishing the cross-platform app preview (win-x64)"
dotnet publish "$ROOT/src/Hearthpulse.Desktop/Hearthpulse.Desktop.csproj" -c Release -r win-x64 --self-contained true \
  -p:Version="$VERSION" -o "$WORK/preview/Hearthpulse" -nologo -v q
python3 -B -I "$ROOT/installer/check_player.py" --published "$WORK/preview/Hearthpulse/replay-player"
python3 -B -I "$ROOT/installer/check_app.py" "$WORK/preview/Hearthpulse"
bash "$SIGN" "$WORK/preview/Hearthpulse/Hearthpulse.exe"
bash "$SIGN" --show "$WORK/preview/Hearthpulse/Hearthpulse.exe"
cp "$ROOT/installer/windows/notice.txt" "$WORK/preview/Hearthpulse/README.txt"
cp "$ROOT/installer/windows/notice.ru.txt" "$WORK/preview/Hearthpulse/README.ru.txt"
PREVIEW="$DIST/Hearthpulse-Preview-$VERSION-win-x64.zip"
rm -f "$PREVIEW"
(cd "$WORK/preview" && zip -qr -9 "$PREVIEW" Hearthpulse)
echo "wrote $PREVIEW"
fi
