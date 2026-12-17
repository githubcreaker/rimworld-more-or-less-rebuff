#!/usr/bin/env bash
# Tests the build's DeployToRimWorld option, which mirrors the mod into a folder in RimWorld's Mods folder and deletes
# anything else in that folder. It checks that a deploy copies exactly the mod's files and leaves the rest of Mods alone,
# and that it stops, having changed nothing, when the folder isn't the mod's own, is a link or holds one, or reaches
# the mod folder through a link in a parent folder, or when the build writes the DLL elsewhere. Each case runs only the deploy target, on a copy of the project file
# and the mod folder, into a throwaway Mods folder. So it touches neither this repository nor the game, needs only the
# .NET 10 SDK, and takes under a minute. It prints PASSED or FAILED for each case, with the
# build's output for a failure, and exits 1 if any failed.
#   Tests/Deploy/run.sh
set -euo pipefail

ROOT=$(cd "$(dirname "$0")/../.." && pwd)
WORK=$(mktemp -d "${TMPDIR:-/tmp}/moreorlessrebuff-deploy-tests.XXXXXX")
trap 'rm -rf "$WORK"' EXIT

command -v dotnet >/dev/null || { echo "dotnet wasn't found; install the .NET 10 SDK." >&2; exit 2; }

# A fresh area for a case: copies of the project file and the mod folder, laid out as here, and a Mods folder that
# holds another mod, a folder of other files and a loose file. Sets area, mods and copy, the default deploy folder.
setup() {
  area="$WORK/$1"
  mods="$area/Mods"
  copy="$mods/MoreOrLessRebuff"
  mkdir -p "$area/repo/Source/MoreOrLessRebuff" "$mods/Other/About"
  cp "$ROOT/Source/MoreOrLessRebuff/MoreOrLessRebuff.csproj" "$area/repo/Source/MoreOrLessRebuff/"
  cp -R "$ROOT/More or Less Rebuff" "$area/repo/"
  # The deploy leaves .DS_Store out, so the mod folder always has one here, as a clean clone has none.
  echo finder >"$area/repo/More or Less Rebuff/.DS_Store"
  rm -f "$area/repo/More or Less Rebuff/About/PublishedFileId.txt"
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
  dotnet msbuild "$area/repo/Source/MoreOrLessRebuff" -nologo -nodeReuse:false -verbosity:minimal -t:DeployToRimWorld \
    -p:Configuration=Release -p:DeployToRimWorld=true -p:RimWorldInstallDir="$area/no-rimworld/" "$@" \
    >>"$area.log" 2>&1
}

# Every path in the area and each file's checksum, but for the copied project's own folder (where MSBuild may write)
# and the path given, relative to the area, such as ./Mods/MoreOrLessRebuff.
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
  diff -r -x .DS_Store "$area/repo/More or Less Rebuff" "$1" >/dev/null && [ -z "$(find "$1" -name .DS_Store)" ]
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
# area, ../../../Mods its Mods folder, ../.. the copied repository and ../../More or Less Rebuff the copied mod folder.
refused() {
  refused_after : "$@"
}

# As refused, but runs the command given first, once the case's area is set up, to prepare it.
refused_after() {
  local prepare=$1 name=$2 expected=$3
  shift 3
  setup "$name"
  "$prepare" || problems+=("the case couldn't be prepared")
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
before=$(snapshot ./Mods/MoreOrLessRebuff)
deploy -p:RimWorldModsDir="$mods" || problems+=("the deploy failed")
is_mirror "$copy" || problems+=("the copy isn't exactly the mod's files")
[ "$(snapshot ./Mods/MoreOrLessRebuff)" = "$before" ] || problems+=("files outside the copy changed")
finish new-copy

# The default Mods folder, with no RimWorldModsDir: found from the install folder, as RimWorld.app/Mods on macOS, where
# RimWorld 1.7.5031 and later look for local mods, and as Mods elsewhere. On macOS a Mods folder beside RimWorld.app,
# which the game no longer reads, is left alone.
setup default-mods-folder
install="$area/install"
if [ "$(uname)" = Darwin ]; then
  default_mods="$install/RimWorld.app/Mods"
  mkdir -p "$install/Mods"
else
  default_mods="$install/Mods"
fi
mkdir -p "$default_mods"
before=$(snapshot "./${default_mods#"$area"/}/MoreOrLessRebuff")
dotnet msbuild "$area/repo/Source/MoreOrLessRebuff" -nologo -nodeReuse:false -verbosity:minimal -t:DeployToRimWorld \
  -p:Configuration=Release -p:DeployToRimWorld=true -p:RimWorldInstallDir="$install/" >>"$area.log" 2>&1 ||
  problems+=("the deploy failed")
is_mirror "$default_mods/MoreOrLessRebuff" || problems+=("no copy of exactly the mod's files in ${default_mods#"$area"/}")
[ "$(snapshot "./${default_mods#"$area"/}/MoreOrLessRebuff")" = "$before" ] || problems+=("files outside the copy changed")
finish default-mods-folder

# Another folder name, with spaces and parentheses, and a Mods folder given relative to the project's folder. A second
# deploy deletes what was added to the copy and restores what was changed.
setup update-copy
copy="$mods/More or Less Rebuff (Copy)"
deploy -p:RimWorldModsDir=../../../Mods "-p:RimWorldModFolderName=More or Less Rebuff (Copy)" ||
  problems+=("the first deploy failed")
if [ -d "$copy" ]; then
  echo stale >"$copy/stale.txt"
  echo stale >"$copy/1.7/Defs/Old.xml"
  echo finder >"$copy/.DS_Store"
  echo '<!-- changed -->' >>"$copy/About/About.xml"
  before=$(snapshot "./Mods/More or Less Rebuff (Copy)")
  deploy -p:RimWorldModsDir=../../../Mods "-p:RimWorldModFolderName=More or Less Rebuff (Copy)" ||
    problems+=("the second deploy failed")
  is_mirror "$copy" || problems+=("the copy isn't exactly the mod's files")
  [ "$(snapshot "./Mods/More or Less Rebuff (Copy)")" = "$before" ] || problems+=("files outside the copy changed")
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
[ "$(cat "$area/repo/More or Less Rebuff/About/PublishedFileId.txt" 2>/dev/null)" = 1234567890 ] ||
  problems+=("the ID wasn't copied back")
grep -qF "Copied About/PublishedFileId.txt back" "$area.log" || problems+=("no warning said so")
is_mirror "$copy" || problems+=("the copy isn't exactly the mod's files")
finish workshop-id

# A deploy copies every file, even one whose size and time are the same as the mod folder's, as a DLL of other bytes
# can be.
setup same-size-and-time
deploy -p:RimWorldModsDir="$mods" || problems+=("the first deploy failed")
dll="1.7/Assemblies/MoreOrLessRebuff.dll"
if [ -f "$copy/$dll" ]; then
  head -c "$(wc -c <"$area/repo/More or Less Rebuff/$dll")" /dev/zero >"$copy/$dll"
  touch -r "$area/repo/More or Less Rebuff/$dll" "$copy/$dll"
  deploy -p:RimWorldModsDir="$mods" || problems+=("the second deploy failed")
  is_mirror "$copy" || problems+=("the copy's DLL wasn't replaced")
else
  problems+=("no copy was made")
fi
finish same-size-and-time

# A Mods folder reached through a link, as when the game's folder is a link to another drive: the copy goes through it.
setup mods-through-link
ln -s Mods "$area/ModsLink"
deploy -p:RimWorldModsDir="$area/ModsLink" || problems+=("the deploy failed")
is_mirror "$copy" || problems+=("the copy isn't exactly the mod's files")
finish mods-through-link

# The other way round: a Mods folder through a link up from a link, Up, which links to Down/.., with Down a link to
# Mods/Loose, so Up is Mods. Read as text, Down/.. would be the folder that holds the repository, so a copy named after
# the repository would seem to overlap it.
setup mods-up-from-link
ln -s Mods/Loose "$area/Down"
ln -s Down/.. "$area/Up"
copy="$mods/repo"
deploy -p:RimWorldModsDir="$area/Up" -p:RimWorldModFolderName=repo || problems+=("the deploy failed")
is_mirror "$copy" || problems+=("the copy isn't exactly the mod's files")
finish mods-up-from-link

# An output folder given on the command line (dotnet build -o sets OutputPath) sends the new DLL elsewhere, and the
# deploy would copy the mod folder's, which may be older. Naming the mod folder's own Assemblies folder, exactly, still
# deploys.
elsewhere="not to the mod folder's"
refused output-path-elsewhere "$elsewhere" -p:RimWorldModsDir=../../../Mods -p:OutputPath=../../../Elsewhere/
refused out-dir-elsewhere "$elsewhere" -p:RimWorldModsDir=../../../Mods -p:OutDir=../../../Elsewhere/
# Another assembly name writes a DLL of that name beside the mod's, and the deploy would copy both. An output folder
# whose name differs only in case is another folder on a case-sensitive drive.
refused assembly-name "$elsewhere" -p:RimWorldModsDir=../../../Mods -p:AssemblyName=Alternate
refused output-path-other-case "$elsewhere" -p:RimWorldModsDir=../../../Mods "-p:OutputPath=../../More or Less Rebuff/1.7/assemblies/"
setup output-path-mod-folder
deploy -p:RimWorldModsDir="$mods" "-p:OutputPath=../../More or Less Rebuff/1.7/Assemblies/" || problems+=("the deploy failed")
is_mirror "$copy" || problems+=("the copy isn't exactly the mod's files")
finish output-path-mod-folder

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
refused mod-folder-itself "$overlaps" -p:RimWorldModsDir=../.. "-p:RimWorldModFolderName=More or Less Rebuff"
refused inside-mod-folder "$overlaps" "-p:RimWorldModsDir=../../More or Less Rebuff" -p:RimWorldModFolderName=Copy
refused around-mod-folder "$overlaps" -p:RimWorldModsDir=../../.. -p:RimWorldModFolderName=repo

# Links, through which the copy and the mirror would reach files elsewhere: in a copy that an earlier deploy made, to
# another mod's folder, to a file of it and to nothing; and the copy's folder itself a link to the mod folder, to another
# mod and to nothing, or a file. Each prepares the area that refused_after just set up, so it may use its paths.
# shellcheck disable=SC2329
first_deploy() { deploy -p:RimWorldModsDir="$mods" || problems+=("the first deploy failed"); }
# shellcheck disable=SC2329
link_folder_inside() { first_deploy && ln -s ../Other "$copy/LinkedFiles"; }
# shellcheck disable=SC2329
link_file_inside() { first_deploy && ln -s ../../Other/notes.txt "$copy/About/notes.txt"; }
# shellcheck disable=SC2329
link_nowhere_inside() { first_deploy && ln -s ../Nowhere "$copy/1.7/Gone"; }
# shellcheck disable=SC2329
copy_links_to_mod_folder() { ln -s "../repo/More or Less Rebuff" "$copy"; }
# shellcheck disable=SC2329
copy_links_to_other() { ln -s Other "$copy"; }
# shellcheck disable=SC2329
copy_links_nowhere() { ln -s Nowhere "$copy"; }
# shellcheck disable=SC2329
copy_is_file() { echo file >"$copy"; }
links="holds links"
refused_after link_folder_inside link-to-folder-inside "$links" -p:RimWorldModsDir=../../../Mods
refused_after link_file_inside link-to-file-inside "$links" -p:RimWorldModsDir=../../../Mods
refused_after link_nowhere_inside link-to-nothing-inside "$links" -p:RimWorldModsDir=../../../Mods
not_a_folder="is a link or a file, not a folder"
refused_after copy_links_to_mod_folder copy-links-to-mod-folder "$not_a_folder" -p:RimWorldModsDir=../../../Mods
refused_after copy_links_to_other copy-links-to-other-mod "$not_a_folder" -p:RimWorldModsDir=../../../Mods
refused_after copy_links_nowhere copy-links-to-nothing "$not_a_folder" -p:RimWorldModsDir=../../../Mods
refused_after copy_is_file copy-is-a-file "$not_a_folder" -p:RimWorldModsDir=../../../Mods

# Paths that reach the mod folder through a link in a parent folder, which only following the links shows: a Mods
# folder that links to the repository, with the mod folder's name; one that links into the mod folder; one that links
# to the folder holding the repository, with the repository's name; and one that links there through another link.
# shellcheck disable=SC2329
link_to_repository() { ln -s repo "$area/RepoLink"; }
# shellcheck disable=SC2329
link_into_mod_folder() { ln -s "repo/More or Less Rebuff" "$area/ModLink"; }
# shellcheck disable=SC2329
link_around_repository() { ln -s . "$area/AreaLink"; }
# shellcheck disable=SC2329
link_through_link() { ln -s repo "$area/RepoLink" && ln -s "$area/RepoLink" "$area/Chain"; }
# One that links up from a link: Via/.. is the parent of Via's target, repo/Source, so the repository.
# shellcheck disable=SC2329
link_up_from_link() { ln -s repo/Source "$area/Via" && ln -s Via/.. "$area/Up"; }
refused_after link_to_repository parent-links-to-repository "$overlaps" -p:RimWorldModsDir=../../../RepoLink \
  "-p:RimWorldModFolderName=More or Less Rebuff"
refused_after link_into_mod_folder parent-links-into-mod-folder "$overlaps" -p:RimWorldModsDir=../../../ModLink \
  -p:RimWorldModFolderName=Copy
refused_after link_around_repository parent-links-around-mod-folder "$overlaps" -p:RimWorldModsDir=../../../AreaLink \
  -p:RimWorldModFolderName=repo
refused_after link_through_link parent-links-through-link "$overlaps" -p:RimWorldModsDir=../../../Chain \
  "-p:RimWorldModFolderName=More or Less Rebuff"
refused_after link_up_from_link parent-links-up-from-link "$overlaps" -p:RimWorldModsDir=../../../Up \
  "-p:RimWorldModFolderName=More or Less Rebuff"

echo
if [ "$failed" -eq 0 ]; then
  echo "All $cases cases passed."
else
  echo "$failed of $cases cases FAILED."
  exit 1
fi
