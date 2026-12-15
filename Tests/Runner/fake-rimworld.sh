#!/usr/bin/env bash
# Stands in for RimWorld in Tests/Runner/run.sh, which installs it as the game's executable in a throwaway install.
# Like the game, it moves Player.log to Player-prev.log and writes a new Player.log, here the lines run.sh reads: the
# command line, the harness's start line, a check and its RESULT line. What else it does depends on the scenario, from
# FAKE_BEHAVIORS, a file of "scenario behavior" lines (pass where none is given):
#   pass             a passing scenario
#   fail             a failed check and RESULT FAIL
#   error            an ERROR record after the command line
#   early-error      an ERROR record before it, as the engine sometimes logs
#   no-marker        no command line in the log, which the runner looks for to tell errors before the game started
#   no-marker-error  no command line, and an ERROR record after the start line
#   stale-log        a start line with another run's id
#   zero-checks      RESULT PASS with no checks
#   no-result        no RESULT line
#   no-log           no Player.log at all
#   exit-status      exits with status 3
#   hang             doesn't end, until run.sh's timeout stops it
#   block-parked     passes, and makes a folder in Mods with the name of each mod the run moved aside, as installing it
#                    again during the run would, so none of them can go back
#   add-to-parked    passes, and writes a file of its own into the run's parked-mods folder, which then isn't empty once
#                    the mods are back
# It also appends a line to FAKE_TRACE for each launch: the scenario, the settings file it started with ("none" or the
# scenario that wrote it), the engine's WAYLITH_BACKEND and WAYLITH_FATAL_ERROR_DIALOG ("unset" when it has none), and
# its arguments. Then it writes a settings file naming its scenario, as the game would write the mod's settings, for the
# scenarios that build on it.
set -euo pipefail

run="" scenario="" savedata=""
for arg in "$@"; do
  case "$arg" in
    -mlrtest=*) scenario=${arg#-mlrtest=} ;;
    -mlrtestrun=*) run=${arg#-mlrtestrun=} ;;
    -savedatafolder=*) savedata=${arg#-savedatafolder=} ;;
  esac
done
# run.sh's own name for the scenario: the run id, "<name>-<process>-<random>", without its last two parts.
name=${run%-*}
name=${name%-*}
behavior=$(awk -v name="$name" '$1 == name { print $2 }' "$FAKE_BEHAVIORS")
behavior=${behavior:-pass}

settings="$savedata/Config/Mod_MLRTest_MoreOrLessRebuff_MoreOrLessRebuffMod.xml"
started_with=none
if [ -f "$settings" ]; then
  started_with=$(sed -n 's/.*<writtenBy>\(.*\)<\/writtenBy>.*/\1/p' "$settings")
fi
echo "$name settings=$started_with backend=${WAYLITH_BACKEND-unset} dialog=${WAYLITH_FATAL_ERROR_DIALOG-unset} args=$*" >>"$FAKE_TRACE"
mkdir -p "$savedata/Config"
printf '<SettingsBlock>\n  <writtenBy>%s</writtenBy>\n</SettingsBlock>\n' "$name" >"$settings"

# The install's Mods folder, beside RimWorld.app, and the folder where the run moves mods aside, beside the save data.
mods_dir="$(dirname "$0")/../../../Mods"
parked="$(dirname "$savedata")/parked-mods"
case "$behavior" in
  block-parked)
    for f in "$parked"/*; do
      if [ -e "$f" ] || [ -L "$f" ]; then
        mkdir -p "$mods_dir/${f##*/}"
      fi
    done
    ;;
  add-to-parked) echo "not a mod" >"$parked/stray-file" ;;
esac

log="$FAKE_LOG_DIR/Player.log"
if [ -f "$log" ]; then
  mv "$log" "$FAKE_LOG_DIR/Player-prev.log"
fi
[ "$behavior" = no-log ] && exit 0

stamp() { date '+%Y-%m-%d %H:%M:%S.000'; }
info() { echo "$(stamp)  INFO [Verse] $*"; }
{
  if [ "$behavior" = early-error ]; then
    echo "$(stamp) ERROR [Verse] NullReferenceException in Prefs.UIScale, as the engine sometimes logs"
  fi
  case "$behavior" in
    no-marker*) ;;
    *) info "Command line arguments: $*" ;;
  esac
  if [ "$behavior" = stale-log ]; then
    info "[MLRTEST] start scenario=$scenario run=$name-1-1"
  else
    info "[MLRTEST] start scenario=$scenario run=$run"
  fi
  case "$behavior" in
    fail)
      echo "$(stamp) WARNING [Verse] [MLRTEST] FAIL a check (what went wrong)"
      info "[MLRTEST] RESULT FAIL scenario=$scenario checks=1 failed=1 errors=0"
      ;;
    zero-checks) info "[MLRTEST] RESULT PASS scenario=$scenario checks=0 failed=0 errors=0" ;;
    no-result) info "[MLRTEST] PASS a check" ;;
    *)
      info "[MLRTEST] PASS a check"
      if [ "$behavior" = error ] || [ "$behavior" = no-marker-error ]; then
        echo "$(stamp) ERROR [Verse] Exception in a test"
      fi
      info "[MLRTEST] RESULT PASS scenario=$scenario checks=1 failed=0 errors=0"
      ;;
  esac
} >"$log"

case "$behavior" in
  exit-status) exit 3 ;;
  hang) exec sleep 600 ;;
esac
