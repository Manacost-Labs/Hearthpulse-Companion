# Sourced by build.sh. With no identity the default is an ad-hoc development build.
SIGNED_MAC=0
if [[ -n "${MAC_APP_IDENTITY:-}${MAC_INSTALLER_IDENTITY:-}${MAC_NOTARY_PROFILE:-}" || "${REQUIRE_BETA_SIGNATURES:-}" == true ]]; then
  if [[ "$ON_MAC" != 1 || "${MAC_APP_IDENTITY:-}" != "Developer ID Application: "* ||
        "${MAC_INSTALLER_IDENTITY:-}" != "Developer ID Installer: "* || -z "${MAC_NOTARY_PROFILE:-}" ]]; then
    echo "Missing Developer ID Application, Developer ID Installer or notary profile for macOS" >&2
    exit 1
  fi
  SIGNED_MAC=1
fi

notarize() {
  local upload="$1" target="$2"
  if [ -n "${MAC_NOTARY_KEYCHAIN:-}" ]; then
    xcrun notarytool submit "$upload" --keychain-profile "$MAC_NOTARY_PROFILE" --keychain "$MAC_NOTARY_KEYCHAIN" --wait
  else
    xcrun notarytool submit "$upload" --keychain-profile "$MAC_NOTARY_PROFILE" --wait
  fi
  xcrun stapler staple "$target"
  xcrun stapler validate "$target"
}

sign_app() {
  local bundle="$1" binary
  if [ "$SIGNED_MAC" = 1 ]; then
    # Sign nested native libraries first. The .NET host needs JIT under the hardened runtime.
    while IFS= read -r -d '' binary; do
      if file -b "$binary" | grep -q 'Mach-O'; then
        codesign --force --timestamp --options runtime --sign "$MAC_APP_IDENTITY" "$binary"
      fi
    done < <(find "$bundle/Contents/MacOS" -type f ! -name Hearthpulse -print0)
    codesign --force --timestamp --options runtime --entitlements "$HERE/entitlements.plist" --sign "$MAC_APP_IDENTITY" "$bundle"
    ditto -c -k --keepParent "$bundle" "$bundle.notary.zip"
    notarize "$bundle.notary.zip" "$bundle"
    rm -f "$bundle.notary.zip"
    spctl --assess --type execute "$bundle"
  else
    codesign --force --deep --sign - "$bundle"
  fi
  codesign --verify --deep --strict "$bundle"
}
