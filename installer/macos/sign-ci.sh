#!/usr/bin/env bash
# Run only on an ephemeral macOS runner. Never replace a developer's login keychain.
set -euo pipefail
[[ "${GITHUB_ACTIONS:-}" == true && "${RUNNER_ENVIRONMENT:-}" == github-hosted && "${RUNNER_OS:-}" == macOS ]] || exit 1
: "${MAC_SIGN_P12:?Missing signing identities}" "${MAC_SIGN_PASSWORD:?Missing certificate password}"
: "${MAC_NOTARY_P8:?Missing notary key}" "${MAC_NOTARY_KEY_ID:?Missing key ID}" "${MAC_NOTARY_ISSUER:?Missing issuer}"
umask 077
folder="$(mktemp -d "$RUNNER_TEMP/hearthpulse.XXXXXX")"
keychain="$folder/sign.keychain-db"
trap 'security delete-keychain "$keychain" >/dev/null 2>&1 || true; rm -rf "$folder"' EXIT
password="$(openssl rand -hex 32)"
security create-keychain -p "$password" "$keychain"
security set-keychain-settings -lut 7200 "$keychain"
security unlock-keychain -p "$password" "$keychain"
security list-keychains -d user -s "$keychain" "$HOME/Library/Keychains/login.keychain-db"
printf '%s' "$MAC_SIGN_P12" | base64 -D > "$folder/sign.p12"
security import "$folder/sign.p12" -k "$keychain" -P "$MAC_SIGN_PASSWORD" -T /usr/bin/codesign -T /usr/bin/productbuild
security set-key-partition-list -S apple-tool:,apple: -s -k "$password" "$keychain" >/dev/null
printf '%s' "$MAC_NOTARY_P8" | base64 -D > "$folder/key.p8"
export MAC_NOTARY_PROFILE=hearthpulse-beta
xcrun notarytool store-credentials "$MAC_NOTARY_PROFILE" --keychain "$keychain" --key "$folder/key.p8" --key-id "$MAC_NOTARY_KEY_ID" --issuer "$MAC_NOTARY_ISSUER"
export MAC_NOTARY_KEYCHAIN="$keychain"
unset MAC_SIGN_P12 MAC_SIGN_PASSWORD MAC_NOTARY_P8 MAC_NOTARY_KEY_ID MAC_NOTARY_ISSUER
rm -f "$folder/sign.p12" "$folder/key.p8"
bash "$(dirname "$0")/build.sh" "$@"
