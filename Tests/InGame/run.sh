#!/usr/bin/env bash
# Runs More or Less Rebuff's in-game tests: builds the mod and the test harness, installs them, the test add-on and the
# test remover in RimWorld's Mods folder, starts RimWorld once per scenario in each expansion configuration and reports
# each check. macOS only. See Tests/InGame/README.md.
#   Tests/InGame/run.sh [--window | --headless] [--config NAME ...] [--with-mod DIR ...] [--work DIR] [--record-mods]
#   Tests/InGame/run.sh --package DIR --inventory FILE [--work DIR] [--config NAME ...] [--with-mod DIR ...]
#   Tests/InGame/run.sh --check-mods [--with-mod DIR ...]
set -euo pipefail

ROOT=$(cd "$(dirname "$0")/../.." && pwd)
RIMWORLD_DIR=${RIMWORLD_DIR:-"$HOME/Library/Application Support/Steam/steamapps/common/RimWorld"}
WORKSHOP_DIR=${WORKSHOP_DIR:-"$HOME/Library/Application Support/Steam/steamapps/workshop/content/294100"}
LOG_DIR=${LOG_DIR:-"$HOME/Library/Application Support/Ludeon Studios/RimWorld by Ludeon Studios/Logs"}
# The versions of the game and the mods last tested, which --record-mods writes; see "The versions of the game and the
# mods" below.
TESTED_MODS=${MLR_TESTED_MODS:-"$ROOT/Tests/InGame/tested-mods.tsv"}
WORK=${MLR_TEST_DIR:-"${TMPDIR:-/tmp}/moreorlessrebuff-ingame-tests"}
TIMEOUT=${MLR_TEST_TIMEOUT:-300}
# How long a launch may take to start the harness, which logs its start line as the game creates the mods, before it is
# stopped as one that never will.
START_TIMEOUT=${MLR_TEST_START_TIMEOUT:-120}
# Absolute: the build would read a relative path from each project's folder, and the game may not run in this one.
case "$RIMWORLD_DIR" in /*) ;; *) RIMWORLD_DIR="$PWD/$RIMWORLD_DIR" ;; esac
case "$WORKSHOP_DIR" in /*) ;; *) WORKSHOP_DIR="$PWD/$WORKSHOP_DIR" ;; esac
case "$LOG_DIR" in /*) ;; *) LOG_DIR="$PWD/$LOG_DIR" ;; esac
case "$TESTED_MODS" in /*) ;; *) TESTED_MODS="$PWD/$TESTED_MODS" ;; esac
# Tidied, with no trailing slash, as tab completion leaves, and no ./ or ../: Steam's records are found from these two
# folders' names (see GAME_ACF below), and a Workshop item from its folder's place in WORKSHOP_DIR. cd and pwd tidy one
# that exists and keep its links; one that doesn't loses only its trailing slashes.
tidy_dir() {
  local d
  (cd "$1" 2>/dev/null && pwd) || {
    d=${1%"${1##*[!/]}"}
    printf '%s' "${d:-/}"
  }
}
RIMWORLD_DIR=$(tidy_dir "$RIMWORLD_DIR")
WORKSHOP_DIR=$(tidy_dir "$WORKSHOP_DIR")

# From 1.7.5031 the game on macOS keeps its Data folder and the local Mods folder inside RimWorld.app, as 1.6 did, and
# reads no Mods folder beside it. The game's executable, and the DLLs the mod and the harness are built against, which
# must be that game's, are in RimWorld.app/Contents/MacOS.
APP="$RIMWORLD_DIR/RimWorld.app"
MANAGED_DIR="$APP/Contents/MacOS"
GAME="$MANAGED_DIR/RimWorld"
DATA="$APP/Data"
MODS="$APP/Mods"
MOD_COPY="$MODS/MLRTest_MoreOrLessRebuff"
HARNESS_COPY="$MODS/MLRTest_Harness"
ADDON_COPY="$MODS/MLRTest_AddOn"
REMOVER_COPY="$MODS/MLRTest_Remover"
COPIES=("$MOD_COPY" "$HARNESS_COPY" "$ADDON_COPY" "$REMOVER_COPY")
# The mod's DLL, in its folder.
MOD_DLL="1.7/Assemblies/MoreOrLessRebuff.dll"

# The official expansions, by their folder in the game's Data folder; their package IDs are ludeon.rimworld.<name in
# lower case>.
DLCS="Royalty Ideology Biotech Anomaly Odyssey"
# The configurations: no expansion, and every one.
ALL_CONFIGS="core all"
# reload, language and german check the settings file that main leaves, so main runs first. The add-on scenarios
# follow from it too, each from the one before: with the test add-on, without it, with it again, then with it and a
# change of language. The add-on is loaded before More or Less Rebuff in those, and the addon-last ones run them again
# with it loaded after, as a mod loaded either way must work. remove runs with the test remover, whose patch takes one
# of the mod's own events out, and restore without it again. save saves a colony, which load loads after a restart.
SCENARIOS=(main reload language german addon addon-off addon-on addon-language addon-last addon-last-off addon-last-on
  addon-last-language remove restore save load)

# The scenario whose settings file a scenario starts with, as above, and for load whose colony; none for main and save,
# which start with no settings file.
builds_on() {
  case "$1" in
    reload | language | german | addon | addon-last) echo main ;;
    addon-off) echo addon ;;
    addon-on) echo addon-off ;;
    addon-language) echo addon-on ;;
    addon-last-off) echo addon-last ;;
    addon-last-on) echo addon-last-off ;;
    addon-last-language) echo addon-last-on ;;
    remove) echo main ;;
    restore) echo remove ;;
    load) echo save ;;
  esac
}

die() {
  echo "run.sh: $*" >&2
  exit 2
}

lower() { printf '%s' "$1" | tr '[:upper:]' '[:lower:]'; }

# Whether nothing is at a path, not even a symbolic link that points nowhere, which -e alone misses.
absent() { [ ! -e "$1" ] && [ ! -L "$1" ]; }

# Whether a folder the run deletes is the tests' own, or isn't there: the second argument is its mark.
ours() { absent "$1" || [ -f "$2" ]; }

# A file's path with every link followed and no "//", "." or "..", so that two ways of writing it compare as one; the
# path as given if there's no such file.
canonical() { realpath "$1" 2>/dev/null || printf '%s' "$1"; }

# The inventory of the files in folder $1, as Tests/Release/release.py writes one: a line for each file, in path order,
# with its SHA-256, its size in bytes and its path in the folder. Fails on anything there but files and folders, such
# as a link.
inventory() {
  local f
  [ -d "$1" ] && [ -z "$(cd "$1" && find . ! -type f ! -type d -print)" ] || return 1
  (cd "$1" && find . -type f | LC_ALL=C sort | while IFS= read -r f; do
    f=${f#./}
    printf '%s %s %s\n' "$(shasum -a 256 <"$f" | cut -d ' ' -f 1)" "$(stat -f %z "$f")" "$f"
  done)
}

# Whether folder $1 holds the files the inventory lists, and only those; if not, says how it differs.
matches_inventory() {
  local found
  found=$(inventory "$1") || { echo "$1 holds something other than files and folders, such as a link"; return 1; }
  [ "$found" = "$(cat "$inventory_file")" ] && return 0
  diff <(printf '%s\n' "$found") "$inventory_file" | sed -n 's/^</  found:   /p; s/^>/  listed:  /p'
  return 1
}

usage() {
  cat <<EOF
usage: Tests/InGame/run.sh [--window | --headless] [--config NAME ...] [--with-mod DIR ...] [--work DIR] [--record-mods]
       Tests/InGame/run.sh --package DIR --inventory FILE [--work DIR] [--config NAME ...] [--with-mod DIR ...]
       Tests/InGame/run.sh --check-mods [--with-mod DIR ...]
  By default the game draws offscreen, with no window, so it never comes to the front or takes the keyboard or mouse.
  --window        show the game in a window, to watch it; the window comes to the front at each launch
  --headless      start the game with nothing drawn: the checks that need it to draw are skipped, and no screenshot
                  is taken
  --config NAME   run only this configuration; give it again for more. NAME is core (no expansion) or all (every
                  one). By default both run, core first.
  --with-mod DIR  also load the mod in folder DIR, such as a Workshop item, in every scenario; give it again for more.
                  It is copied into Mods for the run and loads before More or Less Rebuff and the test add-on
  --package DIR   test the mod in DIR, a release's download as Tests/Release/release.py extracts it, instead of this
                  checkout's More or Less Rebuff folder. The harness is still built here, and the DLL that builds must
                  be the one in DIR. With --inventory FILE, the inventory release.py wrote for it: the files in DIR,
                  and in the copy the game loads, before each launch and after the last, must be those it lists
  --work DIR      keep the run's work folder, with its results, in DIR instead of MLR_TEST_DIR or the default
  --record-mods   once the run has passed, record the game and the Workshop mods it loaded in
                  Tests/InGame/tested-mods.tsv, as the versions last tested
  --check-mods    only list the game and the mods against the versions last tested, and change nothing: the
                  --with-mod mods, or without any, every mod tested-mods.tsv lists. Exits with 0 when each is the
                  version last tested, else 1

Before anything else, a run lists the game and the --with-mod mods, as installed now, against the versions last
tested, which tested-mods.tsv lists: Steam updates them whenever a new version comes out. One that differs is a
warning, named again in the summary, and the run goes on. The list is kept as mods.tsv in the results.
EOF
}

display=
configs=()
package=
inventory_file=
extra_dirs=()
check_mods=
record_mods=
while [ $# -gt 0 ]; do
  case "$1" in
    --window | --headless)
      [ -z "$display" ] || [ "$display" = "${1#--}" ] || { usage >&2; die "give only one of --window and --headless"; }
      display=${1#--}
      ;;
    --config)
      case " $ALL_CONFIGS " in *" ${2:-} "*) ;; *) usage >&2; die "--config needs one of: $ALL_CONFIGS" ;; esac
      case " ${configs[*]-} " in *" $2 "*) die "--config $2 is given twice" ;; esac
      configs+=("$2")
      shift
      ;;
    --with-mod)
      [ -f "${2:-}/About/About.xml" ] || { usage >&2; die "--with-mod needs a mod's folder, with About/About.xml in it"; }
      extra_dirs+=("$(cd "$2" && pwd)")
      shift
      ;;
    --package | --inventory)
      [ -n "${2:-}" ] || { usage >&2; die "$1 needs a path"; }
      if [ "$1" = --package ]; then
        [ -f "$2/About/About.xml" ] || die "--package needs a mod's folder, with About/About.xml in it"
        package=$(cd "$2" && pwd)
      else
        [ -f "$2" ] || die "--inventory: there's no file $2"
        inventory_file="$(cd "$(dirname "$2")" && pwd)/$(basename "$2")"
      fi
      shift
      ;;
    --work)
      [ -n "${2:-}" ] || { usage >&2; die "--work needs a folder"; }
      WORK=$2
      shift
      ;;
    --check-mods) check_mods=1 ;;
    --record-mods) record_mods=1 ;;
    -h | --help)
      usage
      exit 0
      ;;
    *) usage >&2; die "unknown option $1" ;;
  esac
  shift
done
[ -z "$check_mods" ] || [ -z "$record_mods" ] ||
  { usage >&2; die "--check-mods only lists the mods, and --record-mods records a run's: give only one"; }
case "$WORK" in /*) ;; *) WORK="$PWD/$WORK" ;; esac
BACKUP="$WORK/log-backup"
PARKED="$WORK/parked-mods"
RESULTS="$WORK/results"
SAVEDATA="$WORK/savedata"
# The settings file each scenario left, which those that build on it start from.
SNAPSHOTS="$WORK/settings-left"
# Mark the save-data folder and the settings files' folder as the tests' own: a run deletes and remakes both for each
# configuration, and won't delete either without its mark, as a folder MLR_TEST_DIR or --work names could already hold
# one in use.
SAVEDATA_MARK="$SAVEDATA/.mlrtest-savedata"
SNAPSHOTS_MARK="$SNAPSHOTS/.mlrtest-settings-left"

if [ -n "$package$inventory_file" ]; then
  [ -n "$package" ] && [ -n "$inventory_file" ] || die "--package and --inventory go together"
  # The copy the game loads must be this folder's files, and only those: checked here, and before each launch.
  matches_inventory "$package" >&2 || die "$package isn't the package its inventory, $inventory_file, lists"
fi
if [ ${#configs[@]} -eq 0 ]; then
  read -r -a configs <<<"$ALL_CONFIGS"
fi

# How the game shows itself. By default it draws offscreen, through the engine's own offscreen window system, which
# WAYLITH_BACKEND picks. It runs and draws as it would in a window, so every check runs and the screenshots are taken,
# but with no window on the screen it never comes to the front or takes the keyboard or mouse from someone at the Mac.
# --window shows it in a window instead, which comes to the front at each launch. --headless starts it with no window
# and no drawing (-Headless): it draws no UI then, so the settings window checks are skipped.
display=${display:-offscreen}
# The game's environment. -u: a WAYLITH_BACKEND of the caller's would override the window system that --window and
# --headless ask for. WAYLITH_FATAL_ERROR_DIALOG=0: an engine error that ends the game prints its message instead of
# waiting in a dialog, which would also come to the front, until someone closes it.
game_env=(-u WAYLITH_BACKEND WAYLITH_FATAL_ERROR_DIALOG=0)
window_arg=()
case "$display" in
  offscreen) game_env+=(WAYLITH_BACKEND=offscreen) ;;
  headless) window_arg=(-Headless) ;;
esac

# The mods given with --with-mod: each one's packageId, read from its About.xml, and the copy it gets in Mods. Any other
# copy in Mods with the same packageId is moved aside for the run, as for More or Less Rebuff below.
extra_ids=()
park_ids=" githubcreaker.moreorlessrebuff "
for i in ${extra_dirs[@]+"${!extra_dirs[@]}"}; do
  id=$(xmllint --xpath 'string(/ModMetaData/packageId)' "${extra_dirs[$i]}/About/About.xml" 2>/dev/null) ||
    die "couldn't read the packageId in ${extra_dirs[$i]}/About/About.xml"
  id=$(printf '%s' "$id" | tr -d '[:space:]')
  case "$(lower "$id")" in
    "" | *[!a-z0-9._]*) die "${extra_dirs[$i]}/About/About.xml has no packageId the game would take: \"$id\"" ;;
    githubcreaker.moreorlessrebuff | mlrtest.*) die "--with-mod ${extra_dirs[$i]}: the tests already load $id" ;;
    # The game and its expansions, which --config picks: a copy in Mods would load one in core too.
    ludeon.*) die "--with-mod ${extra_dirs[$i]}: $id is part of the game, whose expansions --config picks" ;;
  esac
  case " $(lower "${extra_ids[*]-}") " in *" $(lower "$id") "*) die "--with-mod: $id is given twice" ;; esac
  extra_ids+=("$id")
  park_ids="$park_ids$(lower "$id") "
  COPIES+=("$MODS/MLRTest_Extra$((i + 1))")
done

# The versions of the game and the mods a run loads, against the versions last tested. Steam updates the game and each
# Workshop item whenever a new version comes out, and a run that passes doesn't say which versions it tested. A line of
# the list has the fields of MODS_HEADER, separated by tabs:
# - the package ID, ludeon.rimworld for the game;
# - where it is from: "steam 294100" for the game, "workshop <item ID>" for a folder directly in the Workshop folder, or
#   "folder <path>" for any other, which is listed but never compared or recorded;
# - its version: the first line of the game's Version.txt, or the mod's modVersion, which many mods don't give;
# - in UTC, when Steam installed the game's build, or when the item's version was published on Steam;
# - Steam's ID for that version: the game's build ID, or the item's content manifest ID;
# - the SHA-256 of the game's Assembly-CSharp.dll, or of the mod's files (folder_sum).
# A mod that isn't installed has only the first two. TESTED_MODS, committed, has the game's line first, then one for
# each mod last tested, in the order of their package IDs, whatever their case; mods are matched by package ID, whatever
# its case, too. --record-mods writes it after a run that passed.
MODS_HEADER=$'package_id\tsource\tversion\tupdated\tsteam_version\tsha256'
GAME_ID=ludeon.rimworld
TESTED_MODS_NAME=${TESTED_MODS#"$ROOT"/}
# Steam's records of the game's install and of the Workshop items it has downloaded, in the steamapps folder of a Steam
# library; none for a game or a Workshop folder elsewhere.
GAME_ACF=
WORKSHOP_ACF=
case "$RIMWORLD_DIR" in */common/RimWorld) GAME_ACF="${RIMWORLD_DIR%/common/RimWorld}/appmanifest_294100.acf" ;; esac
case "$WORKSHOP_DIR" in */content/294100) WORKSHOP_ACF="${WORKSHOP_DIR%/content/294100}/appworkshop_294100.acf" ;; esac
WORKSHOP_REAL=$(canonical "$WORKSHOP_DIR")

# The value of key $2 in Steam's record $1, a file of quoted keys and values in nested sections, with the sections it is
# in before it, all but the outermost, as WorkshopItemsInstalled/<item ID>/manifest; nothing when there is no such file
# or key.
steam_value() {
  [ -n "$1" ] && [ -f "$1" ] || return 0
  awk -v want="$2" '
    { line = $0; gsub(/^[ \t]+|[ \t\r]+$/, "", line) }
    line == "{" { section[++depth] = name; next }
    line == "}" { depth--; next }
    { n = split(line, part, "\"") }
    n == 3 { name = part[2]; next }
    n >= 5 {
      path = ""
      for (i = 2; i <= depth; i++) path = path section[i] "/"
      if (path part[2] == want) { print part[4]; exit }
    }' "$1"
}

# A time in seconds since 1970, as a date and time in UTC to the minute; nothing for anything else.
utc() {
  case "$1" in '' | *[!0-9]*) ;; *) date -u -r "$1" '+%Y-%m-%d %H:%M' ;; esac
}

# The SHA-256 of a list of the files in mod folder $1, each with its own SHA-256, in the order of their paths, computed
# as the in-game tests of this author's other mods compute it, so that the values compare. Symbolic links are followed,
# as in the copies in Mods, and the .DS_Store files the Finder adds and About/PublishedFileId.txt, which the copies leave
# out, don't count.
folder_sum() {
  (cd "$1" && find -L . -type f ! -name .DS_Store ! -path ./About/PublishedFileId.txt -print0 | LC_ALL=C sort -z \
    | xargs -0 shasum -a 256 | shasum -a 256 | cut -d ' ' -f 1)
}

# Reads line $1 of the list into the variables named after it, a field each. read alone would take two tabs in a row for
# one, and lose the empty field between them.
read_fields() {
  local line=$1
  shift
  IFS=$'\x1f' read -r "$@" <<<"${line//$'\t'/$'\x1f'}"
}

# The list's line for the game.
game_line() {
  local version='' sum=''
  [ ! -f "$APP/Version.txt" ] || version=$(head -n 1 "$APP/Version.txt" | tr -d '\r\t')
  [ ! -f "$MANAGED_DIR/Assembly-CSharp.dll" ] || sum=$(shasum -a 256 <"$MANAGED_DIR/Assembly-CSharp.dll" | cut -d ' ' -f 1)
  printf '%s\tsteam 294100\t%s\t%s\t%s\t%s\n' "$GAME_ID" "$version" "$(utc "$(steam_value "$GAME_ACF" LastUpdated)")" \
    "$(steam_value "$GAME_ACF" buildid)" "$sum"
}

# The list's line for mod $1 in folder $2, then a seventh field, "pending" when Steam knows of a newer version of the
# Workshop item than the one it has installed, which it downloads only while the game isn't running.
mod_line() {
  local id=$1 dir=$2 source="folder $2" item='' version='' updated='' steam='' sum='' real manifest latest pending=''
  if [ -d "$dir" ]; then
    real=$(canonical "$dir")
    case "$real" in
      "$WORKSHOP_REAL"/*/*) ;;
      "$WORKSHOP_REAL"/*) item=${real##*/} ;;
    esac
    version=$(xmllint --xpath 'string(/ModMetaData/modVersion)' "$dir/About/About.xml" 2>/dev/null | tr -d '\t\r\n') ||
      version=''
    sum=$(folder_sum "$dir") || die "couldn't read every file in $dir"
  else
    # A Workshop item that isn't installed, by the folder it would have.
    case "$dir" in
      "$WORKSHOP_DIR"/*/*) ;;
      "$WORKSHOP_DIR"/*) item=${dir##*/} ;;
    esac
  fi
  if [ -n "$item" ]; then
    source="workshop $item"
    if [ -n "$sum" ]; then
      manifest=$(steam_value "$WORKSHOP_ACF" "WorkshopItemsInstalled/$item/manifest")
      latest=$(steam_value "$WORKSHOP_ACF" "WorkshopItemDetails/$item/latest_manifest")
      updated=$(utc "$(steam_value "$WORKSHOP_ACF" "WorkshopItemsInstalled/$item/timeupdated")")
      steam=$manifest
      [ -z "$latest" ] || [ "$latest" = "$manifest" ] || pending=pending
    fi
  fi
  printf '%s\t%s\t%s\t%s\t%s\t%s\t%s\n' "$id" "$source" "$version" "$updated" "$steam" "$sum" "$pending"
}

# TESTED_MODS's line for package ID $1, whatever its case; nothing when it has none.
tested_line() {
  [ -f "$TESTED_MODS" ] || return 0
  awk -F '\t' -v id="$(lower "$1")" 'NR > 1 && tolower($1) == id { print; exit }' "$TESTED_MODS"
}

# How line $1 of the list compares with the mod's line in TESTED_MODS: "as tested", or what differs.
mod_status() {
  local id source version updated steam sum pending base status details='' when="published on Steam" game=''
  local was_version was_updated was_steam was_sum
  read_fields "$1" id source version updated steam sum pending
  if [ "$(lower "$id")" = "$GAME_ID" ]; then
    game=1
    when="installed by Steam"
  fi
  if [ -z "$sum" ]; then
    status="not installed"
  elif [ "${source%% *}" = folder ]; then
    echo "not compared, as it isn't from Steam"
    return 0
  else
    base=$(tested_line "$id")
    if [ -z "$base" ]; then
      status="new: not in $TESTED_MODS_NAME"
    else
      read_fields "$base" _ _ was_version was_updated was_steam was_sum
      if [ "$sum" = "$was_sum" ] && { [ -z "$game" ] || [ "$steam" = "$was_steam" ]; }; then
        status="as tested"
        [ "$steam" = "$was_steam" ] || status="as tested (Steam republished it with the same files)"
      else
        if [ -n "$game" ]; then
          [ "$steam" = "$was_steam" ] || details="$details; build ${was_steam:-unknown} when tested, ${steam:-unknown} now"
          [ "$sum" = "$was_sum" ] || details="$details; its Assembly-CSharp.dll differs"
        else
          details="; its files differ"
        fi
        [ "$version" = "$was_version" ] ||
          details="$details; version ${was_version:-none} when tested, ${version:-none} now"
        [ "$updated" = "$was_updated" ] ||
          details="$details; $when ${updated:-at an unknown time}, the tested one ${was_updated:-at an unknown time}"
        status="changed since tested: ${details#; }"
      fi
    fi
  fi
  [ "$pending" != pending ] || status="$status; Steam has a newer version it hasn't downloaded yet"
  echo "$status"
}

# Whether a status from mod_status calls for a warning: every one does but "as tested" and "not compared", unless Steam
# has a newer version to download.
mod_warns() {
  case "$1" in
    *"hasn't downloaded"*) return 0 ;;
    "as tested"* | "not compared"*) return 1 ;;
  esac
}

# The mods to list, each as "<package ID><tab><folder>": the --with-mod mods, or with --check-mods and none given, every
# mod TESTED_MODS lists, from its folder in the Workshop folder, so that one tested by hand earlier is still checked.
to_list=()
for i in ${extra_dirs[@]+"${!extra_dirs[@]}"}; do
  to_list+=("${extra_ids[$i]}"$'\t'"${extra_dirs[$i]}")
done
if [ -n "$check_mods" ] && [ ${#extra_dirs[@]} -eq 0 ] && [ -f "$TESTED_MODS" ]; then
  while IFS=$'\t' read -r id source _; do
    case "$source" in "workshop "*) to_list+=("$id"$'\t'"$WORKSHOP_DIR/${source#workshop }") ;; esac
  done < <(tail -n +2 "$TESTED_MODS")
fi
# The game's line first, then the mods' in the order of their package IDs, whatever their case.
mod_lines=$(game_line)
while IFS=$'\t' read -r id dir; do
  [ -n "$id" ] || continue
  mod_lines="$mod_lines"$'\n'"$(mod_line "$id" "$dir" </dev/null)"
done < <(printf '%s\n' ${to_list[@]+"${to_list[@]}"} | LC_ALL=C sort -f -t $'\t' -k 1,1)

# Prints the list, a line for each mod with its status, which mods_table keeps, as mods.tsv has it. mods_differ names the
# mods whose status calls for a warning, separated by ", ".
mods_table=''
mods_differ=''
if [ -f "$TESTED_MODS" ]; then
  echo "=== The game and the mods, against the versions last tested, in $TESTED_MODS_NAME"
else
  echo "=== The game and the mods ($TESTED_MODS_NAME, which lists the versions last tested, isn't there yet: --record-mods writes it)"
fi
while IFS= read -r line; do
  read_fields "$line" id source version updated steam sum _
  status=$(mod_status "$line")
  mods_table="$mods_table$(printf '%s\t' "$id" "$source" "$version" "$updated" "$steam" "$sum")$status"$'\n'
  case "$source" in
    "steam "*) where="Steam build ${steam:-unknown}" ;;
    "workshop "*) where="Workshop ${source#workshop }" ;;
    *) where=$source ;;
  esac
  [ -z "$updated" ] || where="$where, updated ${updated%% *}"
  echo "  $id ${version:-(no version)}, $where: $status"
  if mod_warns "$status"; then
    mods_differ="$mods_differ, $id"
  fi
done <<<"$mod_lines"
mods_differ=${mods_differ#, }
if [ -n "$check_mods" ]; then
  [ -n "$mods_differ" ] || exit 0
  echo "WARNING: these differ from the versions last tested: $mods_differ."
  exit 1
fi
if [ -n "$mods_differ" ]; then
  echo "WARNING: these differ from the versions last tested: $mods_differ. The run goes on with them; once it passes, --record-mods records them as tested."
fi

# The game ignores an argument such as -savedatafolder=<folder> when the folder's path has a "=" in it, and would then
# use the player's own save data, settings included.
case "$WORK" in
  *=*) die "the path of the tests' folder, $WORK, has a \"=\" in it, which the game can't take; give --work or set MLR_TEST_DIR to another folder." ;;
esac

[ -x "$GAME" ] || die "RimWorld 1.7 was not found at $GAME; set RIMWORLD_DIR."
[ -d "$DATA/Core" ] || die "RimWorld's Data folder was not found at $DATA; run.sh needs RimWorld 1.7.5031 or later, which keeps it in RimWorld.app."
[ -d "$MODS" ] || die "RimWorld's Mods folder was not found at $MODS; run.sh needs RimWorld 1.7.5031 or later, which makes it there when started once."
[ -d "$LOG_DIR" ] || die "RimWorld's log folder was not found at $LOG_DIR; set LOG_DIR."
case "$START_TIMEOUT" in '' | *[!0-9]* | 0*) die "MLR_TEST_START_TIMEOUT is $START_TIMEOUT, not a number of seconds" ;; esac
# Recent macOS has its own timeout. GNU's, from coreutils, also works; some installs name it gtimeout, as MacPorts does.
TIMEOUT_BIN=$(command -v timeout || command -v gtimeout) ||
  die "timeout was not found. Recent macOS has its own; on older versions, install GNU's: brew install coreutils"

# One run at a time for this install, this log folder and this tests' folder: two at once would share the test mods, the
# logs or the tests' folder, where the logs' backup is, and one's cleanup would undo the other's run, or put its logs
# back in place of the other's. Each lock is a folder, which mkdir makes only if it isn't there, holding the run's
# process ID; the run removes it as it ends. Taken before the checks below, so that two runs started together can't
# both pass them.
mkdir -p "$WORK" || die "couldn't make the tests' folder, $WORK; give --work or set MLR_TEST_DIR to another folder."
LOCKS=("$RIMWORLD_DIR/.mlrtest-lock" "$LOG_DIR/.mlrtest-lock" "$WORK/.mlrtest-lock")
held_locks=()
# Invoked by the EXIT trap below and by cleanup, which shellcheck doesn't see.
# shellcheck disable=SC2329
release_locks() {
  local lock
  for lock in ${held_locks[@]+"${held_locks[@]}"}; do
    rm -f "$lock/pid"
    rmdir "$lock" || echo "run.sh: couldn't remove the lock $lock; delete it" >&2
  done
  held_locks=()
}
trap release_locks EXIT
trap 'exit 130' INT TERM
for lock in "${LOCKS[@]}"; do
  if ! mkdir "$lock" 2>/dev/null; then
    pid=$(cat "$lock/pid" 2>/dev/null || true)
    if [ -n "$pid" ] && kill -0 "$pid" 2>/dev/null; then
      die "another run of the tests (process $pid) is using this install, its log folder or the tests' folder, $WORK; wait for it to end."
    fi
    die "$lock is there: a run that didn't finish left it${pid:+ (process $pid, no longer running)}, or one is starting. Make sure no run is going, then delete it."
  fi
  held_locks+=("$lock")
  echo "$$" >"$lock/pid"
done

# pgrep exits with 1 when nothing matches, and with 2 or 3 when it couldn't look.
pgrep_status=0
pgrep -x RimWorld >/dev/null || pgrep_status=$?
case "$pgrep_status" in
  0) die "RimWorld is running; quit it first." ;;
  1) ;;
  *) die "couldn't check whether RimWorld is running (pgrep exited with $pgrep_status)." ;;
esac
for f in "${COPIES[@]}"; do
  absent "$f" || die "$f is left from a run that didn't finish. Make sure no run is going, then delete it."
done
absent "$BACKUP" || die "$BACKUP holds RimWorld's logs from a run that didn't finish. Copy them back to $LOG_DIR, then delete it."
absent "$PARKED" || die "$PARKED holds mods moved out of $MODS by a run that didn't finish. Move them back to $MODS, then delete it."
ours "$SAVEDATA" "$SAVEDATA_MARK" ||
  die "$SAVEDATA isn't a save-data folder these tests made, which they delete before each configuration. Move it, or give --work or set MLR_TEST_DIR to another folder."
ours "$SNAPSHOTS" "$SNAPSHOTS_MARK" ||
  die "$SNAPSHOTS isn't a folder of settings files these tests made, which they delete before each configuration. Move it, or give --work or set MLR_TEST_DIR to another folder."

# Any other copy of the mod or of a --with-mod mod in Mods, such as the one the build's DeployToRimWorld option makes,
# has a test copy's packageId: the game would load only one of the two and log an error. Those are moved aside for the
# run. Only a mod's own packageId counts, not one it names as a dependency; the game compares them without case.
# A Workshop copy can stay: the game adds _steam to its packageId when a local copy has the same one.
to_park=()
for about in "$MODS"/*/About/About.xml; do
  [ -f "$about" ] || continue
  dir=${about%/About/About.xml}
  id=$(xmllint --xpath 'string(/ModMetaData/packageId)' "$about" 2>/dev/null) || continue
  id=$(lower "$(printf '%s' "$id" | tr -d '[:space:]')")
  case "$park_ids" in *" $id "*) [ -n "$id" ] && to_park+=("${dir##*/}") ;; esac
done

echo "Building the mod and the harness"
# The harness references the mod's project, so this builds both, and the property reaches both.
dotnet build "$ROOT/Tests/InGame/Harness" -c Release --disable-build-servers -nologo -v quiet "-p:RimWorldManagedDir=$MANAGED_DIR/"
# The harness reads the mod's internals, so it must be built against the DLL the package holds.
if [ -n "$package" ]; then
  built=$(shasum -a 256 <"$ROOT/More or Less Rebuff/$MOD_DLL" | cut -d ' ' -f 1)
  listed=$(awk -v want="$MOD_DLL" '{ path = $0; sub(/^[^ ]+ [^ ]+ /, "", path); if (path == want) print $1 }' "$inventory_file")
  [ "$built" = "$listed" ] ||
    die "the DLL built here, $built, isn't the package's (${listed:-none in its inventory}): build the package from this commit"
fi

# Every launch of the game rotates Player.log into Player-prev.log: the run keeps both, and puts them back at the end.
# It remembers which there were, and deletes a log at the end only if there was none before. logs_saved is 1 once the
# backup is whole: until then the game hasn't run, so cleanup leaves the logs alone and drops any part of the backup.
saved_logs=()
logs_saved=0
# The entries of Mods moved aside so far, by name, each listed before it is moved.
parked=()
# The copies this run has made in Mods, each listed before it is made: the only ones the run deletes.
made=()
# The process watching the launch under way, if any; see watch_launch.
watcher=

# Invoked by the EXIT trap below, which shellcheck doesn't see. Installed before anything it undoes, from the logs'
# backup on. Releases the locks last.
# shellcheck disable=SC2329
cleanup() {
  local status=$? restored=1 parked_back=1 f
  if [ -n "$watcher" ]; then
    kill "$watcher" 2>/dev/null || true
  fi
  for f in ${made[@]+"${made[@]}"}; do
    rm -rf "$f"
  done
  # Each entry moved aside goes back as it was moved, a symbolic link too, even one whose target can't be found from
  # the parking folder, as a relative one can't. One that something in Mods has taken the place of stays parked.
  for f in ${parked[@]+"${parked[@]}"}; do
    [ -e "$PARKED/$f" ] || [ -L "$PARKED/$f" ] || continue
    if [ -e "$MODS/$f" ] || [ -L "$MODS/$f" ] || ! mv "$PARKED/$f" "$MODS/"; then
      parked_back=0
    fi
  done
  if [ "$parked_back" = 0 ]; then
    echo "run.sh: couldn't move every mod back to $MODS; the rest are in $PARKED. Move them back, then delete it." >&2
    status=1
  elif [ -d "$PARKED" ]; then
    rm -f "$PARKED/.DS_Store"
    if ! rmdir "$PARKED" 2>/dev/null; then
      echo "run.sh: $PARKED isn't empty; check it, then delete it" >&2
      status=1
    fi
  fi
  if [ "$logs_saved" = 1 ]; then
    for f in Player.log Player-prev.log; do
      case " ${saved_logs[*]-} " in
        *" $f "*) cp -p "$BACKUP/$f" "$LOG_DIR/$f" || restored=0 ;;
        *) rm -f "$LOG_DIR/$f" ;;
      esac
    done
  fi
  if [ "$restored" = 1 ]; then
    rm -rf "$BACKUP"
  else
    echo "run.sh: couldn't put RimWorld's logs back; they are in $BACKUP" >&2
    status=1
  fi
  release_locks
  exit "$status"
}
trap cleanup EXIT

mkdir -p "$BACKUP" "$RESULTS"
for f in Player.log Player-prev.log; do
  if [ -e "$LOG_DIR/$f" ]; then
    cp -p "$LOG_DIR/$f" "$BACKUP/$f"
    saved_logs+=("$f")
  fi
done
logs_saved=1
# The list of the game and the mods made as the run started, with each one's status, for the results.
printf '%s\tstatus\n%s' "$MODS_HEADER" "$mods_table" >"$RESULTS/mods.tsv"

# Copies a mod given from outside the project, as a --with-mod one, into Mods. Every symbolic link in it is followed, so
# the copy holds only files of its own and nothing done to it reaches the original, as deleting a file through a linked
# About folder would. Its PublishedFileId.txt is left out, so the game takes the copy for a local mod.
copy_mod() {
  made+=("$2")
  rsync -aL --exclude .DS_Store --exclude /About/PublishedFileId.txt "$1/" "$2/" ||
    die "couldn't copy $1 to $2; a symbolic link in it may lead nowhere."
}

# The mods whose copy in Mods doesn't have the files the list gave them as the run started, as when Steam updated one in
# between, each after ", ": the launches loaded other files than mods.tsv lists, so --record-mods leaves them out.
changed_in_run=''
# Checks the copy in folder $2 of mod $1 against the list as soon as it is made, and warns when it differs.
check_copy() {
  local listed
  listed=$(awk -F '\t' -v id="$(lower "$1")" 'tolower($1) == id { print $6; exit }' <<<"$mods_table")
  if [ "$(folder_sum "$2")" != "$listed" ]; then
    echo "WARNING: $1 changed after the run listed it, as when Steam updates it: its copy in Mods isn't the version mods.tsv lists"
    changed_in_run="$changed_in_run, $1"
  fi
}

# The game loads local mods from its Mods folder, so the four test copies go there, and any --with-mod ones. They are
# copied before any mod is moved aside, as a --with-mod folder can be one of those. The test add-on and the test
# remover are XML only. With --package, the mod's copy is that folder as it is.
made+=("$MOD_COPY" "$HARNESS_COPY" "$ADDON_COPY" "$REMOVER_COPY")
if [ -n "$package" ]; then
  rsync -a "$package/" "$MOD_COPY/"
else
  rsync -a --exclude .DS_Store "$ROOT/More or Less Rebuff/" "$MOD_COPY/"
fi
rsync -a --exclude .DS_Store "$ROOT/Tests/InGame/AddOn/" "$ADDON_COPY/"
rsync -a --exclude .DS_Store "$ROOT/Tests/InGame/Remover/" "$REMOVER_COPY/"
mkdir -p "$HARNESS_COPY/Assemblies"
rsync -a --exclude .DS_Store "$ROOT/Tests/InGame/Harness/About/" "$HARNESS_COPY/About/"
rsync -a --exclude .DS_Store "$ROOT/Tests/InGame/Harness/Patches/" "$HARNESS_COPY/Patches/"
# The harness's German translation of the mod, kept outside its folder, as the XML check takes a translation with no
# English beside it for a mistake.
rsync -a --exclude .DS_Store "$ROOT/Tests/InGame/Languages/" "$HARNESS_COPY/Languages/"
cp "$ROOT/Tests/InGame/Harness/bin/MLRTestHarness.dll" "$HARNESS_COPY/Assemblies/"
for i in ${extra_dirs[@]+"${!extra_dirs[@]}"}; do
  echo "Loading ${extra_ids[$i]} from ${extra_dirs[$i]} in every scenario"
  copy_mod "${extra_dirs[$i]}" "$MODS/MLRTest_Extra$((i + 1))"
  check_copy "${extra_ids[$i]}" "$MODS/MLRTest_Extra$((i + 1))"
done
extras=$(IFS=,; printf '%s' "${extra_ids[*]-}")

if [ ${#to_park[@]} -gt 0 ]; then
  mkdir -p "$PARKED"
  for f in "${to_park[@]}"; do
    echo "Moving Mods/$f aside for the run; it goes back afterwards"
    parked+=("$f")
    mv "$MODS/$f" "$PARKED/"
  done
fi

# The game names the mod's settings file after the mod's folder and its Mod class.
SETTINGS_FILE="$SAVEDATA/Config/Mod_$(basename "$MOD_COPY")_MoreOrLessRebuffMod.xml"

# Before each launch: a 1280 x 800 window rather than the game's default of full screen (offscreen, the size the game
# draws at), muted, and still running when it isn't the front window (without it, a game that loses focus stops
# loading). No log window on the tests' warnings.
# A UI scale of 1 that ignores the display's own scaling, so the UI is 1280 x 800 on any display and the settings window
# (900 x 700) fits it whole; by default a Retina display scaled the UI by 1.5, which cut the window off on every side.
# No learning helper, which covered part of it. Dev mode, with which the game never resets the UI scale, with an error,
# for a window it finds too small.
write_prefs() {
  mkdir -p "$SAVEDATA/Config"
  touch "$SAVEDATA_MARK"
  cat >"$SAVEDATA/Config/Prefs.xml" <<'EOF'
<?xml version="1.0" encoding="utf-8"?>
<PrefsData>
  <volumeMaster>0</volumeMaster>
  <screenWidth>1280</screenWidth>
  <screenHeight>800</screenHeight>
  <uiScale>1</uiScale>
  <ignoreSystemScaling>True</ignoreSystemScaling>
  <adaptiveTrainingEnabled>False</adaptiveTrainingEnabled>
  <fullscreen>False</fullscreen>
  <runInBackground>True</runInBackground>
  <pauseOnLoad>False</pauseOnLoad>
  <automaticPauseMode>Never</automaticPauseMode>
  <pauseOnError>False</pauseOnError>
  <openLogOnWarnings>False</openLogOnWarnings>
  <devMode>True</devMode>
  <langFolderName>English</langFolderName>
  <disableQuickStartCryptoSickness>True</disableQuickStartCryptoSickness>
</PrefsData>
EOF
}

# The mod list, with the configuration's expansions ($1) and the scenario's mods ($2, comma-separated), in that order,
# which the game loads them in. Written to the throwaway ModsConfig.xml rather than given with -mod=, which always adds
# every installed expansion. Every expansion is listed as known, so the game doesn't add one that is left out as new.
write_mods_config() {
  local dlcs=$1 mods=$2 dlc id
  {
    echo '<?xml version="1.0" encoding="utf-8"?>'
    echo '<ModsConfigData>'
    echo '  <version>1.7</version>'
    echo '  <activeMods>'
    echo '    <li>ludeon.rimworld</li>'
    for dlc in $dlcs; do echo "    <li>ludeon.rimworld.$(lower "$dlc")</li>"; done
    for id in ${mods//,/ }; do echo "    <li>$(lower "$id")</li>"; done
    echo '  </activeMods>'
    echo '  <knownExpansions>'
    for dlc in $DLCS; do echo "    <li>ludeon.rimworld.$(lower "$dlc")</li>"; done
    echo '  </knownExpansions>'
    echo '</ModsConfigData>'
  } >"$SAVEDATA/Config/ModsConfig.xml"
}

# A comma-separated list in lower case, sorted, one comma between each.
sorted_list() { printf '%s' "$1" | tr '[:upper:]' '[:lower:]' | tr ',' '\n' | LC_ALL=C sort | paste -s -d , -; }
# A list of mods without the game and its expansions, in its own order and in lower case: the order the mods load in.
other_mods() { lower "$1" | awk -v RS=, '!/^ludeon\./ { printf "%s%s", sep, $0; sep = "," }'; }

# The package IDs a launch must find active, as sorted_list gives them: the game's, its expansions' ($1) and the mods'
# ($2).
expected_active() {
  local dlc ids=ludeon.rimworld
  for dlc in $1; do ids="$ids,ludeon.rimworld.$dlc"; done
  sorted_list "$ids,$2"
}

# The expansions of a configuration.
config_dlcs() {
  case "$1" in
    core) echo "" ;;
    all) echo "$DLCS" ;;
  esac
}

# The game's own list of the mods it runs, from the last such list in log $1, in lower case and comma-separated. The
# game logs it as it starts a new game or loads a saved one, as "... with mods:" and then a line "  - <packageId>" for
# each mod; nothing until a whole list is there.
game_mod_list() {
  LC_ALL=C awk '
    / with mods:/ { listing = 1; n = 0; next }
    listing && /^  - / {
      id = substr($0, 5); sub(/\r$/, "", id); sub(/ \(incompatible version\)$/, "", id); ids[++n] = tolower(id); next
    }
    listing { listing = 0; found = ""; for (i = 1; i <= n; i++) found = found (i > 1 ? "," : "") ids[i] }
    END { if (found != "") print found }' "$1" 2>/dev/null || true
}

# Stops launch $1's game: TERM to the game and to the timeout running it, which passes it on to the game and kills it if
# it hasn't ended in 10 s.
stop_launch() { pkill -TERM -f "mlrtestrun=$1" 2>/dev/null || true; }

# Watches launch $2's log while its game runs, and stops the game early when the launch can't pass: when the game's own
# list of the mods it runs lacks one of $3 (comma-separated, in lower case), or when the harness hasn't logged its start
# line within START_TIMEOUT seconds. Otherwise such a launch waits out TIMEOUT, and when the setup is wrong, as with a
# Mods folder the game doesn't read, so does every launch after it. The harness logs its start line as the game creates
# the mods, well before the game lists them, so the mod list matters only when the harness isn't loaded. Before
# stopping the game, it writes in file $1 why, and on a second line how many lines the launch's log had then, as the
# game logs errors as it is stopped, which aren't counted.
watch_launch() {
  trap - EXIT INT TERM
  local why=$1 run_id=$2 asked=$3 log="$LOG_DIR/Player.log" waited=0 listed id missing lines=
  while [ "$waited" -lt "$START_TIMEOUT" ]; do
    sleep 2
    waited=$((waited + 2))
    # The log is this launch's once it holds the game's command line, which has the launch's ID.
    LC_ALL=C grep -a -q -F -e "mlrtestrun=$run_id" "$log" 2>/dev/null || continue
    lines=$(wc -l <"$log" 2>/dev/null) || continue
    if LC_ALL=C grep -a -q -E "\[MLRTEST\] start scenario=[^ ]* run=$run_id( |\$)" "$log" 2>/dev/null; then
      return 0
    fi
    listed=$(game_mod_list "$log")
    [ -n "$listed" ] || continue
    missing=
    for id in ${asked//,/ }; do
      case ",$listed," in
        *",$id,"*) ;;
        *) missing="$missing${missing:+, }$id" ;;
      esac
    done
    if [ -n "$missing" ]; then
      printf 'the game loaded %s, without %s\n%s\n' "${listed//,/, }" "$missing" "$lines" >"$why"
      stop_launch "$run_id"
      return 0
    fi
  done
  printf "the harness didn't start within %s s\n%s\n" "$START_TIMEOUT" "$lines" >"$why"
  stop_launch "$run_id"
}

failed=0
# One line per launch for the summary at the end.
summary=()
# Whether a launch of this run has started the harness, which shows that the game loads the mods from MODS.
harness_started=0
ran=0
# The mods that launches which passed loaded, as the harness logged them, each after a comma, for --record-mods.
tested_ids=''
# Each launch's outcome, a line each, for Tests/Release/release.py: the configuration, the scenario, PASSED, FAILED or
# NOT RUN, how many checks ran, the engine's errors before the game started, the active mods in load order as the
# harness logged them, the checks skipped, and what went wrong.
OUTCOMES="$RESULTS/outcomes.tsv"
printf 'config\tscenario\toutcome\tchecks\tearly_errors\tmods\tskipped\tproblems\n' >"$OUTCOMES"
for config in "${configs[@]}"; do
  dlcs=$(config_dlcs "$config")
  missing=""
  for dlc in $dlcs; do
    [ -d "$DATA/$dlc" ] || missing="$missing $dlc"
  done
  # A configuration asked for but not run fails the run, which then tests less than it says: choose those that can
  # run with --config.
  if [ -n "$missing" ]; then
    echo
    echo "=== $config: not run, as these expansions aren't installed:$missing"
    summary+=("  $config: NOT RUN (not installed:$missing)")
    printf '%s\t*\tNOT RUN\t\t\t\t\tnot installed:%s\n' "$config" "$missing" >>"$OUTCOMES"
    failed=1
    continue
  fi
  ran=$((ran + 1))
  echo
  echo "=== $config (expansions: ${dlcs:-none})"
  # The configuration's logs and screenshots; any from an earlier run are deleted first.
  out="$RESULTS/$config"
  mkdir -p "$out"
  rm -f "$out"/player-*.log "$out"/stdout-*.txt "$out"/stopped-*.txt "$out"/settings-window*.png
  # A throwaway save-data folder: the game's own settings, mod list and saves aren't touched. Each configuration starts
  # with none, so main starts with no settings file for the mod and save saves a new colony, and with no settings files
  # left by another configuration's scenarios. Checked again here, as the folders may have appeared since the start.
  ours "$SAVEDATA" "$SAVEDATA_MARK" || die "$SAVEDATA isn't a save-data folder these tests made; it was left as it is."
  ours "$SNAPSHOTS" "$SNAPSHOTS_MARK" || die "$SNAPSHOTS isn't a folder of settings files these tests made; it was left as it is."
  rm -rf "$SAVEDATA" "$SNAPSHOTS"
  mkdir -p "$SNAPSHOTS"
  touch "$SNAPSHOTS_MARK"
  # " main=PASSED reload=FAILED ": how each scenario did, for those that build on it.
  outcomes=" "
  for scenario in "${SCENARIOS[@]}"; do
    run_id="$config-$scenario-$$-$RANDOM"
    started=$(date +%s)
    log_copy="$out/player-$scenario.log"
    echo
    echo "== $config: $scenario"
    write_prefs
    # The settings file that the scenario this one builds on left, or none.
    parent=$(builds_on "$scenario")
    rm -f "$SETTINGS_FILE"
    if [ -n "$parent" ] && [ -f "$SNAPSHOTS/$parent.xml" ]; then
      cp "$SNAPSHOTS/$parent.xml" "$SETTINGS_FILE"
    fi
    # The test add-on, where a scenario has it, comes right before More or Less Rebuff, or last for the addon-last ones:
    # the game loads the mods in that order, and More or Less Rebuff must list its own events first whatever the order.
    # The --with-mod mods come first. The addon-last ones run the harness's scenario of the same name without "-last",
    # and tell it the order. They save no screenshot: theirs would show the same page as addon's.
    base="githubcreaker.MoreOrLessRebuff,mlrtest.harness"
    case "$scenario" in
      addon | addon-on | addon-language) mods="mlrtest.addon,$base" ;;
      addon-last | addon-last-on | addon-last-language) mods="$base,mlrtest.addon" ;;
      remove) mods="$base,mlrtest.remover" ;;
      *) mods="$base" ;;
    esac
    mods="${extras:+$extras,}$mods"
    write_mods_config "$dlcs" "$mods"
    copy_problem=
    if [ -n "$package" ] && ! copy_diff=$(matches_inventory "$MOD_COPY"); then
      printf '%s\n' "$copy_diff"
      copy_problem="the copy of More or Less Rebuff in Mods isn't the package's"
    fi
    # What the harness must find active, in any order: the game, the expansions and the mods, as written.
    expected_mods=$(expected_active "$dlcs" "$mods")
    harness_scenario=${scenario/addon-last/addon}
    # -quicktest starts a game as soon as the game has loaded. language, german and addon-language start without it, at
    # the main menu, where the harness changes the language before it starts the game, and so does load, where it loads
    # the colony that save saved.
    start_arg=(-quicktest)
    case "$harness_scenario" in
      language | german | addon-language | load) start_arg=() ;;
    esac
    order_arg=()
    shots_arg=(-mlrtestshots="$out")
    case "$scenario" in
      addon-last*)
        order_arg=(-mlrtestaddon=last)
        shots_arg=()
        ;;
    esac
    stop_reason="$out/stopped-$scenario.txt"
    rm -f "$stop_reason"
    watch_launch "$stop_reason" "$run_id" "$expected_mods" &
    watcher=$!
    set +e
    # -NoCrashDialog: a crash ends the game instead of waiting for someone to close a dialog. --foreground lets Ctrl-C
    # reach the game, which timeout otherwise starts apart from the terminal: the script would wait until it ended. env
    # replaces itself with timeout, so that still holds.
    env "${game_env[@]}" "$TIMEOUT_BIN" --foreground -k 10 "$TIMEOUT" "$GAME" ${start_arg[@]+"${start_arg[@]}"} -NoCrashDialog \
      ${window_arg[@]+"${window_arg[@]}"} -savedatafolder="$SAVEDATA" -mlrtest="$harness_scenario" -mlrtestrun="$run_id" \
      ${order_arg[@]+"${order_arg[@]}"} ${shots_arg[@]+"${shots_arg[@]}"} >"$out/stdout-$scenario.txt" 2>&1
    game_status=$?
    kill "$watcher" 2>/dev/null
    wait "$watcher" 2>/dev/null
    watcher=
    set -e
    stopped='' stopped_at=''
    if [ -f "$stop_reason" ]; then
      stopped=$(sed -n 1p "$stop_reason")
      stopped_at=$(sed -n 2p "$stop_reason" | tr -d ' ')
    fi
    cp "$LOG_DIR/Player.log" "$log_copy" 2>/dev/null || : >"$log_copy"
    if [ -f "$SETTINGS_FILE" ]; then
      cp "$SETTINGS_FILE" "$SNAPSHOTS/$scenario.xml"
    fi

    LC_ALL=C grep -a -E '\[MLRTEST\] (PASS|FAIL|SKIP) ' "$log_copy" | sed -E 's/^.*\[MLRTEST\] /  /' || true
    # Error records, each starting with a line like "2026-12-11 02:15:14.231 ERROR [Verse] ...". The engine sometimes
    # logs a NullReferenceException in its first GUI frames, before the game logs its command line and loads any mod:
    # errors before that line are reported but don't fail the run. In a log without that line, nothing tells which came
    # before the game started, so they all count. In a launch the script stopped, those the game logged as it was
    # stopped are left out.
    read -r errors early_errors < <(LC_ALL=C awk -v upto="${stopped_at:-0}" '
      upto > 0 && NR > upto { exit }
      /^[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9] [0-9:.]+ +INFO \[Verse\] Command line arguments:/ { started = 1 }
      /^[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9] [0-9:.]+ +(ERROR|FATAL|CRITICAL) \[/ { if (started) after++; else before++ }
      END { if (!started) { after += before; before = 0 } print after + 0, before + 0 }' "$log_copy")
    result=$(LC_ALL=C grep -a -o -E '\[MLRTEST\] RESULT .*' "$log_copy" | tail -n 1 || true)

    problems=()
    if [ -n "$copy_problem" ]; then
      problems+=("$copy_problem")
    fi
    # The harness's start line, which it logs as the game creates the mods: the mods the game runs, in load order, and
    # where it loaded More or Less Rebuff's DLL from.
    # Without a carriage return, as the other lines read from the log, so that a log written with \r\n line endings
    # doesn't add one to the DLL's path.
    start_line=$(LC_ALL=C grep -a -o -E "\[MLRTEST\] start scenario=$harness_scenario run=$run_id( .*)?\$" "$log_copy" |
      tail -n 1 | tr -d '\r' || true)
    logged_mods=
    if [[ $start_line =~ \ mods=([^ ]*) ]]; then
      logged_mods=${BASH_REMATCH[1]}
    fi
    if [ -z "$start_line" ]; then
      if LC_ALL=C grep -a -q -F -e "mlrtestrun=$run_id" "$log_copy"; then
        problems+=("the harness didn't start")
      else
        problems+=("the log isn't from this launch")
      fi
    elif [ -z "$logged_mods" ]; then
      problems+=("the harness didn't say which mods were active")
    elif [ "$(sorted_list "$logged_mods")" != "$expected_mods" ]; then
      problems+=("active mods $(sorted_list "$logged_mods"), not the $expected_mods asked for")
    elif [ "$(other_mods "$logged_mods")" != "$(other_mods "$mods")" ]; then
      problems+=("the mods loaded in the order $(other_mods "$logged_mods"), not $(other_mods "$mods") as asked")
    fi
    # The More or Less Rebuff the game loaded must be the test copy's, the package's with --package.
    if [ -n "$start_line" ]; then
      want_dll="$MOD_COPY/$MOD_DLL"
      if ! [[ $start_line =~ \ moreorlessrebuff=(.*)$ ]]; then
        problems+=("the harness didn't say where More or Less Rebuff was loaded from")
      else
        loaded_dll=${BASH_REMATCH[1]}
        if [ "$(canonical "$loaded_dll")" != "$(canonical "$want_dll")" ]; then
          problems+=("More or Less Rebuff was loaded from $loaded_dll, not $want_dll")
        fi
      fi
    fi
    if [ -n "$stopped" ]; then
      problems+=("stopped early, as $stopped")
    elif [ "$game_status" = 124 ] || [ "$game_status" = 137 ]; then
      problems+=("the game was stopped after ${TIMEOUT}s")
    elif [ "$game_status" != 0 ]; then
      problems+=("the game exited with status $game_status")
    fi
    case "$result" in
      "[MLRTEST] RESULT PASS "*)
        # A scenario that made no check tests nothing, as one whose checks were all skipped would.
        if ! [[ $result =~ \ checks=([0-9]+) ]] || [ "${BASH_REMATCH[1]}" -eq 0 ]; then
          problems+=("no checks ran")
        fi
        ;;
      "") problems+=("no RESULT line") ;;
      *) problems+=("${result#\[MLRTEST\] }") ;;
    esac
    if [ "$errors" != 0 ]; then
      problems+=("$errors error record(s) in the log")
    fi
    if [ "$early_errors" != 0 ]; then
      echo "note: $early_errors error record(s) from the engine before the game started, not counted"
    fi

    # A scenario that fails after the one it builds on failed may fail only for that: say so, and which one.
    if [ ${#problems[@]} -gt 0 ] && [ -n "$parent" ]; then
      case "$outcomes" in
        *" $parent=FAILED "*) problems+=("it builds on $parent, which failed") ;;
      esac
    fi

    took="$(($(date +%s) - started)) s"
    checks=
    if [[ $result =~ \ checks=([0-9]+) ]]; then
      checks=${BASH_REMATCH[1]}
    fi
    if [ ${#problems[@]} -eq 0 ]; then
      echo "PASSED $config: $scenario: ${result#\[MLRTEST\] RESULT PASS }"
      outcomes="$outcomes$scenario=PASSED "
      summary+=("  $config: $scenario passed in $took")
      tested_ids="$tested_ids,$logged_mods"
      reasons=
      outcome=PASSED
    else
      failed=1
      reasons=$(printf '%s; ' "${problems[@]}")
      reasons=${reasons%; }
      echo "FAILED $config: $scenario: $reasons"
      outcomes="$outcomes$scenario=FAILED "
      summary+=("  $config: $scenario FAILED in $took ($reasons)")
      outcome=FAILED
    fi
    # The checks the harness skipped, by the words before the colon in each SKIP line, separated by semicolons.
    skipped=$(LC_ALL=C sed -n -E 's/^.*\[MLRTEST\] SKIP ([^:]*):.*$/\1/p' "$log_copy" | tr -d '\r' | tr '\t\n' ' ;')
    printf '%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\n' "$config" "$scenario" "$outcome" "$checks" "$early_errors" "$logged_mods" \
      "${skipped%;}" "$(printf '%s' "$reasons" | tr '\t\n' '  ')" >>"$OUTCOMES"
    # Until a launch has started the harness, one that doesn't shows a setup the game can't run the tests with, as when
    # it reads another Mods folder than MODS, and every later launch would fail the same way: stop here.
    if [ -n "$start_line" ]; then
      harness_started=1
    elif [ "$harness_started" = 0 ]; then
      echo
      echo "Summary:"
      printf '%s\n' "${summary[@]}"
      echo
      echo "Logs: $RESULTS"
      die "the harness didn't start in the run's first launch, so the run stopped there: later launches would fail the same way. Check that the game loads mods from $MODS, as RimWorld 1.7.5031 and later do; this launch's log is $log_copy."
    fi
  done
done

echo
if [ "$ran" = 0 ]; then
  summary+=("  No configuration ran.")
  failed=1
fi
if [ -n "$package" ] && ! copy_diff=$(matches_inventory "$MOD_COPY"); then
  printf '%s\n' "$copy_diff"
  summary+=("  After the last launch, the copy of More or Less Rebuff in Mods wasn't the package's.")
  failed=1
fi

# Records in TESTED_MODS the list's lines for the game and for each Workshop mod that a launch which passed loaded,
# unless it changed during the run, in place of their earlier lines; the lines of other mods stay as they were. The
# game's line comes first, then the mods' in the order of their package IDs, whatever their case. The file is written
# whole, then put in place.
record_tested() {
  local line id source version updated steam sum status new='' recorded='' changed=''
  while IFS= read -r line; do
    [ -n "$line" ] || continue
    read_fields "$line" id source version updated steam sum status
    [ -n "$sum" ] || continue
    case "$source" in "folder "*) continue ;; esac
    case "$(lower "$changed_in_run"), " in *", $(lower "$id"), "*) continue ;; esac
    if [ "$(lower "$id")" != "$GAME_ID" ]; then
      case "$tested_ids," in *",$(lower "$id"),"*) ;; *) continue ;; esac
    fi
    new="$new$(printf '%s\t' "$id" "$source" "$version" "$updated" "$steam")$sum"$'\n'
    recorded="$recorded, $id"
    case "$status" in "as tested"*) ;; *) changed="$changed, $id" ;; esac
  done <<<"$mods_table"
  if ! {
    printf '%s\n' "$MODS_HEADER"
    {
      printf '%s' "$new"
      # The earlier lines of the mods not recorded now.
      if [ -f "$TESTED_MODS" ]; then
        awk -F '\t' -v ids="$(lower "$recorded"), " 'NR > 1 && index(ids, ", " tolower($1) ", ") == 0' "$TESTED_MODS"
      fi
    } | awk -F '\t' -v game="$GAME_ID" '{ print (tolower($1) == game ? "0" : "1" tolower($1)) "\t" $0 }' |
      LC_ALL=C sort | cut -f 2-
  } >"$TESTED_MODS.new" || ! mv "$TESTED_MODS.new" "$TESTED_MODS"; then
    rm -f "$TESTED_MODS.new"
    return 1
  fi
  echo "Recorded in $TESTED_MODS_NAME as tested: ${recorded#, }."
  [ -z "$changed" ] || echo "  These are new there, or recorded at another version: ${changed#, }."
}
if [ -n "$record_mods" ]; then
  if [ "$failed" != 0 ]; then
    summary+=("  --record-mods: nothing recorded, as the run didn't pass")
  elif ! record_tested; then
    summary+=("  --record-mods: couldn't write $TESTED_MODS")
    failed=1
  fi
fi
if [ -n "$mods_differ" ]; then
  summary+=("  WARNING: these differed from the versions last tested: $mods_differ (see $RESULTS/mods.tsv)")
fi
if [ -n "$changed_in_run" ]; then
  summary+=("  WARNING: these changed during the run, so mods.tsv doesn't list the version the launches loaded: ${changed_in_run#, }")
fi
echo "Summary:"
printf '%s\n' ${summary[@]+"${summary[@]}"}

echo
echo "Logs: $RESULTS"
# Unless the game is headless, main saves two screenshots for a person to look at: as it is, and with texts too long for
# their space. addon saves a third, with the add-on's events, and german a fourth.
for config in "${configs[@]}"; do
  if [ -f "$RESULTS/$config/settings-window.png" ]; then
    echo "Screenshots of the settings window in $config: $RESULTS/$config/settings-window.png"
    echo "  and with texts too long for their space: $RESULTS/$config/settings-window-long-texts.png"
    echo "  and with the test add-on's events: $RESULTS/$config/settings-window-addon.png"
    echo "  and in German: $RESULTS/$config/settings-window-german.png"
  fi
done
exit "$failed"
