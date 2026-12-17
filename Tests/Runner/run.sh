#!/usr/bin/env bash
# Tests Tests/InGame/run.sh itself, the in-game tests' runner, with a stand-in for RimWorld (fake-rimworld.sh) in a
# throwaway install that links the real game's DLLs, which the build needs. The install has RimWorld 1.7.5031's layout,
# with the game's Data and Mods folders in RimWorld.app, and an old Mods folder beside it that the runner must leave
# alone. The stand-in writes a Player.log as the game would, per launch as each case tells it, so the runner's whole run
# takes seconds. The cases check:
# - that the runner reads each kind of log rightly (a pass, a failed check, an error record, an engine error before the
#   game started, an error in a log without the command line, by which the runner tells those apart, a log from another
#   launch, no checks, no RESULT line, no log, a nonzero exit status, a game that doesn't end, and a skipped check) and
#   says which scenario a failure builds on; that it checks the harness's start line, with the mods the game runs, in
#   their order, and where it loaded the mod's DLL from; and that it writes outcomes.tsv as Tests/Release/release.py
#   reads it;
# - that it launches each scenario as it should, from the settings file the one it builds on left, with the mod list of
#   each configuration in ModsConfig.xml, and draws the game offscreen by default, in a window with --window and not at
#   all with --headless, whatever WAYLITH_BACKEND the caller has; that a configuration whose expansions aren't installed
#   isn't run and fails the run;
# - that it stops a launch early when the game's mod list lacks the harness, or the harness hasn't started in time, and
#   stops the whole run with 2 when the first launch doesn't start the harness;
# - that with --package it tests that folder, checked against its inventory before the run, before each launch and after
#   the last, and stops when the DLL it builds isn't the package's; and that it loads --with-mod mods before the mod;
# - that before anything else it lists the game and the mods against the versions last tested, keeps the list as
#   mods.tsv and gives each the status it should (new, as tested, republished with the same files, changed, with a newer
#   version Steam hasn't downloaded, not installed, or not compared); that --check-mods only lists them, writing
#   nothing, and exits with 0, 1 or 2; and that --record-mods records them only after a run that passed, keeping the
#   lines of mods the run didn't load;
# - that it stops, having changed nothing, when another run holds a lock, one that didn't finish left something behind,
#   or the tests' folder holds a save-data or settings files' folder without the runner's mark;
# - that it moves aside only copies of the mod, by their own packageId, not an add-on that names the mod as a
#   dependency; that afterwards, also when it is interrupted, it has put back RimWorld's logs and any copy of the mod it
#   moved aside, a relative link as the same link, and removed its own copies and locks; and that it fails when a copy
#   can't go back, or the folder it moved them into holds anything else.
# It needs the .NET 10 SDK, Python 3.11 or later and RimWorld 1.7, which must not be running, and touches neither the
# game's own folders nor its logs. It prints PASSED or FAILED for each check and exits 1 if any failed.
#   Tests/Runner/run.sh
set -euo pipefail

ROOT=$(cd "$(dirname "$0")/../.." && pwd)
RUNNER="$ROOT/Tests/InGame/run.sh"
REAL_RIMWORLD=${RIMWORLD_DIR:-"$HOME/Library/Application Support/Steam/steamapps/common/RimWorld"}
REAL_MANAGED="$REAL_RIMWORLD/RimWorld.app/Contents/MacOS"
# Tidied as cd gives it, as the runner tidies RIMWORLD_DIR and WORKSHOP_DIR: TMPDIR can end with a slash, which would
# leave two in the paths the cases expect, and none in those the runner prints.
WORK=$(cd "$(mktemp -d "${TMPDIR:-/tmp}/moreorlessrebuff-runner-tests.XXXXXX")" && pwd)
trap 'rm -rf "$WORK"' EXIT

[ -f "$REAL_MANAGED/Assembly-CSharp.dll" ] || { echo "RimWorld 1.7 wasn't found at $REAL_RIMWORLD; set RIMWORLD_DIR." >&2; exit 2; }
# The runner refuses to start while RimWorld runs, which would fail every case here.
if pgrep -x RimWorld >/dev/null; then
  echo "RimWorld is running; quit it first." >&2
  exit 2
fi
python3 -c 'import sys; sys.exit(sys.version_info < (3, 11))' ||
  { echo "Python 3.11 or later is needed, for Tests/Release/release.py." >&2; exit 2; }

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

# check runs these, which shellcheck doesn't see.
# shellcheck disable=SC2329
same() { [ "$1" = "$2" ]; }
# shellcheck disable=SC2329
has_line() { grep -q -x -F -e "$2" <"$1"; }
# shellcheck disable=SC2329
has_text() { grep -q -F -e "$2" <"$1"; }
# The names of those of the paths given that exist, each followed by a space.
listing() {
  local f
  for f in "$@"; do
    if [ -e "$f" ]; then
      printf '%s ' "${f##*/}"
    fi
  done
}
# shellcheck disable=SC2329
has_match() { grep -q -x -E -e "$2" <"$1"; }
# shellcheck disable=SC2329
none_exist() {
  local f
  for f in "$@"; do
    [ ! -e "$f" ] || return 1
  done
}
# shellcheck disable=SC2329
files_exist() {
  local f
  for f in "$@"; do
    [ -f "$f" ] || return 1
  done
}
# The number of lines in a file.
lines() { wc -l <"$1" | tr -d ' '; }

DLCS="Royalty Ideology Biotech Anomaly Odyssey"
# The mods a configuration's ModsConfig.xml starts with: the game, and for all its expansions.
CORE="ludeon.rimworld"
ALL="ludeon.rimworld,ludeon.rimworld.royalty,ludeon.rimworld.ideology,ludeon.rimworld.biotech,ludeon.rimworld.anomaly,ludeon.rimworld.odyssey"
# The mod and the harness, as the stand-in logs them.
BASE="githubcreaker.moreorlessrebuff,mlrtest.harness"

# A fresh case: a throwaway install whose game is the stand-in, in 1.7.5031's layout, with the game's Data folder, every
# expansion and a Mods folder in RimWorld.app. Mods holds another copy of the mod, which the runner must move aside and
# back. Beside RimWorld.app is the Mods folder the game read before 1.7.5031, with another copy of the mod, which the
# runner must leave alone. The install is in a steamapps folder, as in a Steam library, with Steam's record of it, its
# Version.txt, and an empty Workshop folder. Also a log folder with both logs, and a tests' folder. Sets the paths below.
setup() {
  area="$WORK/$1"
  steamapps="$area/steamapps"
  install="$steamapps/common/RimWorld"
  workshop="$steamapps/workshop/content/294100"
  tested_mods="$area/tested-mods.tsv"
  app="$install/RimWorld.app"
  mods="$app/Mods"
  old_mods="$install/Mods"
  logs="$area/logs"
  tests="$area/tests"
  behaviors="$area/behaviors"
  trace="$area/trace"
  out="$area/out"
  local managed="$app/Contents/MacOS" dlc
  mkdir -p "$managed" "$mods/MoreOrLessRebuff/About" "$old_mods/MoreOrLessRebuff/About" "$app/Data/Core" "$logs" "$tests" \
    "$workshop"
  for dlc in $DLCS; do
    mkdir -p "$app/Data/$dlc"
  done
  printf '1.7.9999 rev1\r\n' >"$app/Version.txt"
  game_record 1234567
  ln -s "$REAL_MANAGED"/*.dll "$managed/"
  cp "$ROOT/Tests/Runner/fake-rimworld.sh" "$managed/RimWorld"
  printf '<ModMetaData>\n  <packageId>githubcreaker.MoreOrLessRebuff</packageId>\n</ModMetaData>\n' \
    >"$mods/MoreOrLessRebuff/About/About.xml"
  cp "$mods/MoreOrLessRebuff/About/About.xml" "$old_mods/MoreOrLessRebuff/About/About.xml"
  echo "the player's log" >"$logs/Player.log"
  echo "the player's previous log" >"$logs/Player-prev.log"
  : >"$behaviors"
  : >"$trace"
}

# Steam's record of the case's install, as Steam writes it in the steamapps folder, with build ID $1, installed at
# 1700000000 (2023-11-14 22:13 UTC).
game_record() {
  printf '"AppState"\n{\n\t"appid"\t\t"294100"\n\t"LastUpdated"\t\t"1700000000"\n\t"buildid"\t\t"%s"\n}\n' "$1" \
    >"$steamapps/appmanifest_294100.acf"
}

# Runs the runner on the case's install, with a timeout of 3 seconds for each launch, and the harness's 120 to start;
# START and TIMEOUT give others. Its output goes to $out and its exit status to $status. The versions last tested are in
# the case's own tested-mods.tsv, never the repository's.
runner() {
  status=0
  RIMWORLD_DIR="$install" WORKSHOP_DIR="$workshop" MLR_TESTED_MODS="$tested_mods" LOG_DIR="$logs" MLR_TEST_DIR="$tests" \
    MLR_TEST_TIMEOUT="${TIMEOUT:-3}" \
    MLR_TEST_START_TIMEOUT="${START:-120}" FAKE_BEHAVIORS="$behaviors" FAKE_TRACE="$trace" FAKE_LOG_DIR="$logs" \
    "$RUNNER" "$@" >"$out" 2>&1 </dev/null || status=$?
}

# The trace line of a launch, by its scenario and configuration.
traced() { grep -E "^$1 config=$2 " "$trace" || true; }

# The row of outcomes.tsv in folder $1 for a configuration and a scenario, its fields separated by "|".
outcome() { awk -F '\t' -v c="$2" -v s="$3" '$1 == c && $2 == s { $1 = $1; print }' OFS='|' "$1/results/outcomes.tsv" 2>/dev/null || true; }

# What the runner must have put back or removed once it has ended, however it ended: the player's logs, and its locks
# and the logs' backup; check_put_back adds the mods.
check_logs_back() {
  check "$1: the player's logs are back" "$(cat "$logs/Player.log" "$logs/Player-prev.log" 2>&1 | tr '\n' '|')" \
    same "$(cat "$logs/Player.log" "$logs/Player-prev.log" 2>/dev/null)" "the player's log
the player's previous log"
}
check_locks_gone() {
  local left=("$install/.mlrtest-lock" "$logs/.mlrtest-lock" "$tests/.mlrtest-lock" "$tests/log-backup")
  check "$1: its locks and log backup are gone" "$(listing "${left[@]}")" none_exist "${left[@]}"
}
check_put_back() {
  local case=$1
  check_logs_back "$case"
  check "$case: the copy of the mod it moved aside is back" "$(listing "$mods"/*)" \
    test -f "$mods/MoreOrLessRebuff/About/About.xml"
  check "$case: its own copies are gone" "$(listing "$mods"/*)" \
    same "$(listing "$mods"/*)" "MoreOrLessRebuff "
  check "$case: the old Mods folder beside RimWorld.app is as it was" "$(listing "$old_mods"/*)" \
    same "$(listing "$old_mods"/* "$old_mods/MoreOrLessRebuff/About"/*)" "MoreOrLessRebuff About.xml "
  check_locks_gone "$case"
  check "$case: its parking folder is gone" "left" none_exist "$tests/parked-mods"
}

# 1. A whole run of one configuration, each scenario's log of another kind.
echo "== logs"
setup logs
cat >"$behaviors" <<'EOF'
reload fail
language error
german early-error
addon stale-log
addon-off exit-status
addon-on zero-checks
addon-language hang
addon-last no-result
addon-last-off no-log
remove no-marker-error
restore no-marker
save skip
EOF
runner --headless --config core
check "logs: the runner exits with 1" "status $status" same "$status" 1
expect() { check "logs: $1" "not in the output" has_line "$out" "$2"; }
expect "a pass is PASSED" "PASSED core: main: scenario=main checks=1 failed=0 errors=0"
expect "a failed check is printed" "  FAIL a check (what went wrong)"
expect "a RESULT FAIL fails the scenario" "FAILED core: reload: RESULT FAIL scenario=reload checks=1 failed=1 errors=0"
expect "an error record fails it" "FAILED core: language: 1 error record(s) in the log"
expect "an engine error before the game started is reported" "note: 1 error record(s) from the engine before the game started, not counted"
expect "and doesn't fail it" "PASSED core: german: scenario=german checks=1 failed=0 errors=0"
expect "a log from another launch fails it" "FAILED core: addon: the log isn't from this launch"
expect "a nonzero exit status fails it, which builds on a failure" "FAILED core: addon-off: the game exited with status 3; it builds on addon, which failed"
expect "no checks fails it" "FAILED core: addon-on: no checks ran; it builds on addon-off, which failed"
expect "a game that doesn't end is stopped, and fails it" "FAILED core: addon-language: the game was stopped after 3s; it builds on addon-on, which failed"
expect "no RESULT line fails it" "FAILED core: addon-last: no RESULT line"
expect "no log fails it" "FAILED core: addon-last-off: the log isn't from this launch; no RESULT line; it builds on addon-last, which failed"
expect "an error in a log without the command line fails it" "FAILED core: remove: 1 error record(s) in the log"
expect "a log without the command line and with no error passes" "PASSED core: restore: scenario=restore checks=1 failed=0 errors=0"
expect "a skipped check is printed" "  SKIP the settings window checks: a headless game draws no UI"
expect "a scenario after a failed one passes on its own" "PASSED core: addon-last-on: scenario=addon-on checks=1 failed=0 errors=0"
expect "another copy of the mod is moved aside" "Moving Mods/MoreOrLessRebuff aside for the run; it goes back afterwards"
check "logs: the summary lists a failure with its reasons" "not in the output" has_match "$out" \
  '  core: addon-off FAILED in [0-9]+ s \(the game exited with status 3; it builds on addon, which failed\)'
check "logs: and a pass" "not in the output" has_match "$out" '  core: main passed in [0-9]+ s'

# Each launch: whether the game starts a colony (-quicktest), the mods and their order in ModsConfig.xml, the
# harness's scenario, the add-on's order and the screenshots' folder, and the settings file it starts with. With
# --headless, the engine gets no WAYLITH_BACKEND, and WAYLITH_FATAL_ERROR_DIALOG=0. No -mod=, which would load every
# expansion.
launch() {
  local name=$1 settings=$2 quicktest=$3 mod_list=$4 scenario=$5 extra=$6 line
  line=$(traced "$name" core)
  local ok=1 detail="$line"
  case "$line" in "$name config=core settings=$settings backend=unset dialog=0 mods=$CORE,$mod_list args="*) ;; *) ok=0 ;; esac
  case "$line" in *" -quicktest "* | *"args=-quicktest "*) [ "$quicktest" = yes ] || ok=0 ;; *) [ "$quicktest" = no ] || ok=0 ;; esac
  case "$line" in *" -mlrtest=$scenario "*) ;; *) ok=0 ;; esac
  case "$line" in *"-mod="*) ok=0 ;; esac
  case "$extra" in
    last) case "$line" in *" -mlrtestaddon=last"*) ;; *) ok=0 ;; esac
      case "$line" in *"-mlrtestshots="*) ok=0 ;; esac ;;
    *) case "$line" in *"-mlrtestaddon="*) ok=0 ;; esac
      case "$line" in *" -mlrtestshots=$tests/results/core") ;; *) ok=0 ;; esac ;;
  esac
  check "launch of $name: settings from $settings, -quicktest $quicktest, mods $mod_list" "$detail" same "$ok" 1
}
launch main none yes "$BASE" main first
launch reload main yes "$BASE" reload first
launch language main no "$BASE" language first
launch german main no "$BASE" german first
launch addon main yes "mlrtest.addon,$BASE" addon first
launch addon-off addon yes "$BASE" addon-off first
launch addon-on addon-off yes "mlrtest.addon,$BASE" addon-on first
launch addon-language addon-on no "mlrtest.addon,$BASE" addon-language first
launch addon-last main yes "$BASE,mlrtest.addon" addon last
launch addon-last-off addon-last yes "$BASE" addon-off last
launch addon-last-on addon-last-off yes "$BASE,mlrtest.addon" addon-on last
launch addon-last-language addon-last-on no "$BASE,mlrtest.addon" addon-language last
launch remove main yes "$BASE,mlrtest.remover" remove first
launch restore remove yes "$BASE" restore first
launch save none yes "$BASE" save first
launch load save no "$BASE" load first
check "logs: one launch for each scenario" "$(lines "$trace") launches" same "$(lines "$trace")" 16
check "logs: the save-data folder and the settings files' folder have their marks" "$(listing "$tests"/*/.mlrtest-*)" \
  files_exist "$tests/savedata/.mlrtest-savedata" "$tests/settings-left/.mlrtest-settings-left"
check "logs: each launch's log is kept" "$(listing "$tests/results/core"/player-*.log)" \
  files_exist "$tests/results/core/player-main.log" "$tests/results/core/player-load.log"

# outcomes.tsv: its first line as release.py reads it, and a row for each launch.
header=$(python3 -c 'import sys; sys.path.insert(0, sys.argv[1]); import release; print(release.OUTCOMES_HEADER)' \
  "$ROOT/Tests/Release")
check "logs: outcomes.tsv starts with the line release.py reads" "$(head -n 1 "$tests/results/outcomes.tsv" 2>&1)" \
  same "$(head -n 1 "$tests/results/outcomes.tsv" 2>/dev/null)" "$header"
check "logs: and has a row for each launch" "$(lines "$tests/results/outcomes.tsv") lines" \
  same "$(lines "$tests/results/outcomes.tsv")" 17
row() { check "logs: outcomes.tsv: $1" "$(outcome "$tests" core "$2")" same "$(outcome "$tests" core "$2")" "$3"; }
row "a pass" main "core|main|PASSED|1|0|$CORE,$BASE||"
row "a failure, with its reason" reload "core|reload|FAILED|1|0|$CORE,$BASE||RESULT FAIL scenario=reload checks=1 failed=1 errors=0"
row "an engine error before the game started" german "core|german|PASSED|1|1|$CORE,$BASE||"
row "a log from another launch" addon "core|addon|FAILED|1|0|||the log isn't from this launch"
row "a skipped check, by the words before its colon" save "core|save|PASSED|1|0|$CORE,$BASE|the settings window checks|"
check_put_back logs

# 2. A log folder with no Player-prev.log: the runner deletes the one the game made.
echo "== no previous log"
setup no-prev-log
rm "$logs/Player-prev.log"
runner --headless --config core
check "no previous log: the runner passes" "status $status" same "$status" 0
check "no previous log: the player's log is back and no Player-prev.log is left" "$(listing "$logs"/*)" \
  same "$(cat "$logs/Player.log"; listing "$logs"/*)" "the player's log
Player.log "
# The folders that run left are marked as the tests' own, so the next run deletes them and passes.
runner --headless --config core
check "no previous log: a second run in the same tests' folder passes" "status $status" same "$status" 0

# 3. Stops before changing anything: a lock another run holds, one a run that didn't finish left, and the copies and
# backups such a run leaves. Options after the message go to the runner, which otherwise runs with --headless.
stops() {
  local case=$1 message=$2 before
  shift 2
  before=$(cat "$logs/Player.log"; listing "$mods"/*)
  if [ $# -eq 0 ]; then
    set -- --headless
  fi
  runner "$@"
  check "$case: the runner stops with 2" "status $status" same "$status" 2
  check "$case: it says why" "$(cat "$out")" has_text "$out" "$message"
  check "$case: it launched nothing" "$(cat "$trace")" same "$(cat "$trace")" ""
  check "$case: it left the logs and the moved-aside copy alone" "$(listing "$mods"/*)" \
    same "$(cat "$logs/Player.log"; listing "$mods"/*)" "$before"
}
echo "== locks and leftovers"
# The second of the runner's three locks, so it has taken the first.
setup live-lock
mkdir "$logs/.mlrtest-lock"
echo "$$" >"$logs/.mlrtest-lock/pid"
stops "another run's lock" "another run of the tests (process $$) is using this install"
check "another run's lock: it stays" "gone" test -f "$logs/.mlrtest-lock/pid"
check "another run's lock: the runner's own lock is released" "left" none_exist "$install/.mlrtest-lock" "$tests/.mlrtest-lock"

setup stale-lock
sh -c 'exit 0' &
dead=$!
wait "$dead"
mkdir "$tests/.mlrtest-lock"
echo "$dead" >"$tests/.mlrtest-lock/pid"
stops "a lock left behind" "a run that didn't finish left it (process $dead, no longer running)"
check "a lock left behind: the runner's own locks are released" "left" none_exist "$install/.mlrtest-lock" "$logs/.mlrtest-lock"

setup leftover-copy
mkdir -p "$mods/MLRTest_Harness"
stops "a copy left behind" "MLRTest_Harness is left from a run that didn't finish"
check "a copy left behind: it stays" "gone" test -d "$mods/MLRTest_Harness"
check "a copy left behind: the locks are released" "left" none_exist "$install/.mlrtest-lock" "$logs/.mlrtest-lock" "$tests/.mlrtest-lock"

setup leftover-backup
mkdir -p "$tests/log-backup"
stops "a log backup left behind" "log-backup holds RimWorld's logs from a run that didn't finish"

setup leftover-parked
mkdir -p "$tests/parked-mods"
stops "parked mods left behind" "parked-mods holds mods moved out of"

# The same with a symbolic link that points nowhere at each of those paths, which a check with -e alone misses, and
# which the cleanup would then delete.
setup dangling-copy
ln -s Nowhere "$mods/MLRTest_MoreOrLessRebuff"
stops "a link to nowhere at a copy's path" "MLRTest_MoreOrLessRebuff is left from a run that didn't finish"
check "a link to nowhere at a copy's path: it stays" "gone" test -L "$mods/MLRTest_MoreOrLessRebuff"

setup dangling-backup
ln -s Nowhere "$tests/log-backup"
stops "a link to nowhere at the log backup's path" "log-backup holds RimWorld's logs from a run that didn't finish"
check "a link to nowhere at the log backup's path: it stays" "gone" test -L "$tests/log-backup"

setup dangling-parked
ln -s Nowhere "$tests/parked-mods"
stops "a link to nowhere at the parking folder's path" "parked-mods holds mods moved out of"
check "a link to nowhere at the parking folder's path: it stays" "gone" test -L "$tests/parked-mods"

# A save-data or settings files' folder without the mark the runner gives its own, as a folder that MLR_TEST_DIR names
# could already hold: the runner would delete it.
setup unmarked-savedata
mkdir -p "$tests/savedata/Config"
echo "someone else's file" >"$tests/savedata/Config/Prefs.xml"
before=$(ls -AR "$tests/savedata"; cat "$tests/savedata/Config/Prefs.xml")
stops "an unmarked save-data folder" "savedata isn't a save-data folder these tests made"
check "an unmarked save-data folder: it is as it was" "$(ls -AR "$tests/savedata")" \
  same "$(ls -AR "$tests/savedata"; cat "$tests/savedata/Config/Prefs.xml")" "$before"

setup unmarked-settings-left
mkdir -p "$tests/settings-left"
echo "someone else's file" >"$tests/settings-left/main.xml"
before=$(ls -AR "$tests/settings-left"; cat "$tests/settings-left/main.xml")
stops "an unmarked settings files' folder" "settings-left isn't a folder of settings files these tests made"
check "an unmarked settings files' folder: it is as it was" "$(ls -AR "$tests/settings-left")" \
  same "$(ls -AR "$tests/settings-left"; cat "$tests/settings-left/main.xml")" "$before"

# An install from before 1.7.5031, whose Data and Mods folders are beside RimWorld.app: the game would read no mod
# from RimWorld.app/Mods, so the runner stops and says which version it needs.
setup old-layout
mv "$app/Data" "$install/Data"
stops "no Data folder in RimWorld.app" "run.sh needs RimWorld 1.7.5031 or later, which keeps it in RimWorld.app"
setup no-mods-folder
rm -rf "$mods"
stops "no Mods folder in RimWorld.app" "run.sh needs RimWorld 1.7.5031 or later, which makes it there when started once"

# Options the runner can't take.
setup bad-config
stops "an unknown configuration" "--config needs one of: core all" --config nope
setup twice-config
stops "a configuration given twice" "--config core is given twice" --config core --config core
setup bad-start-timeout
START=soon stops "a start timeout that isn't a number" "MLR_TEST_START_TIMEOUT is soon, not a number of seconds"

# 4. Interrupted, as Ctrl-C does, while the game runs: the runner and the game, in a process group of their own, get
# SIGINT, and the runner still puts everything back.
echo "== interrupted"
setup interrupted
echo "main hang" >"$behaviors"
set -m
RIMWORLD_DIR="$install" WORKSHOP_DIR="$workshop" MLR_TESTED_MODS="$tested_mods" LOG_DIR="$logs" MLR_TEST_DIR="$tests" \
  MLR_TEST_TIMEOUT=60 FAKE_BEHAVIORS="$behaviors" FAKE_TRACE="$trace" FAKE_LOG_DIR="$logs" \
  "$RUNNER" --headless --config core >"$out" 2>&1 </dev/null &
pid=$!
set +m
# The build comes first, which can take a minute.
for _ in $(seq 1 240); do
  [ -s "$trace" ] && break
  sleep 0.5
done
sleep 1
kill -INT -- "-$pid" 2>/dev/null || true
status=0
wait "$pid" || status=$?
check "interrupted: the game was running" "$(cat "$trace")" has_text "$trace" "main config=core settings=none"
check "interrupted: the runner exits with 130" "status $status" same "$status" 130
check_put_back interrupted

# 5. Only a mod's own packageId counts: an add-on that names the mod as a dependency stays in Mods, and a copy whose
# packageId is in another case, or on a line of its own, goes aside. A copy of the mod that is a relative link goes
# aside and back as the same link, though in the parking folder its target can't be found.
echo "== other mods in Mods"
setup other-mods
mkdir -p "$mods/MoreOrLessRebuff-AddOn/About" "$mods/MoreOrLessRebuff-Wrapped/About" "$install/source/MoreOrLessRebuff/About"
cat >"$mods/MoreOrLessRebuff-AddOn/About/About.xml" <<'EOF'
<ModMetaData>
  <packageId>someone.MoreOrLessRebuffAddOn</packageId>
  <modDependencies>
    <li>
      <packageId>githubcreaker.MoreOrLessRebuff</packageId>
      <displayName>More or Less Rebuff</displayName>
    </li>
  </modDependencies>
</ModMetaData>
EOF
# Another case, and spaces around it, which the game ignores too.
printf '<ModMetaData>\n  <packageId>\n    GithubCreaker.MoreOrLessRebuff\n  </packageId>\n</ModMetaData>\n' \
  >"$mods/MoreOrLessRebuff-Wrapped/About/About.xml"
printf '<ModMetaData>\n  <packageId>githubcreaker.moreorlessrebuff</packageId>\n</ModMetaData>\n' \
  >"$install/source/MoreOrLessRebuff/About/About.xml"
# Found from Mods, as $install/source/MoreOrLessRebuff, but not from the parking folder, where it would be in $tests.
ln -s ../../source/MoreOrLessRebuff "$mods/MoreOrLessRebuff-Linked"
runner --headless --config core
check "other mods: the runner passes" "status $status" same "$status" 0
check "other mods: the copy of the mod that is a link is moved aside" "not in the output" has_line "$out" \
  "Moving Mods/MoreOrLessRebuff-Linked aside for the run; it goes back afterwards"
check "other mods: so is the one whose packageId is on a line of its own" "not in the output" has_line "$out" \
  "Moving Mods/MoreOrLessRebuff-Wrapped aside for the run; it goes back afterwards"
check "other mods: the add-on that depends on the mod isn't" "$(grep -F 'Moving Mods/' "$out" | tr '\n' '|')" \
  same "$(grep -c -F 'Moving Mods/MoreOrLessRebuff-AddOn' "$out")" 0
check "other mods: the add-on is in Mods as it was" "$(listing "$mods"/*)" \
  has_text "$mods/MoreOrLessRebuff-AddOn/About/About.xml" "<packageId>someone.MoreOrLessRebuffAddOn</packageId>"
check "other mods: the link is back, to the same target" "$(readlink "$mods/MoreOrLessRebuff-Linked" 2>&1)" \
  same "$(readlink "$mods/MoreOrLessRebuff-Linked")" "../../source/MoreOrLessRebuff"
check "other mods: so are the other copies of the mod, and nothing else" "$(listing "$mods"/*)" \
  same "$(listing "$mods"/*)" "MoreOrLessRebuff MoreOrLessRebuff-AddOn MoreOrLessRebuff-Linked MoreOrLessRebuff-Wrapped "
check "other mods: the copy in the old Mods folder isn't moved" "$(grep -F 'Moving Mods/' "$out" | tr '\n' '|')" \
  test -f "$old_mods/MoreOrLessRebuff/About/About.xml"
check_logs_back "other mods"
check_locks_gone "other mods"
check "other mods: its parking folder is gone" "left" none_exist "$tests/parked-mods"

# 6. A mod moved aside that can't go back, as a folder of its name is in Mods by then: the run fails, and says where
# the mod is, which stays there.
echo "== a mod that can't go back"
setup blocked
echo "main block-parked" >"$behaviors"
runner --headless --config core
check "blocked: the runner exits with 1" "status $status" same "$status" 1
check "blocked: it says where the mod is" "$(cat "$out")" has_text "$out" \
  "couldn't move every mod back to $mods; the rest are in $tests/parked-mods. Move them back, then delete it."
check "blocked: the mod is still in parked-mods" "$(listing "$tests/parked-mods"/*)" \
  test -f "$tests/parked-mods/MoreOrLessRebuff/About/About.xml"
check "blocked: the folder in its place is left alone, and the runner's own copies are gone" \
  "$(listing "$mods"/* "$mods/MoreOrLessRebuff"/*)" \
  same "$(listing "$mods"/* "$mods/MoreOrLessRebuff"/*)" "MoreOrLessRebuff "
check_logs_back blocked
check_locks_gone blocked

# 7. Every mod went back, but the parking folder holds something else: the run fails, and leaves it.
echo "== something else in parked-mods"
setup stray-file
echo "main add-to-parked" >"$behaviors"
runner --headless --config core
check "stray file: the runner exits with 1" "status $status" same "$status" 1
check "stray file: it says why" "$(cat "$out")" has_text "$out" "$tests/parked-mods isn't empty; check it, then delete it"
check "stray file: parked-mods is left with only that file" "$(listing "$tests/parked-mods"/*)" \
  same "$(listing "$tests/parked-mods"/*)" "stray-file "
check "stray file: the copy of the mod is back, and the runner's own copies are gone" "$(listing "$mods"/*)" \
  same "$(listing "$mods"/*)" "MoreOrLessRebuff "
check_logs_back "stray file"
check_locks_gone "stray file"

# 8. How the game is drawn: offscreen by default, through the engine's WAYLITH_BACKEND, in a window with --window, and
# not at all with --headless (-Headless). WAYLITH_FATAL_ERROR_DIALOG=0 each way. A WAYLITH_BACKEND of the caller's,
# here one that asks for a window, never reaches the game.
echo "== display"
display() {
  local case=$1 option=$2 backend=$3 headless=$4 wrong
  setup "display-$case"
  WAYLITH_BACKEND=macos runner ${option:+"$option"} --config core
  check "display $case: the runner passes" "status $status" same "$status" 0
  wrong=$(grep -v -E "^[a-z-]+ config=core settings=[a-z-]+ backend=$backend dialog=0 mods=" "$trace" || true)
  check "display $case: every launch has backend=$backend and dialog=0" "$wrong" same "$wrong" ""
  wrong=$(grep -c -e " -Headless " "$trace" || true)
  check "display $case: -Headless in $headless of 16 launches" "$wrong" same "$wrong" "$headless"
  check "display $case: 16 launches" "$(lines "$trace")" same "$(lines "$trace")" 16
}
display default "" offscreen 0
display window --window unset 0
display headless --headless unset 16
setup display-both
stops "display both: --window with --headless" "give only one of --window and --headless" --window --headless

# 9. The configurations: by default core, with no expansion, then all, with every one, each from a fresh save-data
# folder, so that main starts with no settings file in each. One whose expansions aren't installed isn't run, and fails
# the run.
echo "== configurations"
setup configs
runner --headless
check "configurations: the runner passes" "status $status" same "$status" 0
check "configurations: 32 launches" "$(lines "$trace")" same "$(lines "$trace")" 32
check "configurations: core first" "$(head -n 1 "$trace")" has_text <(head -n 1 "$trace") "main config=core "
check "configurations: core loads no expansion" "$(traced addon core)" \
  has_text <(traced addon core) " mods=$CORE,mlrtest.addon,$BASE args="
check "configurations: all loads every expansion, in their order" "$(traced addon all)" \
  has_text <(traced addon all) " mods=$ALL,mlrtest.addon,$BASE args="
check "configurations: all's main starts with no settings file" "$(traced main all)" \
  has_text <(traced main all) "main config=all settings=none "
check "configurations: and its reload with all's main's" "$(traced reload all)" \
  has_text <(traced reload all) "reload config=all settings=main "
check "configurations: a row for each launch" "$(lines "$tests/results/outcomes.tsv") lines" \
  same "$(lines "$tests/results/outcomes.tsv")" 33
check "configurations: with the expansions among the mods" "$(outcome "$tests" all main)" \
  same "$(outcome "$tests" all main)" "all|main|PASSED|1|0|$ALL,$BASE||"
check "configurations: each one's logs in its own folder" "$(listing "$tests/results"/*)" \
  files_exist "$tests/results/core/player-load.log" "$tests/results/all/player-load.log"

setup not-installed
rm -rf "$app/Data/Biotech"
runner --headless --config all --config core
check "not installed: the runner exits with 1" "status $status" same "$status" 1
check "not installed: it says why" "not in the output" has_line "$out" \
  "=== all: not run, as these expansions aren't installed: Biotech"
check "not installed: it runs the other" "$(lines "$trace") launches" same "$(lines "$trace")" 16
check "not installed: outcomes.tsv has a NOT RUN row for it" "$(outcome "$tests" all '*')" \
  same "$(outcome "$tests" all '*')" "all|*|NOT RUN|||||not installed: Biotech"

# 10. The harness's start line: the mods the game runs, as the run asked and in its order, and the mod's DLL from the
# test copy.
echo "== start line"
setup start-line
cat >"$behaviors" <<'EOF'
reload drop-mod
language swap-mods
german other-dll
addon cr-start
EOF
runner --headless --config core
check "start line: the runner exits with 1" "status $status" same "$status" 1
expect() { check "start line: $1" "not in the output" has_line "$out" "$2"; }
expect "a mod the game didn't load fails the launch" \
  "FAILED core: reload: active mods githubcreaker.moreorlessrebuff,ludeon.rimworld, not the githubcreaker.moreorlessrebuff,ludeon.rimworld,mlrtest.harness asked for"
expect "so does another order" \
  "FAILED core: language: the mods loaded in the order mlrtest.harness,githubcreaker.moreorlessrebuff, not githubcreaker.moreorlessrebuff,mlrtest.harness as asked"
expect "and a DLL loaded from elsewhere" \
  "FAILED core: german: More or Less Rebuff was loaded from /elsewhere/MoreOrLessRebuff.dll, not $mods/MLRTest_MoreOrLessRebuff/1.7/Assemblies/MoreOrLessRebuff.dll"
expect "a launch with the test copy's DLL passes" "PASSED core: main: scenario=main checks=1 failed=0 errors=0"
expect "so does one whose start line ends with a carriage return" \
  "PASSED core: addon: scenario=addon checks=1 failed=0 errors=0"

# 11. A launch that can't pass is stopped early: one whose mod list lacks the harness, at once, and one whose harness
# hasn't started within MLR_TEST_START_TIMEOUT. Errors the game logs as it is stopped aren't counted. Until a launch of
# the run has started the harness, one that doesn't stops the whole run with 2, as every later launch would fail too.
echo "== stopped early"
setup stopped-early
cat >"$behaviors" <<'EOF'
reload no-harness
language no-start
EOF
START=6 TIMEOUT=60 runner --headless --config core
check "stopped early: the runner exits with 1" "status $status" same "$status" 1
expect() { check "stopped early: $1" "not in the output" has_line "$out" "$2"; }
expect "a launch whose mod list lacks the harness is stopped, and fails" \
  "FAILED core: reload: the harness didn't start; stopped early, as the game loaded ludeon.rimworld, githubcreaker.moreorlessrebuff, without mlrtest.harness; no RESULT line"
expect "so is one whose harness doesn't start in time" \
  "FAILED core: language: the harness didn't start; stopped early, as the harness didn't start within 6 s; no RESULT line"
check "stopped early: the one without the harness, before the start timeout" "not in the output" has_match "$out" \
  '  core: reload FAILED in [0-5] s .*'
check "stopped early: every launch ran" "$(lines "$trace") launches" same "$(lines "$trace")" 16
check_put_back "stopped early"

setup first-launch
echo "main no-start" >"$behaviors"
START=4 TIMEOUT=60 runner --headless --config core
check "first launch: the runner stops with 2" "status $status" same "$status" 2
check "first launch: it says why" "$(cat "$out")" has_text "$out" "the harness didn't start in the run's first launch, so the run stopped there"
check "first launch: it launched nothing more" "$(lines "$trace") launches" same "$(lines "$trace")" 1
check "first launch: outcomes.tsv has the launch's row" "$(outcome "$tests" core main)" \
  same "$(outcome "$tests" core main)" "core|main|FAILED||0|||the harness didn't start; stopped early, as the harness didn't start within 4 s; no RESULT line"
check_put_back "first launch"

# 12. A package, as release.py qualifies one: the run tests that folder, checked against its inventory, written by
# release.py's own code, before anything else, before each launch and after the last, and keeps its work in --work.
echo "== package"
# Makes a package of the mod folder, as built, in $area/package, and its inventory in $area/inventory.txt.
make_package() {
  rsync -a --exclude .DS_Store "$ROOT/More or Less Rebuff/" "$area/package/"
  write_inventory
}
# The package's inventory as release.py writes it.
package_inventory() {
  python3 -c 'import sys; sys.path.insert(0, sys.argv[1]); import release
from pathlib import Path
print(release.folder_inventory(Path(sys.argv[2])), end="")' "$ROOT/Tests/Release" "$area/package"
}
write_inventory() { package_inventory >"$area/inventory.txt"; }
setup package
make_package
runner --package "$area/package" --inventory "$area/inventory.txt" --work "$area/work" --config core
check "package: the runner passes" "status $status" same "$status" 0
check "package: its outcomes are in the work folder" "$(listing "$area/work/results"/* "$tests"/*)" \
  test -f "$area/work/results/outcomes.tsv"
check "package: and nothing is in the default one" "$(listing "$tests"/*)" none_exist "$tests/results" "$tests/savedata"
check "package: 16 launches, each PASSED" "$(cut -f 3 "$area/work/results/outcomes.tsv" | sort | uniq -c | tr '\n' '|')" \
  same "$(tail -n +2 "$area/work/results/outcomes.tsv" | cut -f 3 | sort | uniq -c | tr -s ' ')" " 16 PASSED"
check "package: the package is as it was" "changed" same "$(package_inventory)" "$(cat "$area/inventory.txt")"
check_put_back package
check "package: the work folder's lock and log backup are gone" "$(listing "$area/work"/.mlrtest-lock "$area/work/log-backup")" \
  none_exist "$area/work/.mlrtest-lock" "$area/work/log-backup"

setup package-changed
make_package
echo "reload change-copy" >"$behaviors"
runner --package "$area/package" --inventory "$area/inventory.txt" --work "$area/work" --config core
check "copy changed: the runner exits with 1" "status $status" same "$status" 1
check "copy changed: the launch after the change fails" "not in the output" has_line "$out" \
  "FAILED core: language: the copy of More or Less Rebuff in Mods isn't the package's"
check "copy changed: the launch that made it passed" "not in the output" has_line "$out" \
  "PASSED core: reload: scenario=reload checks=1 failed=0 errors=0"
check "copy changed: so does the check after the last launch" "not in the output" has_line "$out" \
  "  After the last launch, the copy of More or Less Rebuff in Mods wasn't the package's."

setup package-extra-file
make_package
echo stray >"$area/package/stray.txt"
stops "a package that isn't its inventory's" "package isn't the package its inventory" \
  --package "$area/package" --inventory "$area/inventory.txt" --config core

setup package-other-dll
make_package
printf '\0' >>"$area/package/1.7/Assemblies/MoreOrLessRebuff.dll"
write_inventory
stops "a package whose DLL isn't the one built here" "isn't the package's" \
  --package "$area/package" --inventory "$area/inventory.txt" --config core
check "a package whose DLL isn't the one built here: it says to build it from this commit" "$(cat "$out")" \
  has_text "$out" "build the package from this commit"

setup package-alone
make_package
stops "--package without --inventory" "--package and --inventory go together" --package "$area/package" --config core

# 13. Other mods, as release.py gives a group's Workshop items: each copied into Mods and loaded before the mod, and the
# add-on where it comes first, in the order given. A local copy of one, with its packageId, goes aside for the run.
echo "== other mods given"
setup with-mod
mkdir -p "$area/one/About" "$area/two/About" "$mods/OneLocal/About"
printf '<ModMetaData>\n  <packageId>someone.ModOne</packageId>\n</ModMetaData>\n' >"$area/one/About/About.xml"
echo 1234 >"$area/one/About/PublishedFileId.txt"
printf '<ModMetaData>\n  <packageId>someone.modtwo</packageId>\n</ModMetaData>\n' >"$area/two/About/About.xml"
cp "$area/one/About/About.xml" "$mods/OneLocal/About/About.xml"
runner --headless --config core --with-mod "$area/one" --with-mod "$area/two"
check "with mods: the runner passes" "status $status" same "$status" 0
check "with mods: they load before the mod" "$(traced main core)" \
  has_text <(traced main core) " mods=$CORE,someone.modone,someone.modtwo,$BASE args="
check "with mods: and before the add-on" "$(traced addon core)" \
  has_text <(traced addon core) " mods=$CORE,someone.modone,someone.modtwo,mlrtest.addon,$BASE args="
check "with mods: a local copy of one is moved aside" "not in the output" has_line "$out" \
  "Moving Mods/OneLocal aside for the run; it goes back afterwards"
check "with mods: it is back, and the run's copies are gone" "$(listing "$mods"/*)" \
  same "$(listing "$mods"/*)" "MoreOrLessRebuff OneLocal "
check "with mods: outcomes.tsv lists them" "$(outcome "$tests" core main)" \
  same "$(outcome "$tests" core main)" "core|main|PASSED|1|0|$CORE,someone.modone,someone.modtwo,$BASE||"

setup with-the-mod
mkdir -p "$area/same/About"
cp "$mods/MoreOrLessRebuff/About/About.xml" "$area/same/About/About.xml"
stops "--with-mod with the mod itself" "the tests already load githubcreaker.MoreOrLessRebuff" --with-mod "$area/same"
# An expansion, which --config picks: a copy in Mods would load it in core too.
mkdir -p "$area/royalty/About"
printf '<ModMetaData>\n  <packageId>Ludeon.RimWorld.Royalty</packageId>\n</ModMetaData>\n' >"$area/royalty/About/About.xml"
stops "--with-mod with an expansion" "Ludeon.RimWorld.Royalty is part of the game, whose expansions --config picks" \
  --with-mod "$area/royalty"

# 14. The versions of the game and the mods: the list each run starts with and keeps as mods.tsv, --check-mods, which
# only lists them, and --record-mods, which records them in tested-mods.tsv after a run that passed. The case's Workshop
# folder holds three items, each with a PublishedFileId.txt, which doesn't count, and Steam's record of them, whose
# details section has its own manifest key, which isn't the one installed.
echo "== versions"
# Workshop item $1, with package ID $2 and modVersion $3, none when it is empty.
make_item() {
  mkdir -p "$workshop/$1/About"
  {
    printf '<ModMetaData>\n  <packageId>%s</packageId>\n' "$2"
    [ -z "$3" ] || printf '  <modVersion>%s</modVersion>\n' "$3"
    printf '</ModMetaData>\n'
  } >"$workshop/$1/About/About.xml"
  echo "$1" >"$workshop/$1/About/PublishedFileId.txt"
}
# Steam's record of the Workshop items, with a line "<item> <manifest> <timeupdated> <latest_manifest>" for each.
workshop_record() {
  local item manifest time latest
  {
    printf '"AppWorkshop"\n{\n\t"appid"\t\t"294100"\n\t"WorkshopItemsInstalled"\n\t{\n'
    while read -r item manifest time latest; do
      printf '\t\t"%s"\n\t\t{\n\t\t\t"size"\t\t"100"\n\t\t\t"timeupdated"\t\t"%s"\n\t\t\t"manifest"\t\t"%s"\n\t\t}\n' \
        "$item" "$time" "$manifest"
    done <<<"$1"
    printf '\t}\n\t"WorkshopItemDetails"\n\t{\n'
    while read -r item manifest time latest; do
      printf '\t\t"%s"\n\t\t{\n\t\t\t"manifest"\t\t"999"\n\t\t\t"timeupdated"\t\t"%s"\n\t\t\t"latest_manifest"\t\t"%s"\n\t\t}\n' \
        "$item" "$time" "$latest"
    done <<<"$1"
    printf '\t}\n}\n'
  } >"$steamapps/workshop/appworkshop_294100.acf"
}
# The line of file $1 for package ID $2, its fields separated by "|".
tsv_line() { awk -F '\t' -v id="$2" '$1 == id { $1 = $1; print }' OFS='|' "$1" 2>/dev/null || true; }
# What a case left: anything in the tests' folder, the locks, a tested-mods.tsv.new, and the launches.
left_by() { listing "$tests"/* "$tests"/.mlrtest-lock "$install/.mlrtest-lock" "$logs/.mlrtest-lock" "$tested_mods.new"; }
expect() { check "versions: $1" "not in the output" has_line "$out" "$2"; }

setup versions
make_item 111 someone.ItemOne 1.0
make_item 222 someone.itemtwo ""
make_item 444 someone.itemfour 4.0
workshop_record "111 11 1700000000 11
222 22 1700000000 22
444 44 1700000000 44"
mkdir -p "$area/local/About"
printf '<ModMetaData>\n  <packageId>someone.local</packageId>\n</ModMetaData>\n' >"$area/local/About/About.xml"
game_sum=$(shasum -a 256 <"$REAL_MANAGED/Assembly-CSharp.dll" | cut -d ' ' -f 1)
game="ludeon.rimworld|steam 294100|1.7.9999 rev1|2023-11-14 22:13|1234567|$game_sum"

# With no tested-mods.tsv, every line is new, --check-mods exits with 1, and it changes nothing.
runner --check-mods
check "versions: --check-mods with no tested-mods.tsv exits with 1" "status $status" same "$status" 1
expect "the game's line is new" \
  "  ludeon.rimworld 1.7.9999 rev1, Steam build 1234567, updated 2023-11-14: new: not in $tested_mods"
expect "and warns" "WARNING: these differ from the versions last tested: ludeon.rimworld."
check "versions: --check-mods writes nothing, takes no lock and launches nothing" "$(left_by; cat "$trace")" \
  same "$(left_by; cat "$trace")" ""
check "versions: --check-mods leaves the logs alone" "changed" same "$(cat "$logs/Player.log")" "the player's log"
check "versions: and makes no tested-mods.tsv" "made" none_exist "$tested_mods"

# A run that passes, with --record-mods, three Workshop items and a local mod.
runner --headless --config core --record-mods --with-mod "$workshop/111" --with-mod "$workshop/222" \
  --with-mod "$workshop/444" --with-mod "$area/local"
check "versions: the run passes" "status $status" same "$status" 0
expect "it warns about the new mods before building" \
  "WARNING: these differ from the versions last tested: ludeon.rimworld, someone.itemfour, someone.ItemOne, someone.itemtwo. The run goes on with them; once it passes, --record-mods records them as tested."
check "versions: the list comes before the build" "$(grep -n -e '^=== The game' -e '^Building' "$out" | tr '\n' '|')" \
  same "$(grep -e '^=== The game' -e '^Building' "$out" | cut -c 1-12 | tr '\n' '|')" "=== The game|Building the|"
mods_tsv="$tests/results/mods.tsv"
check "versions: mods.tsv starts with its header" "$(head -n 1 "$mods_tsv" 2>&1)" \
  same "$(head -n 1 "$mods_tsv" 2>/dev/null)" "package_id	source	version	updated	steam_version	sha256	status"
check "versions: mods.tsv has the game's line first" "$(sed -n 2p "$mods_tsv" 2>&1)" \
  same "$(sed -n 2p "$mods_tsv" | tr '\t' '|')" "$game|new: not in $tested_mods"
check "versions: then a line for each mod, in the order of their package IDs" "$(cut -f 1 "$mods_tsv" | tr '\n' ' ')" \
  same "$(tail -n +3 "$mods_tsv" | cut -f 1 | tr '\n' ' ')" "someone.itemfour someone.ItemOne someone.itemtwo someone.local "
check "versions: a Workshop item's line" "$(tsv_line "$mods_tsv" someone.ItemOne)" has_match <(tsv_line "$mods_tsv" someone.ItemOne) \
  "someone\.ItemOne\|workshop 111\|1\.0\|2023-11-14 22:13\|11\|[0-9a-f]{64}\|new: not in .*"
check "versions: an item with no modVersion has an empty version" "$(tsv_line "$mods_tsv" someone.itemtwo)" has_match \
  <(tsv_line "$mods_tsv" someone.itemtwo) "someone\.itemtwo\|workshop 222\|\|2023-11-14 22:13\|22\|[0-9a-f]{64}\|new: .*"
check "versions: a local mod is listed, not compared" "$(tsv_line "$mods_tsv" someone.local)" has_match \
  <(tsv_line "$mods_tsv" someone.local) "someone\.local\|folder $area/local\|\|\|\|[0-9a-f]{64}\|not compared, as it isn't from Steam"
check "versions: outcomes.tsv is as before" "$(head -n 1 "$tests/results/outcomes.tsv")" \
  same "$(head -n 1 "$tests/results/outcomes.tsv")" "$header"
expect "it says what it recorded" \
  "Recorded in $tested_mods as tested: ludeon.rimworld, someone.itemfour, someone.ItemOne, someone.itemtwo."
expect "and which are new there" \
  "  These are new there, or recorded at another version: ludeon.rimworld, someone.itemfour, someone.ItemOne, someone.itemtwo."
check "versions: tested-mods.tsv has the header, the game and the Workshop items, without the local mod or statuses" \
  "$(cat "$tested_mods" 2>&1)" same "$(cut -f 1 "$tested_mods" | tr '\n' ' '; awk -F '\t' '{ print NF }' "$tested_mods" | sort -u)" \
  "package_id ludeon.rimworld someone.itemfour someone.ItemOne someone.itemtwo 6"
check "versions: with the game's line as listed" "$(tsv_line "$tested_mods" ludeon.rimworld)" \
  same "$(tsv_line "$tested_mods" ludeon.rimworld)" "$game"
check "versions: and each item's as listed" "$(tsv_line "$tested_mods" someone.ItemOne)" \
  same "$(tsv_line "$tested_mods" someone.ItemOne)" "$(tsv_line "$mods_tsv" someone.ItemOne | cut -d '|' -f 1-6)"
check "versions: no tested-mods.tsv.new is left" "left" none_exist "$tested_mods.new"

# As recorded, --check-mods with no --with-mod lists every mod tested-mods.tsv lists, each as tested, and exits with 0.
cp "$tested_mods" "$area/tested-before"
cp "$mods_tsv" "$area/mods-before"
before=$(left_by; lines "$trace")
runner --check-mods
check "versions: --check-mods after recording exits with 0" "status $status" same "$status" 0
expect "the game is as tested" "  ludeon.rimworld 1.7.9999 rev1, Steam build 1234567, updated 2023-11-14: as tested"
expect "so is each item tested-mods.tsv lists" "  someone.itemtwo (no version), Workshop 222, updated 2023-11-14: as tested"
check "versions: and nothing warns" "$(cat "$out")" same "$(grep -c WARNING "$out" || true)" 0
check "versions: it changed nothing" "$(left_by; lines "$trace")" \
  same "$(left_by; lines "$trace"; cmp "$tested_mods" "$area/tested-before"; cmp "$mods_tsv" "$area/mods-before")" "$before"

# Steam updates the game and an item, republishes another with the same files, and has a newer version of the third; a
# fourth that tested-mods.tsv lists isn't installed.
game_record 1234568
make_item 111 someone.ItemOne 1.1
echo "new" >"$workshop/111/About/New.txt"
workshop_record "111 12 1700003600 12
222 23 1700000000 23
444 44 1700000000 45"
printf 'someone.itemthree\tworkshop 333\t3.0\t2023-11-14 22:13\t33\t%064d\n' 0 >>"$tested_mods"
cp "$tested_mods" "$area/tested-before"
runner --check-mods
check "versions: --check-mods with changes exits with 1" "status $status" same "$status" 1
expect "a game update names the build" \
  "  ludeon.rimworld 1.7.9999 rev1, Steam build 1234568, updated 2023-11-14: changed since tested: build 1234567 when tested, 1234568 now"
expect "an item update names the files, the version and when it was published" \
  "  someone.ItemOne 1.1, Workshop 111, updated 2023-11-14: changed since tested: its files differ; version 1.0 when tested, 1.1 now; published on Steam 2023-11-14 23:13, the tested one 2023-11-14 22:13"
expect "the same files republished are as tested" \
  "  someone.itemtwo (no version), Workshop 222, updated 2023-11-14: as tested (Steam republished it with the same files)"
expect "a version Steam hasn't downloaded yet is named" \
  "  someone.itemfour 4.0, Workshop 444, updated 2023-11-14: as tested; Steam has a newer version it hasn't downloaded yet"
expect "an item not installed is named" "  someone.itemthree (no version), Workshop 333: not installed"
expect "every one but the republished one warns" \
  "WARNING: these differ from the versions last tested: ludeon.rimworld, someone.itemfour, someone.ItemOne, someone.itemthree."
# Steam's records and the Workshop items are found from the two folders' names, so a trailing slash, as tab completion
# leaves, or a ./ in either changes nothing.
cp "$out" "$area/check-out"
check_status=$status
install="$install//" workshop="${workshop%/*}/./294100/" runner --check-mods
check "versions: folders with trailing slashes or a ./ give the same list" "$(diff "$area/check-out" "$out" | head -n 6)" \
  cmp -s "$area/check-out" "$out"
check "versions: and the same exit status" "status $status" same "$status" "$check_status"
runner --check-mods --with-mod "$area/local"
check "versions: --check-mods with --with-mod lists only that and the game" "$(cut -c 1-40 "$out" | tr '\n' '|')" \
  same "$(grep -c -e '^  someone\.' "$out" || true)" 1
expect "a local mod isn't compared" "  someone.local (no version), folder $area/local: not compared, as it isn't from Steam"
check "versions: and exits with 1 for the game" "status $status" same "$status" 1

# A run that fails records nothing, and its summary names what differs.
echo "main fail" >"$behaviors"
runner --headless --config core --record-mods --with-mod "$workshop/111"
check "versions: a failed run exits with 1" "status $status" same "$status" 1
expect "it records nothing" "  --record-mods: nothing recorded, as the run didn't pass"
expect "its summary names the mods that differed" \
  "  WARNING: these differed from the versions last tested: ludeon.rimworld, someone.ItemOne (see $tests/results/mods.tsv)"
check "versions: tested-mods.tsv is as it was" "changed" cmp -s "$tested_mods" "$area/tested-before"

# A run that passes records the game and the item it loaded, and keeps the others' lines.
: >"$behaviors"
runner --headless --config core --record-mods --with-mod "$workshop/111"
check "versions: the run passes again" "status $status" same "$status" 0
expect "it records the game and the item" "Recorded in $tested_mods as tested: ludeon.rimworld, someone.ItemOne."
check "versions: the game's line has the new build" "$(tsv_line "$tested_mods" ludeon.rimworld)" \
  same "$(tsv_line "$tested_mods" ludeon.rimworld)" "${game%|1234567|*}|1234568|$game_sum"
check "versions: the item's, its new version" "$(tsv_line "$tested_mods" someone.ItemOne)" has_match \
  <(tsv_line "$tested_mods" someone.ItemOne) "someone\.ItemOne\|workshop 111\|1\.1\|2023-11-14 23:13\|12\|[0-9a-f]{64}"
# itemthree's line, added at the end above, is put in its place.
check "versions: the other lines stay as they were" "$(cut -f 1 "$tested_mods" | tr '\n' ' ')" \
  same "$(grep -v -e '^ludeon' -e '^someone.ItemOne' "$tested_mods" | sort)" \
  "$(grep -v -e '^ludeon' -e '^someone.ItemOne' "$area/tested-before" | sort)"
check "versions: in the order of their package IDs" "$(cut -f 1 "$tested_mods" | tr '\n' ' ')" \
  same "$(cut -f 1 "$tested_mods" | tr '\n' ' ')" "package_id ludeon.rimworld someone.itemfour someone.ItemOne someone.itemthree someone.itemtwo "

setup check-and-record
stops "--check-mods with --record-mods" "give only one" --check-mods --record-mods

echo
if [ "$failed" = 0 ]; then
  echo "All passed"
else
  echo "Some FAILED; the runner's output for each case is in its folder under $WORK, kept"
  trap - EXIT
fi
exit "$failed"
