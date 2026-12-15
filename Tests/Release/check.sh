#!/usr/bin/env bash
# Checks the mod folder before a release: what About.xml and Manifest.xml say, the Workshop preview, that the folder
# holds nothing that isn't committed, and that its MoreOrLessRebuff.dll, and the last commit's, are what the source builds. It
# changes nothing here: the builds go to a throwaway folder. It needs the .NET 10 SDK and RimWorld 1.7 for the build
# (set RIMWORLD_DIR if the game isn't in Steam's default place), and xmllint, which macOS has. It prints PASSED or
# FAILED for each check and exits 1 if any failed.
#   Tests/Release/check.sh
set -euo pipefail

ROOT=$(cd "$(dirname "$0")/../.." && pwd)
MOD="$ROOT/More or Less Rebuff"
ABOUT="$MOD/About/About.xml"
MANIFEST="$MOD/About/Manifest.xml"
PREVIEW="$MOD/About/Preview.png"
DLL="$MOD/1.7/Assemblies/MoreOrLessRebuff.dll"
PROJECT="$ROOT/Source/MoreOrLessRebuff/MoreOrLessRebuff.csproj"
RIMWORLD_DIR=${RIMWORLD_DIR:-"$HOME/Library/Application Support/Steam/steamapps/common/RimWorld"}
WORK=$(mktemp -d "${TMPDIR:-/tmp}/moreorlessrebuff-release-check.XXXXXX")
trap 'rm -rf "$WORK"' EXIT

for tool in xmllint git dotnet; do
  command -v "$tool" >/dev/null || { echo "check.sh: $tool wasn't found." >&2; exit 2; }
done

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

check "About.xml and Manifest.xml are well-formed XML" "xmllint" xmllint --noout "$ABOUT" "$MANIFEST"

package_id=$(xpath "$ABOUT" 'string(/ModMetaData/packageId)')
name=$(xpath "$ABOUT" 'string(/ModMetaData/name)')
url=$(xpath "$ABOUT" 'string(/ModMetaData/url)')
# The deploy and the in-game tests look for this packageId, and the Workshop shows this name.
check "About.xml's packageId is githubcreaker.MoreOrLessRebuff" "$package_id" same "$package_id" githubcreaker.MoreOrLessRebuff
check "About.xml's name is More or Less Rebuff" "$name" same "$name" "More or Less Rebuff"
check "About.xml's url is the repository" "$url" same "$url" https://github.com/githubcreaker/rimworld-more-or-less-rebuff

# The game versions About.xml lists, and the version folders the mod has: the same, each folder with the DLL.
supported=$(xpath "$ABOUT" '/ModMetaData/supportedVersions/li/text()' | LC_ALL=C sort | tr '\n' ' ')
folders=$(find "$MOD" -mindepth 1 -maxdepth 1 -type d -name '[0-9]*.[0-9]*' -exec basename {} \; | LC_ALL=C sort | tr '\n' ' ')
check "About.xml lists the game versions the mod has a folder for, and no others" "listed: $supported; folders: $folders" same "$supported" "$folders"
for version in $folders; do
  check "the $version folder has MoreOrLessRebuff.dll" "$MOD/$version/Assemblies" test -f "$MOD/$version/Assemblies/MoreOrLessRebuff.dll"
done

description=$(xpath "$ABOUT" 'string(/ModMetaData/description)')
check "About.xml's description links to the source" "no \"Source: $url\" line" grep -q -x -F "Source: $url" <<<"$description"

# Manifest.xml, for mod managers: its version is the project's, its address this file's on the default branch.
project_version=$(xpath "$PROJECT" 'string(/Project/PropertyGroup/Version)')
manifest_version=$(xpath "$MANIFEST" 'string(/Manifest/version)')
manifest_uri=$(xpath "$MANIFEST" 'string(/Manifest/manifestUri)')
download_uri=$(xpath "$MANIFEST" 'string(/Manifest/downloadUri)')
identifier=$(xpath "$MANIFEST" 'string(/Manifest/identifier)')
expected_uri="https://raw.githubusercontent.com/githubcreaker/rimworld-more-or-less-rebuff/master/More%20or%20Less%20Rebuff/About/Manifest.xml"
check "Manifest.xml's version is the project's" "manifest $manifest_version, project $project_version" same "$manifest_version" "$project_version"
check "Manifest.xml's version is for a game version About.xml lists" "$manifest_version" grep -q -w -F "${manifest_version%.*}" <<<"$supported"
check "Manifest.xml's manifestUri is this file on the default branch" "$manifest_uri" same "$manifest_uri" "$expected_uri"
check "Manifest.xml's downloadUri is the repository" "$download_uri" same "$download_uri" "$url"
check "Manifest.xml's identifier is MoreOrLessRebuff" "$identifier" same "$identifier" MoreOrLessRebuff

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

# A deploy, or an upload, takes everything in the mod folder but .DS_Store, so anything there must be committed: no
# file that the last commit lacks, ignored or not, and none that differs from it, changed, deleted or staged.
stray=$(cd "$ROOT" && git ls-files --others --exclude-standard -- "More or Less Rebuff"; cd "$ROOT" && git ls-files --others --ignored --exclude-standard -- "More or Less Rebuff" | grep -v -E '(^|/)\.DS_Store$' || true; cd "$ROOT" && git diff --name-only HEAD -- "More or Less Rebuff")
check "the mod folder holds nothing that isn't committed, but .DS_Store" "$(echo "$stray" | tr '\n' ' ')" same "$stray" ""
# The DLL, built again from the source into a throwaway folder: the one in the mod folder from the source as it is,
# which a deploy or an upload takes, and the last commit's from that commit's source, exported with git archive. The
# build is deterministic and has no debug information, so the same source gives the same bytes wherever it is built.
build() {
  dotnet build "$1/Source/MoreOrLessRebuff" -c Release --disable-build-servers -nologo -v quiet \
    "-p:RimWorldInstallDir=$RIMWORLD_DIR/" "-p:OutputPath=$2/" "-p:IntermediateOutputPath=$WORK/obj-${2##*/}/" >"$2.log" 2>&1
}
compare_build() {
  local what=$1 source=$2 built=$3 dll=$4
  if build "$source" "$built"; then
    check "$what" "$(shasum "$dll" "$built/MoreOrLessRebuff.dll" | cut -c1-12 | tr '\n' ' ')" cmp -s "$dll" "$built/MoreOrLessRebuff.dll"
  else
    echo "FAILED $what (the build failed:)"
    cat "$built.log"
    failed=1
  fi
}
echo "Building the mod, as it is and as last committed, into $WORK"
compare_build "the mod folder's MoreOrLessRebuff.dll is what the source builds" "$ROOT" "$WORK/out" "$DLL"
mkdir -p "$WORK/head"
git -C "$ROOT" archive HEAD | tar -x -C "$WORK/head"
git -C "$ROOT" show "HEAD:More or Less Rebuff/1.7/Assemblies/MoreOrLessRebuff.dll" >"$WORK/head.dll"
compare_build "the last commit's MoreOrLessRebuff.dll is what that commit's source builds" "$WORK/head" "$WORK/out-head" "$WORK/head.dll"

exit "$failed"
