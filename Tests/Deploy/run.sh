#!/usr/bin/env bash
# Tests the build's DeployToRimWorld option, which mirrors the mod into a folder in RimWorld's Mods folder and deletes
# anything else in that folder. It checks that a deploy copies exactly the mod's files and leaves the rest of Mods alone,
# and that it stops, having changed nothing, when the folder isn't the mod's own. Each case runs only the deploy target,
# on a copy of the project file and the mod folder, into a throwaway Mods folder. So it touches neither this repository
# nor the game, needs only the .NET 10 SDK, and takes a few seconds. It prints PASSED or FAILED for each case, with the
# build's output for a failure, and exits 1 if any failed.
#   Tests/Deploy/run.sh
set -euo pipefail

ROOT=$(cd "$(dirname "$0")/../.." && pwd)
WORK=$(mktemp -d "${TMPDIR:-/tmp}/lessrebuff-deploy-tests.XXXXXX")
trap 'rm -rf "$WORK"' EXIT

command -v dotnet >/dev/null || { echo "dotnet wasn't found; install the .NET 10 SDK." >&2; exit 2; }

# A fresh area for a case: copies of the project file and the mod folder, laid out as here, and a Mods folder that
# holds another mod, a folder of other files and a loose file. Sets area, mods and copy, the default deploy folder.
setup() {
  area="$WORK/$1"
  mods="$area/Mods"
  copy="$mods/LessRebuff-Configurable"
  mkdir -p "$area/repo/Source/LessRebuff" "$mods/Other/About"
  cp "$ROOT/Source/LessRebuff/LessRebuff.csproj" "$area/repo/Source/LessRebuff/"
  cp -R "$ROOT/Less Rebuff" "$area/repo/"
  # The deploy leaves .DS_Store out, so the mod folder always has one here, as a clean clone has none.
  echo finder >"$area/repo/Less Rebuff/.DS_Store"
  rm -f "$area/repo/Less Rebuff/About/PublishedFileId.txt"
  printf '<ModMetaData>\n  <packageId>someone.othermod</packageId>\n</ModMetaData>\n' >"$mods/Other/About/About.xml"
  echo other >"$mods/Other/notes.txt"
  echo loose >"$mods/loose.txt"
  mkdir -p "$mods/Loose"
  echo mine >"$mods/Loose/file.txt"
  echo outside >"$area/outside.txt"
}

# Runs the deploy target alone, so nothing is compiled, with the given arguments, its output in $WORK/<case>.log. The
# install folder doesn't exist, so that a case without RimWorldModsDir can't reach the real Mods folder.
deploy() {
  dotnet msbuild "$area/repo/Source/LessRebuff" -nologo -nodeReuse:false -verbosity:minimal -t:DeployToRimWorld \
    -p:Configuration=Release -p:DeployToRimWorld=true -p:RimWorldInstallDir="$area/no-rimworld/" "$@" \
    >>"$area.log" 2>&1
}

# Every path in the area and each file's checksum, but for the copied project's own folder (where MSBuild may write)
# and the path given, relative to the area, such as ./Mods/LessRebuff-Configurable.
snapshot() {
  local except=${1:-./repo/Source}
  (
    cd "$area"
    find . \( -path ./repo/Source -o -path "$except" \) -prune -o -print | LC_ALL=C sort
    find . \( -path ./repo/Source -o -path "$except" \) -prune -o -type f -exec shasum {} + | LC_ALL=C sort
  )
}

# Whether the folder given holds exactly the mod's files, with the same contents, and no .DS_Store.
is_mirror() {
  diff -r -x .DS_Store "$area/repo/Less Rebuff" "$1" >/dev/null && [ -z "$(find "$1" -name .DS_Store)" ]
}

problems=()
cases=0
failed=0

finish() {
  cases=$((cases + 1))
  if [ ${#problems[@]} -eq 0 ]; then
    echo "PASSED $1"
  else
    failed=$((failed + 1))
    local reasons
    reasons=$(printf '%s; ' "${problems[@]}")
    echo "FAILED $1: ${reasons%; }"
    sed 's/^/    /' "$area.log"
  fi
  problems=()
}

# A deploy that should stop with an error containing the text given, having changed nothing anywhere in the area. Give
# its paths relative to the copied project's folder, as $area changes only once the case has started: ../../.. is the
# area, ../../../Mods its Mods folder, ../.. the copied repository and ../../Less Rebuff the copied mod folder.
refused() {
  local name=$1 expected=$2
  shift 2
  setup "$name"
  local before
  before=$(snapshot)
  if deploy "$@"; then
    problems+=("the deploy went ahead")
  fi
  grep -qF -- "$expected" "$area.log" || problems+=("its error doesn't say \"$expected\"")
  [ "$(snapshot)" = "$before" ] || problems+=("files changed")
  finish "$name"
}

# The default folder: a new copy of exactly the mod's files, and nothing else in the area changed.
setup new-copy
before=$(snapshot ./Mods/LessRebuff-Configurable)
deploy -p:RimWorldModsDir="$mods" || problems+=("the deploy failed")
is_mirror "$copy" || problems+=("the copy isn't exactly the mod's files")
[ "$(snapshot ./Mods/LessRebuff-Configurable)" = "$before" ] || problems+=("files outside the copy changed")
finish new-copy

# Another folder name, with spaces and parentheses, and a Mods folder given relative to the project's folder. A second
# deploy deletes what was added to the copy and restores what was changed.
setup update-copy
copy="$mods/Less Rebuff (Configurable)"
deploy -p:RimWorldModsDir=../../../Mods "-p:RimWorldModFolderName=Less Rebuff (Configurable)" ||
  problems+=("the first deploy failed")
if [ -d "$copy" ]; then
  echo stale >"$copy/stale.txt"
  echo stale >"$copy/1.7/Defs/Old.xml"
  echo finder >"$copy/.DS_Store"
  echo '<!-- changed -->' >>"$copy/About/About.xml"
  before=$(snapshot "./Mods/Less Rebuff (Configurable)")
  deploy -p:RimWorldModsDir=../../../Mods "-p:RimWorldModFolderName=Less Rebuff (Configurable)" ||
    problems+=("the second deploy failed")
  is_mirror "$copy" || problems+=("the copy isn't exactly the mod's files")
  [ "$(snapshot "./Mods/Less Rebuff (Configurable)")" = "$before" ] || problems+=("files outside the copy changed")
else
  problems+=("no copy was made")
fi
finish update-copy

# An existing folder that is empty but for .DS_Store is taken, and its .DS_Store deleted.
setup empty-folder
mkdir -p "$copy"
echo finder >"$copy/.DS_Store"
deploy -p:RimWorldModsDir="$mods" || problems+=("the deploy failed")
is_mirror "$copy" || problems+=("the copy isn't exactly the mod's files")
finish empty-folder

# The Workshop ID RimWorld writes into the copy after an upload is copied back into the mod folder.
setup workshop-id
deploy -p:RimWorldModsDir="$mods" || problems+=("the first deploy failed")
mkdir -p "$copy/About"
echo 1234567890 >"$copy/About/PublishedFileId.txt"
deploy -p:RimWorldModsDir="$mods" || problems+=("the second deploy failed")
[ "$(cat "$area/repo/Less Rebuff/About/PublishedFileId.txt" 2>/dev/null)" = 1234567890 ] ||
  problems+=("the ID wasn't copied back")
grep -qF "Copied About/PublishedFileId.txt back" "$area.log" || problems+=("no warning said so")
is_mirror "$copy" || problems+=("the copy isn't exactly the mod's files")
finish workshop-id

# Folder names that would put the copy somewhere other than its own folder directly in Mods.
not_a_name="isn't a single folder name"
refused name-empty "$not_a_name" -p:RimWorldModsDir=../../../Mods -p:RimWorldModFolderName=
refused name-dot "$not_a_name" -p:RimWorldModsDir=../../../Mods -p:RimWorldModFolderName=.
refused name-dot-dot "$not_a_name" -p:RimWorldModsDir=../../../Mods -p:RimWorldModFolderName=..
refused name-up "$not_a_name" -p:RimWorldModsDir=../../../Mods -p:RimWorldModFolderName=../Outside
refused name-subfolder "$not_a_name" -p:RimWorldModsDir=../../../Mods -p:RimWorldModFolderName=Other/Sub
refused name-absolute "$not_a_name" -p:RimWorldModsDir=../../../Mods -p:RimWorldModFolderName=/tmp
refused name-trailing-dot "$not_a_name" -p:RimWorldModsDir=../../../Mods -p:RimWorldModFolderName=Copy.

# Folders that aren't the mod's own: another mod's, one of other files, and folders overlapping the mod folder.
not_ours="isn't a copy of this mod"
refused other-mod "$not_ours" -p:RimWorldModsDir=../../../Mods -p:RimWorldModFolderName=Other
refused other-files "$not_ours" -p:RimWorldModsDir=../../../Mods -p:RimWorldModFolderName=Loose
overlaps="overlaps the mod folder"
refused mod-folder-itself "$overlaps" -p:RimWorldModsDir=../.. "-p:RimWorldModFolderName=Less Rebuff"
refused inside-mod-folder "$overlaps" "-p:RimWorldModsDir=../../Less Rebuff" -p:RimWorldModFolderName=Copy
refused around-mod-folder "$overlaps" -p:RimWorldModsDir=../../.. -p:RimWorldModFolderName=repo

echo
if [ "$failed" -eq 0 ]; then
  echo "All $cases cases passed."
else
  echo "$failed of $cases cases FAILED."
  exit 1
fi
