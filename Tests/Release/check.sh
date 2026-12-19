#!/usr/bin/env bash
# Checks what this mod's About.xml and Manifest.xml must say, and its Workshop preview, beyond what the release tool checks
# (see README.md here): the mod's name and address, the link to the source in its description, the Manifest's two
# addresses and the game version its version is for, and the preview's shape and size. The release tool runs it with every
# check and qualify, as one of release.toml's lint commands. It changes nothing, needs only xmllint, which macOS has,
# prints PASSED or FAILED for each check and exits 1 if any failed.
#   Tests/Release/check.sh
set -euo pipefail

ROOT=$(cd "$(dirname "$0")/../.." && pwd)
MOD="$ROOT/More or Less Rebuff"
ABOUT="$MOD/About/About.xml"
MANIFEST="$MOD/About/Manifest.xml"
PREVIEW="$MOD/About/Preview.png"
REPOSITORY=https://github.com/githubcreaker/rimworld-more-or-less-rebuff

command -v xmllint >/dev/null || { echo "check.sh: xmllint wasn't found." >&2; exit 2; }

failed=0
check() {
  local what=$1 detail=$2
  shift 2
  if "$@"; then
    echo "PASSED $what"
  else
    echo "FAILED $what ($detail)"
    failed=1
  fi
}

# The text of an XPath expression in a file, or nothing.
xpath() {
  xmllint --xpath "$2" "$1" 2>/dev/null || true
}

# check runs it, which shellcheck doesn't see.
# shellcheck disable=SC2329
same() { [ "$1" = "$2" ]; }

# The Workshop and the game's mod list show this name, and the mod's page links to this address.
name=$(xpath "$ABOUT" 'string(/ModMetaData/name)')
url=$(xpath "$ABOUT" 'string(/ModMetaData/url)')
check "About.xml's name is More or Less Rebuff" "$name" same "$name" "More or Less Rebuff"
check "About.xml's url is the repository" "$url" same "$url" "$REPOSITORY"

description=$(xpath "$ABOUT" 'string(/ModMetaData/description)')
check "About.xml's description links to the source" "no \"Source: $REPOSITORY\" line" \
  grep -q -x -F "Source: $REPOSITORY" <<<"$description"

# Manifest.xml, for mod managers: its address is this file on the default branch, and its version is for a game version
# the mod supports.
manifest_uri=$(xpath "$MANIFEST" 'string(/Manifest/manifestUri)')
download_uri=$(xpath "$MANIFEST" 'string(/Manifest/downloadUri)')
manifest_version=$(xpath "$MANIFEST" 'string(/Manifest/version)')
supported=$(xpath "$ABOUT" '/ModMetaData/supportedVersions/li/text()' | LC_ALL=C sort | tr '\n' ' ')
expected_uri="https://raw.githubusercontent.com/githubcreaker/rimworld-more-or-less-rebuff/master/More%20or%20Less%20Rebuff/About/Manifest.xml"
check "Manifest.xml's manifestUri is this file on the default branch" "$manifest_uri" same "$manifest_uri" "$expected_uri"
check "Manifest.xml's downloadUri is the repository" "$download_uri" same "$download_uri" "$REPOSITORY"
check "Manifest.xml's version is for a game version About.xml lists" "$manifest_version; listed: $supported" \
  grep -q -w -F "${manifest_version%.*}" <<<"$supported"

# The Workshop takes a preview of at most 1 MB, and shows it at 16:9.
preview_ok() {
  local header width height size
  header=$(head -c 24 "$PREVIEW" | od -An -tx1 | tr -d ' \n')
  [ "${header:0:16}" = 89504e470d0a1a0a ] || return 1
  width=$((16#${header:32:8}))
  height=$((16#${header:40:8}))
  size=$(wc -c <"$PREVIEW" | tr -d ' ')
  preview_detail="${width} x ${height}, $size bytes"
  [ $((width * 9)) -eq $((height * 16)) ] && [ "$size" -le 1048576 ]
}
preview_detail="not a PNG"
if [ -f "$PREVIEW" ] && preview_ok; then
  echo "PASSED Preview.png is a 16:9 PNG of at most 1 MB ($preview_detail)"
else
  echo "FAILED Preview.png is a 16:9 PNG of at most 1 MB ($preview_detail)"
  failed=1
fi

exit "$failed"
