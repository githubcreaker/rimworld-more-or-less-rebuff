#!/usr/bin/env bash
# Runs More or Less Rebuff's in-game tests: builds the mod and the test harness, installs them and the test add-on in RimWorld's
# Mods folder, starts RimWorld once per scenario and reports each check. macOS only. See Tests/InGame/README.md.
#   Tests/InGame/run.sh [--window | --headless]
set -euo pipefail

ROOT=$(cd "$(dirname "$0")/../.." && pwd)
RIMWORLD_DIR=${RIMWORLD_DIR:-"$HOME/Library/Application Support/Steam/steamapps/common/RimWorld"}
LOG_DIR=${LOG_DIR:-"$HOME/Library/Application Support/Ludeon Studios/RimWorld by Ludeon Studios/Logs"}
WORK=${MLR_TEST_DIR:-"${TMPDIR:-/tmp}/moreorlessrebuff-ingame-tests"}
TIMEOUT=${MLR_TEST_TIMEOUT:-300}
# Absolute: the build would read a relative path from each project's folder, and the game may not run in this one.
case "$RIMWORLD_DIR" in /*) ;; *) RIMWORLD_DIR="$PWD/$RIMWORLD_DIR" ;; esac
case "$LOG_DIR" in /*) ;; *) LOG_DIR="$PWD/$LOG_DIR" ;; esac
case "$WORK" in /*) ;; *) WORK="$PWD/$WORK" ;; esac

# The game's executable, and the DLLs the mod and the harness are built against, which must be that game's.
MANAGED_DIR="$RIMWORLD_DIR/RimWorld.app/Contents/MacOS"
GAME="$MANAGED_DIR/RimWorld"
MODS="$RIMWORLD_DIR/Mods"
MOD_COPY="$MODS/MLRTest_MoreOrLessRebuff"
HARNESS_COPY="$MODS/MLRTest_Harness"
ADDON_COPY="$MODS/MLRTest_AddOn"
REMOVER_COPY="$MODS/MLRTest_Remover"
BACKUP="$WORK/log-backup"
PARKED="$WORK/parked-mods"
RESULTS="$WORK/results"
SAVEDATA="$WORK/savedata"
# The settings file each scenario left, which those that build on it start from.
SNAPSHOTS="$WORK/settings-left"
# Mark the save-data folder and the settings files' folder as the tests' own: a run deletes and remakes both, and won't
# delete either without its mark, as a folder MLR_TEST_DIR names could already hold one in use.
SAVEDATA_MARK="$SAVEDATA/.mlrtest-savedata"
SNAPSHOTS_MARK="$SNAPSHOTS/.mlrtest-settings-left"
# reload, language and german check the settings file that main leaves, so main runs first. The add-on scenarios
# follow from it too, each from the one before: with the test add-on, without it, with it again, then with it and a
# change of language. The add-on is loaded before More or Less Rebuff in those, and the addon-last ones run them again with it
# loaded after, as a mod loaded either way must work. remove runs with the test remover, whose patch takes one of the
# mod's own events out, and restore without it again. save saves a colony, which load loads after a restart.
SCENARIOS=(main reload language german addon addon-off addon-on addon-language addon-last addon-last-off addon-last-on addon-last-language
  remove restore save load)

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

# How the game shows itself. By default it draws offscreen, through the engine's own offscreen window system, which
# WAYLITH_BACKEND picks. It runs and draws as it would in a window, so every check runs and the screenshots are taken,
# but with no window on the screen it never comes to the front or takes the keyboard or mouse from someone at the Mac.
# --window shows it in a window instead, which comes to the front at each launch. --headless starts it with no window
# and no drawing (-Headless): it draws no UI then, so the settings window checks are skipped.
display=offscreen
for arg in "$@"; do
  case "$arg" in
    --window | --headless)
      [ "$display" = offscreen ] || [ "$display" = "${arg#--}" ] || die "give only one of --window and --headless"
      display=${arg#--}
      ;;
    *) die "unknown option $arg (usage: Tests/InGame/run.sh [--window | --headless])" ;;
  esac
done
# The game's environment. -u: a WAYLITH_BACKEND of the caller's would override the window system that --window and
# --headless ask for. WAYLITH_FATAL_ERROR_DIALOG=0: an engine error that ends the game prints its message instead of
# waiting in a dialog, which would also come to the front, until someone closes it.
game_env=(-u WAYLITH_BACKEND WAYLITH_FATAL_ERROR_DIALOG=0)
window_arg=()
case "$display" in
  offscreen) game_env+=(WAYLITH_BACKEND=offscreen) ;;
  headless) window_arg=(-Headless) ;;
esac

# The game ignores an argument such as -savedatafolder=<folder> when the folder's path has a "=" in it, and would then
# use the player's own save data, settings included.
case "$WORK" in
  *=*) die "the path of the tests' folder, $WORK, has a \"=\" in it, which the game can't take; set MLR_TEST_DIR to another folder." ;;
esac

[ -x "$GAME" ] || die "RimWorld 1.7 was not found at $GAME; set RIMWORLD_DIR."
[ -d "$MODS" ] || die "RimWorld's Mods folder was not found at $MODS."
[ -d "$LOG_DIR" ] || die "RimWorld's log folder was not found at $LOG_DIR; set LOG_DIR."
# Recent macOS has its own timeout. GNU's, from coreutils, also works; some installs name it gtimeout, as MacPorts does.
TIMEOUT_BIN=$(command -v timeout || command -v gtimeout) ||
  die "timeout was not found. Recent macOS has its own; on older versions, install GNU's: brew install coreutils"

# One run at a time for this install, this log folder and this tests' folder: two at once would share the test mods, the
# logs or the tests' folder, where the logs' backup is, and one's cleanup would undo the other's run, or put its logs
# back in place of the other's. Each lock is a folder, which mkdir makes only if it isn't there, holding the run's
# process ID; the run removes it as it ends. Taken before the checks below, so that two runs started together can't
# both pass them.
mkdir -p "$WORK" || die "couldn't make the tests' folder, $WORK; set MLR_TEST_DIR to another folder."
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
for f in "$MOD_COPY" "$HARNESS_COPY" "$ADDON_COPY" "$REMOVER_COPY"; do
  absent "$f" || die "$f is left from a run that didn't finish. Make sure no run is going, then delete it."
done
absent "$BACKUP" || die "$BACKUP holds RimWorld's logs from a run that didn't finish. Copy them back to $LOG_DIR, then delete it."
absent "$PARKED" || die "$PARKED holds mods moved out of $MODS by a run that didn't finish. Move them back to $MODS, then delete it."
ours "$SAVEDATA" "$SAVEDATA_MARK" ||
  die "$SAVEDATA isn't a save-data folder these tests made, which they delete before the run. Move it, or set MLR_TEST_DIR to another folder."
ours "$SNAPSHOTS" "$SNAPSHOTS_MARK" ||
  die "$SNAPSHOTS isn't a folder of settings files these tests made, which they delete before the run. Move it, or set MLR_TEST_DIR to another folder."

# Any other copy of the mod in Mods, such as the one the build's DeployToRimWorld option makes, has the test copy's
# packageId: the game would load only one of the two and log an error. Those are moved aside for the run. Only a mod's
# own packageId counts, not one it names as a dependency; the game compares them without case.
# A Workshop copy can stay: the game adds _steam to its packageId, finds the local copy first for -mod=, and loads only
# the mods -mod= lists.
to_park=()
for about in "$MODS"/*/About/About.xml; do
  [ -f "$about" ] || continue
  dir=${about%/About/About.xml}
  id=$(xmllint --xpath 'string(/ModMetaData/packageId)' "$about" 2>/dev/null) || continue
  id=$(lower "$(printf '%s' "$id" | tr -d '[:space:]')")
  if [ "$id" = githubcreaker.moreorlessrebuff ]; then
    to_park+=("${dir##*/}")
  fi
done

echo "Building the mod and the harness"
# The harness references the mod's project, so this builds both, and the property reaches both.
dotnet build "$ROOT/Tests/InGame/Harness" -c Release --disable-build-servers -nologo -v quiet "-p:RimWorldManagedDir=$MANAGED_DIR/"

# Every launch of the game rotates Player.log into Player-prev.log: the run keeps both, and puts them back at the end.
# It remembers which there were, and deletes a log at the end only if there was none before. logs_saved is 1 once the
# backup is whole: until then the game hasn't run, so cleanup leaves the logs alone and drops any part of the backup.
saved_logs=()
logs_saved=0
# The entries of Mods moved aside so far, by name, each listed before it is moved.
parked=()

# Invoked by the EXIT trap below, which shellcheck doesn't see. Installed before anything it undoes, from the logs'
# backup on. Releases the locks last.
# shellcheck disable=SC2329
cleanup() {
  local status=$? restored=1 parked_back=1 f
  rm -rf "$MOD_COPY" "$HARNESS_COPY" "$ADDON_COPY" "$REMOVER_COPY"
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
rm -f "$RESULTS/settings-window.png" "$RESULTS/settings-window-long-texts.png" "$RESULTS/settings-window-addon.png" "$RESULTS/settings-window-german.png"
for f in Player.log Player-prev.log; do
  if [ -e "$LOG_DIR/$f" ]; then
    cp -p "$LOG_DIR/$f" "$BACKUP/$f"
    saved_logs+=("$f")
  fi
done
logs_saved=1

if [ ${#to_park[@]} -gt 0 ]; then
  mkdir -p "$PARKED"
  for f in "${to_park[@]}"; do
    echo "Moving Mods/$f aside for the run; it goes back afterwards"
    parked+=("$f")
    mv "$MODS/$f" "$PARKED/"
  done
fi

# -mod= loads only mods in the Mods folder (and every installed DLC), so all four go there. The test add-on and the test
# remover are XML only.
rsync -a --exclude .DS_Store "$ROOT/More or Less Rebuff/" "$MOD_COPY/"
rsync -a --exclude .DS_Store "$ROOT/Tests/InGame/AddOn/" "$ADDON_COPY/"
rsync -a --exclude .DS_Store "$ROOT/Tests/InGame/Remover/" "$REMOVER_COPY/"
mkdir -p "$HARNESS_COPY/Assemblies"
rsync -a --exclude .DS_Store "$ROOT/Tests/InGame/Harness/About/" "$HARNESS_COPY/About/"
rsync -a --exclude .DS_Store "$ROOT/Tests/InGame/Harness/Patches/" "$HARNESS_COPY/Patches/"
rsync -a --exclude .DS_Store "$ROOT/Tests/InGame/Harness/Languages/" "$HARNESS_COPY/Languages/"
cp "$ROOT/Tests/InGame/Harness/bin/MLRTestHarness.dll" "$HARNESS_COPY/Assemblies/"

# A throwaway save-data folder: the game's own settings, mod list and saves aren't touched, and main starts with no
# settings file for the mod. The game names that file after the mod's folder and its Mod class. Checked again here, as
# the folders may have appeared during the build.
ours "$SAVEDATA" "$SAVEDATA_MARK" || die "$SAVEDATA isn't a save-data folder these tests made; it was left as it is."
ours "$SNAPSHOTS" "$SNAPSHOTS_MARK" || die "$SNAPSHOTS isn't a folder of settings files these tests made; it was left as it is."
rm -rf "$SAVEDATA" "$SNAPSHOTS"
mkdir -p "$SNAPSHOTS"
touch "$SNAPSHOTS_MARK"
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

failed=0
# One line per scenario for the summary at the end, and " main=PASSED reload=FAILED ": how each scenario did, for those
# that build on it.
summary=()
outcomes=" "
for scenario in "${SCENARIOS[@]}"; do
  run_id="$scenario-$$-$RANDOM"
  started=$(date +%s)
  log_copy="$RESULTS/player-$scenario.log"
  echo
  echo "== $scenario"
  write_prefs
  # The settings file that the scenario this one builds on left, or none.
  parent=$(builds_on "$scenario")
  rm -f "$SETTINGS_FILE"
  if [ -n "$parent" ] && [ -f "$SNAPSHOTS/$parent.xml" ]; then
    cp "$SNAPSHOTS/$parent.xml" "$SETTINGS_FILE"
  fi
  # The test add-on, where a scenario has it, comes first in the list, or last for the addon-last ones: the game loads
  # the mods in that order, and More or Less Rebuff must list its own events first whatever the order. The addon-last ones run
  # the harness's scenario of the same name without "-last", and tell it the order. They save no screenshot: theirs
  # would show the same page as addon's.
  mods="githubcreaker.MoreOrLessRebuff,mlrtest.harness"
  case "$scenario" in
    addon | addon-on | addon-language) mods="mlrtest.addon,$mods" ;;
    addon-last | addon-last-on | addon-last-language) mods="$mods,mlrtest.addon" ;;
    remove) mods="$mods,mlrtest.remover" ;;
  esac
  harness_scenario=${scenario/addon-last/addon}
  # -quicktest starts a game as soon as the game has loaded. language, german and addon-language start without it, at
  # the main menu, where the harness changes the language before it starts the game, and so does load, where it loads
  # the colony that save saved.
  start_arg=(-quicktest)
  case "$harness_scenario" in
    language | german | addon-language | load) start_arg=() ;;
  esac
  order_arg=()
  shots_arg=(-mlrtestshots="$RESULTS")
  case "$scenario" in
    addon-last*)
      order_arg=(-mlrtestaddon=last)
      shots_arg=()
      ;;
  esac
  set +e
  # -NoCrashDialog: a crash ends the game instead of waiting for someone to close a dialog. --foreground lets Ctrl-C
  # reach the game, which timeout otherwise starts apart from the terminal: the script would wait until it ended. env
  # replaces itself with timeout, so that still holds.
  env "${game_env[@]}" "$TIMEOUT_BIN" --foreground -k 10 "$TIMEOUT" "$GAME" ${start_arg[@]+"${start_arg[@]}"} -NoCrashDialog ${window_arg[@]+"${window_arg[@]}"} -savedatafolder="$SAVEDATA" \
    -mod="$mods" -mlrtest="$harness_scenario" -mlrtestrun="$run_id" ${order_arg[@]+"${order_arg[@]}"} ${shots_arg[@]+"${shots_arg[@]}"} \
    >"$RESULTS/stdout-$scenario.txt" 2>&1
  game_status=$?
  set -e
  cp "$LOG_DIR/Player.log" "$log_copy" 2>/dev/null || : >"$log_copy"
  if [ -f "$SETTINGS_FILE" ]; then
    cp "$SETTINGS_FILE" "$SNAPSHOTS/$scenario.xml"
  fi

  LC_ALL=C grep -a -E '\[MLRTEST\] (PASS|FAIL|SKIP) ' "$log_copy" | sed -E 's/^.*\[MLRTEST\] //' || true
  # Error records, each starting with a line like "2026-12-11 02:15:14.231 ERROR [Verse] ...". The engine sometimes
  # logs a NullReferenceException from Prefs.UIScale in its first GUI frame, before the game logs its command line and
  # loads any mod: errors before that line are reported but don't fail the run. In a log without that line, nothing
  # tells which came before the game started, so they all count.
  read -r errors early_errors < <(LC_ALL=C awk '
    /^[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9] [0-9:.]+ +INFO \[Verse\] Command line arguments:/ { started = 1 }
    /^[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9] [0-9:.]+ +(ERROR|FATAL|CRITICAL) \[/ { if (started) after++; else before++ }
    END { if (!started) { after += before; before = 0 } print after + 0, before + 0 }' "$log_copy")
  result=$(LC_ALL=C grep -a -o -E '\[MLRTEST\] RESULT .*' "$log_copy" | tail -n 1 || true)

  problems=()
  if ! LC_ALL=C grep -a -q -F "[MLRTEST] start scenario=$harness_scenario run=$run_id" "$log_copy"; then
    problems+=("the log isn't from this launch")
  fi
  if [ "$game_status" = 124 ] || [ "$game_status" = 137 ]; then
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
  if [ ${#problems[@]} -eq 0 ]; then
    echo "PASSED $scenario: ${result#\[MLRTEST\] RESULT PASS }"
    outcomes="$outcomes$scenario=PASSED "
    summary+=("  $scenario: passed in $took")
  else
    failed=1
    reasons=$(printf '%s; ' "${problems[@]}")
    reasons=${reasons%; }
    echo "FAILED $scenario: $reasons"
    outcomes="$outcomes$scenario=FAILED "
    summary+=("  $scenario: FAILED in $took ($reasons)")
  fi
done

echo
echo "Summary:"
printf '%s\n' ${summary[@]+"${summary[@]}"}

echo
echo "Logs: $RESULTS"
# Unless the game is headless, main saves two for a person to look at: as it is, and with texts too long for their
# space. addon saves a third, with the add-on's events, and german a fourth.
if [ -f "$RESULTS/settings-window.png" ]; then
  echo "Screenshots of the settings window: $RESULTS/settings-window.png"
  echo "  and with texts too long for their space: $RESULTS/settings-window-long-texts.png"
  echo "  and with the test add-on's events: $RESULTS/settings-window-addon.png"
  echo "  and in German: $RESULTS/settings-window-german.png"
fi
exit "$failed"
