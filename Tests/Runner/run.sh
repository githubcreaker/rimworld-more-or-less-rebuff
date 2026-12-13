#!/usr/bin/env bash
# Tests Tests/InGame/run.sh itself, the in-game tests' runner, with a stand-in for RimWorld (fake-rimworld.sh) in a
# throwaway install that links the real game's DLLs, which the build needs. The stand-in writes a Player.log as the game
# would, per scenario as each case tells it, so the runner's whole run takes seconds. The cases check that the runner
# reads each kind of log rightly (a pass, a failed check, an error record, an engine error before the game started, an
# error in a log without the command line, by which the runner tells those apart, a log from another launch, no checks,
# no RESULT line, no log, a nonzero exit status and a game that doesn't end) and says which scenario a failure builds
# on; that it launches each scenario as it should, from the settings file the one it builds on left; that it stops,
# having changed nothing, when another run holds a lock or one that didn't finish left something behind; and that
# afterwards, also when it is interrupted, it has put back RimWorld's logs and any copy of the mod it moved aside, and
# removed its own copies and locks. It needs the .NET 10 SDK and RimWorld 1.7, which must not be running, and touches
# neither the game's own folders nor its logs. It prints PASSED or FAILED for each check and exits 1 if any failed.
#   Tests/Runner/run.sh
set -euo pipefail

ROOT=$(cd "$(dirname "$0")/../.." && pwd)
RUNNER="$ROOT/Tests/InGame/run.sh"
REAL_RIMWORLD=${RIMWORLD_DIR:-"$HOME/Library/Application Support/Steam/steamapps/common/RimWorld"}
REAL_MANAGED="$REAL_RIMWORLD/RimWorld.app/Contents/MacOS"
WORK=$(mktemp -d "${TMPDIR:-/tmp}/lessrebuff-runner-tests.XXXXXX")
trap 'rm -rf "$WORK"' EXIT

[ -f "$REAL_MANAGED/Assembly-CSharp.dll" ] || { echo "RimWorld 1.7 wasn't found at $REAL_RIMWORLD; set RIMWORLD_DIR." >&2; exit 2; }
# The runner refuses to start while RimWorld runs, which would fail every case here.
if pgrep -x RimWorld >/dev/null; then
  echo "RimWorld is running; quit it first." >&2
  exit 2
fi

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

# A fresh case: a throwaway install whose game is the stand-in, with a Mods folder holding another copy of the mod
# (which the runner must move aside and back), a log folder with both logs, and a tests' folder. Sets the paths below.
setup() {
  area="$WORK/$1"
  install="$area/rimworld"
  mods="$install/Mods"
  logs="$area/logs"
  tests="$area/tests"
  behaviors="$area/behaviors"
  trace="$area/trace"
  out="$area/out"
  local managed="$install/RimWorld.app/Contents/MacOS"
  mkdir -p "$managed" "$mods/LessRebuff-Configurable/About" "$logs" "$tests"
  ln -s "$REAL_MANAGED"/*.dll "$managed/"
  cp "$ROOT/Tests/Runner/fake-rimworld.sh" "$managed/RimWorld"
  printf '<ModMetaData>\n  <packageId>githubcreaker.LessRebuffConfigurable</packageId>\n</ModMetaData>\n' \
    >"$mods/LessRebuff-Configurable/About/About.xml"
  echo "the player's log" >"$logs/Player.log"
  echo "the player's previous log" >"$logs/Player-prev.log"
  : >"$behaviors"
  : >"$trace"
}

# Runs the runner on the case's install, with a timeout of 3 seconds for each launch; its output goes to $out and its
# exit status to $status.
runner() {
  status=0
  RIMWORLD_DIR="$install" LOG_DIR="$logs" LR_TEST_DIR="$tests" LR_TEST_TIMEOUT=3 \
    FAKE_BEHAVIORS="$behaviors" FAKE_TRACE="$trace" FAKE_LOG_DIR="$logs" \
    "$RUNNER" "$@" >"$out" 2>&1 </dev/null || status=$?
}

# What the runner must have put back or removed once it has ended, however it ended.
check_put_back() {
  local case=$1
  check "$case: the player's logs are back" "$(cat "$logs/Player.log" "$logs/Player-prev.log" 2>&1 | tr '\n' '|')" \
    same "$(cat "$logs/Player.log" "$logs/Player-prev.log" 2>/dev/null)" "the player's log
the player's previous log"
  check "$case: the copy of the mod it moved aside is back" "$(listing "$mods"/*)" \
    test -f "$mods/LessRebuff-Configurable/About/About.xml"
  check "$case: its own copies are gone" "$(listing "$mods"/*)" \
    same "$(listing "$mods"/*)" "LessRebuff-Configurable "
  local left=("$install/.lrtest-lock" "$logs/.lrtest-lock" "$tests/.lrtest-lock" "$tests/log-backup" "$tests/parked-mods")
  check "$case: its locks, log backup and parked mods are gone" "$(listing "${left[@]}")" \
    none_exist "${left[@]}"
}

# 1. A whole run, each scenario's log of another kind.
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
EOF
runner --headless
check "logs: the runner exits with 1" "status $status" same "$status" 1
expect() { check "logs: $1" "not in the output" has_line "$out" "$2"; }
expect "a pass is PASSED" "PASSED main: scenario=main checks=1 failed=0 errors=0"
expect "a failed check is printed" "FAIL a check (what went wrong)"
expect "a RESULT FAIL fails the scenario" "FAILED reload: RESULT FAIL scenario=reload checks=1 failed=1 errors=0"
expect "an error record fails it" "FAILED language: 1 error record(s) in the log"
expect "an engine error before the game started is reported" "note: 1 error record(s) from the engine before the game started, not counted"
expect "and doesn't fail it" "PASSED german: scenario=german checks=1 failed=0 errors=0"
expect "a log from another launch fails it" "FAILED addon: the log isn't from this launch"
expect "a nonzero exit status fails it, which builds on a failure" "FAILED addon-off: the game exited with status 3; it builds on addon, which failed"
expect "no checks fails it" "FAILED addon-on: no checks ran; it builds on addon-off, which failed"
expect "a game that doesn't end is stopped, and fails it" "FAILED addon-language: the game was stopped after 3s; it builds on addon-on, which failed"
expect "no RESULT line fails it" "FAILED addon-last: no RESULT line"
expect "no log fails it" "FAILED addon-last-off: the log isn't from this launch; no RESULT line; it builds on addon-last, which failed"
expect "an error in a log without the command line fails it" "FAILED remove: 1 error record(s) in the log"
expect "a log without the command line and with no error passes" "PASSED restore: scenario=restore checks=1 failed=0 errors=0"
expect "a scenario after a failed one passes on its own" "PASSED addon-last-on: scenario=addon-on checks=1 failed=0 errors=0"
expect "another copy of the mod is moved aside" "Moving Mods/LessRebuff-Configurable aside for the run; it goes back afterwards"
check "logs: the summary lists a failure with its reasons" "not in the output" has_match "$out" \
  '  addon-off: FAILED in [0-9]+ s \(the game exited with status 3; it builds on addon, which failed\)'
check "logs: and a pass" "not in the output" has_match "$out" '  main: passed in [0-9]+ s'

# Each launch: whether the game starts a colony (-quicktest), the mods and their order, the harness's scenario, the
# add-on's order and the screenshots' folder, and the settings file it starts with.
launch() {
  local name=$1 settings=$2 quicktest=$3 mod_list=$4 scenario=$5 extra=$6 line
  line=$(grep -E "^$name settings=" "$trace" || true)
  local ok=1 detail="$line"
  case "$line" in "$name settings=$settings args="*) ;; *) ok=0 ;; esac
  case "$line" in *" -quicktest "* | *"args=-quicktest "*) [ "$quicktest" = yes ] || ok=0 ;; *) [ "$quicktest" = no ] || ok=0 ;; esac
  case "$line" in *" -mod=$mod_list "*) ;; *) ok=0 ;; esac
  case "$line" in *" -lrtest=$scenario "*) ;; *) ok=0 ;; esac
  case "$extra" in
    last) case "$line" in *" -lrtestaddon=last"*) ;; *) ok=0 ;; esac
      case "$line" in *"-lrtestshots="*) ok=0 ;; esac ;;
    *) case "$line" in *"-lrtestaddon="*) ok=0 ;; esac
      case "$line" in *"-lrtestshots="*) ;; *) ok=0 ;; esac ;;
  esac
  check "launch of $name: settings from $settings, -quicktest $quicktest, mods $mod_list" "$detail" same "$ok" 1
}
base="githubcreaker.LessRebuffConfigurable,lrtest.harness"
launch main none yes "$base" main first
launch reload main yes "$base" reload first
launch language main no "$base" language first
launch german main no "$base" german first
launch addon main yes "lrtest.addon,$base" addon first
launch addon-off addon yes "$base" addon-off first
launch addon-on addon-off yes "lrtest.addon,$base" addon-on first
launch addon-language addon-on no "lrtest.addon,$base" addon-language first
launch addon-last main yes "$base,lrtest.addon" addon last
launch addon-last-off addon-last yes "$base" addon-off last
launch addon-last-on addon-last-off yes "$base,lrtest.addon" addon-on last
launch addon-last-language addon-last-on no "$base,lrtest.addon" addon-language last
launch remove main yes "$base,lrtest.remover" remove first
launch restore remove yes "$base" restore first
launch save none yes "$base" save first
launch load save no "$base" load first
check "logs: one launch for each scenario" "$(wc -l <"$trace" | tr -d ' ') launches" same "$(wc -l <"$trace" | tr -d ' ')" 16
check_put_back logs

# 2. A log folder with no Player-prev.log: the runner deletes the one the game made.
echo "== no previous log"
setup no-prev-log
rm "$logs/Player-prev.log"
runner --headless
check "no previous log: the runner passes" "status $status" same "$status" 0
check "no previous log: the player's log is back and no Player-prev.log is left" "$(listing "$logs"/*)" \
  same "$(cat "$logs/Player.log"; listing "$logs"/*)" "the player's log
Player.log "

# 3. Stops before changing anything: a lock another run holds, one a run that didn't finish left, and the copies and
# backups such a run leaves.
stops() {
  local case=$1 message=$2 before
  before=$(cat "$logs/Player.log"; listing "$mods"/*)
  runner --headless
  check "$case: the runner stops with 2" "status $status" same "$status" 2
  check "$case: it says why" "$(cat "$out")" has_text "$out" "$message"
  check "$case: it launched nothing" "$(cat "$trace")" same "$(cat "$trace")" ""
  check "$case: it left the logs and the moved-aside copy alone" "$(listing "$mods"/*)" \
    same "$(cat "$logs/Player.log"; listing "$mods"/*)" "$before"
}
echo "== locks and leftovers"
# The second of the runner's three locks, so it has taken the first.
setup live-lock
mkdir "$logs/.lrtest-lock"
echo "$$" >"$logs/.lrtest-lock/pid"
stops "another run's lock" "another run of the tests (process $$) is using this install"
check "another run's lock: it stays" "gone" test -f "$logs/.lrtest-lock/pid"
check "another run's lock: the runner's own lock is released" "left" none_exist "$install/.lrtest-lock" "$tests/.lrtest-lock"

setup stale-lock
sh -c 'exit 0' &
dead=$!
wait "$dead"
mkdir "$tests/.lrtest-lock"
echo "$dead" >"$tests/.lrtest-lock/pid"
stops "a lock left behind" "a run that didn't finish left it (process $dead, no longer running)"
check "a lock left behind: the runner's own locks are released" "left" none_exist "$install/.lrtest-lock" "$logs/.lrtest-lock"

setup leftover-copy
mkdir -p "$mods/LRTest_Harness"
stops "a copy left behind" "LRTest_Harness is left from a run that didn't finish"
check "a copy left behind: it stays" "gone" test -d "$mods/LRTest_Harness"
check "a copy left behind: the locks are released" "left" none_exist "$install/.lrtest-lock" "$logs/.lrtest-lock" "$tests/.lrtest-lock"

setup leftover-backup
mkdir -p "$tests/log-backup"
stops "a log backup left behind" "log-backup holds RimWorld's logs from a run that didn't finish"

setup leftover-parked
mkdir -p "$tests/parked-mods"
stops "parked mods left behind" "parked-mods holds mods moved out of"

# 4. Interrupted, as Ctrl-C does, while the game runs: the runner and the game, in a process group of their own, get
# SIGINT, and the runner still puts everything back.
echo "== interrupted"
setup interrupted
echo "main hang" >"$behaviors"
set -m
RIMWORLD_DIR="$install" LOG_DIR="$logs" LR_TEST_DIR="$tests" LR_TEST_TIMEOUT=60 \
  FAKE_BEHAVIORS="$behaviors" FAKE_TRACE="$trace" FAKE_LOG_DIR="$logs" \
  "$RUNNER" --headless >"$out" 2>&1 </dev/null &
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
check "interrupted: the game was running" "$(cat "$trace")" has_text "$trace" "main settings=none"
check "interrupted: the runner exits with 130" "status $status" same "$status" 130
check_put_back interrupted

echo
if [ "$failed" = 0 ]; then
  echo "All passed"
else
  echo "Some FAILED; the runner's output for each case is in its folder under $WORK, kept"
  trap - EXIT
fi
exit "$failed"
