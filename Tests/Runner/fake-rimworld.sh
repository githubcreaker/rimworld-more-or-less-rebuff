#!/usr/bin/env bash
# Stands in for RimWorld in Tests/Runner/run.sh, which installs it as the game's executable, in RimWorld.app/Contents/MacOS
# of a throwaway install. Like the game, it moves Player.log to Player-prev.log and writes a new Player.log, here the
# lines run.sh reads: the command line; the harness's start line, with the mods that ModsConfig.xml in the save-data
# folder lists and the DLL of the mod in RimWorld.app/Mods whose packageId is More or Less Rebuff's; a check; and its
# RESULT line. What else it does depends on the launch, from FAKE_BEHAVIORS, a file of "name behavior" lines, where the
# name is a scenario, as main, or a configuration and a scenario, as core-main, which comes first (pass where none is
# given):
#   pass             a passing scenario
#   fail             a failed check and RESULT FAIL
#   error            an ERROR record after the command line
#   early-error      an ERROR record before it, as the engine sometimes logs
#   no-marker        no command line in the log, which the runner looks for to tell errors before the game started
#   no-marker-error  no command line, and an ERROR record after the start line
#   stale-log        a log from another launch, whose command line and start line have another run's ID
#   zero-checks      RESULT PASS with no checks
#   no-result        no RESULT line
#   no-log           no Player.log at all
#   exit-status      exits with status 3
#   hang             doesn't end, until run.sh's timeout stops it
#   no-start         logs its command line and no start line, as a game whose harness never starts, and doesn't end
#   no-harness       logs its command line and the game's list of the mods it runs, without the harness, and no start
#                    line, and doesn't end
#   skip             passes, and logs a skipped check, as the harness does without a window
#   drop-mod         a start line whose mods leave out the last one that ModsConfig.xml lists
#   swap-mods        a start line whose mods have the first two after the game and its expansions in turn
#   other-dll        a start line that says the mod's DLL was loaded from another folder
#   cr-start         passes, with a start line that ends with a carriage return, as in a log with \r\n line endings
#   change-copy      passes, and changes a file in the test copy of the mod, as another program could
#   block-parked     passes, and makes a folder in Mods with the name of each mod the run moved aside, as installing it
#                    again during the run would, so none of them can go back
#   add-to-parked    passes, and writes a file of its own into the run's parked-mods folder, which then isn't empty once
#                    the mods are back
# It also appends a line to FAKE_TRACE for each launch: the scenario, the configuration, the settings file it started
# with ("none" or the scenario that wrote it), the engine's WAYLITH_BACKEND and WAYLITH_FATAL_ERROR_DIALOG ("unset" when
# it has none), the mods that ModsConfig.xml lists, in its order, and its arguments. Then it writes a settings file
# naming its scenario, as the game would write the mod's settings, for the scenarios that build on it.
set -euo pipefail

run="" scenario="" savedata=""
for arg in "$@"; do
  case "$arg" in
    -mlrtest=*) scenario=${arg#-mlrtest=} ;;
    -mlrtestrun=*) run=${arg#-mlrtestrun=} ;;
    -savedatafolder=*) savedata=${arg#-savedatafolder=} ;;
  esac
done
# run.sh's own name for the launch: the run ID, "<configuration>-<scenario>-<process>-<random>", without its last two
# parts, and its configuration and scenario.
name=${run%-*}
name=${name%-*}
config=${name%%-*}
launch=${name#*-}
behavior=$(awk -v name="$name" -v launch="$launch" '$1 == name { exact = $2 } $1 == launch { any = $2 } END { print exact ? exact : any }' "$FAKE_BEHAVIORS")
behavior=${behavior:-pass}

# The mods ModsConfig.xml lists as active, comma-separated, in its order.
mods=$(awk '/<activeMods>/ { on = 1; next } /<\/activeMods>/ { on = 0 } on && /<li>/ { sub(/.*<li>/, ""); sub(/<\/li>.*/, ""); printf "%s%s", sep, $0; sep = "," }' \
  "$savedata/Config/ModsConfig.xml" 2>/dev/null || true)

settings="$savedata/Config/Mod_MLRTest_MoreOrLessRebuff_MoreOrLessRebuffMod.xml"
started_with=none
if [ -f "$settings" ]; then
  started_with=$(sed -n 's/.*<writtenBy>\(.*\)<\/writtenBy>.*/\1/p' "$settings")
fi
echo "$launch config=$config settings=$started_with backend=${WAYLITH_BACKEND-unset} dialog=${WAYLITH_FATAL_ERROR_DIALOG-unset} mods=$mods args=$*" >>"$FAKE_TRACE"
mkdir -p "$savedata/Config"
printf '<SettingsBlock>\n  <writtenBy>%s</writtenBy>\n</SettingsBlock>\n' "$launch" >"$settings"

# The install's Mods folder, in RimWorld.app, and the folder where the run moves mods aside, beside the save data.
mods_dir="$(cd "$(dirname "$0")/../.." && pwd)/Mods"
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
  change-copy) echo "<!-- changed -->" >>"$mods_dir/MLRTest_MoreOrLessRebuff/About/About.xml" ;;
esac

# Where the game would load the mod's DLL from: the first folder in Mods with its packageId, when it is active.
dll=none
case ",$mods," in
  *,githubcreaker.moreorlessrebuff,*)
    for about in "$mods_dir"/*/About/About.xml; do
      id=$(xmllint --xpath 'string(/ModMetaData/packageId)' "$about" 2>/dev/null | tr -d '[:space:]' | tr '[:upper:]' '[:lower:]') || continue
      if [ "$id" = githubcreaker.moreorlessrebuff ]; then
        dll="${about%/About/About.xml}/1.7/Assemblies/MoreOrLessRebuff.dll"
        break
      fi
    done
    ;;
esac
logged_mods=$mods
case "$behavior" in
  drop-mod) logged_mods=${mods%,*} ;;
  swap-mods)
    logged_mods=$(printf '%s' "$mods" | awk -v RS=, '{ ids[++n] = $0 } END {
      for (i = 1; i <= n; i++) if (ids[i] !~ /^ludeon\./) { if (!a) a = i; else if (!b) b = i }
      t = ids[a]; ids[a] = ids[b]; ids[b] = t
      for (i = 1; i <= n; i++) printf "%s%s", (i > 1 ? "," : ""), ids[i] }')
    ;;
  other-dll) dll="/elsewhere/MoreOrLessRebuff.dll" ;;
esac

log="$FAKE_LOG_DIR/Player.log"
if [ -f "$log" ]; then
  mv "$log" "$FAKE_LOG_DIR/Player-prev.log"
fi
[ "$behavior" = no-log ] && exit 0

stamp() { date '+%Y-%m-%d %H:%M:%S.000'; }
info() { echo "$(stamp)  INFO [Verse] $*"; }
args="$*"
start_run=$run
if [ "$behavior" = stale-log ]; then
  start_run="$name-1-1"
  args=${args//$run/$start_run}
fi
{
  if [ "$behavior" = early-error ]; then
    echo "$(stamp) ERROR [Verse] Root level exception in OnGUI(), as the engine sometimes logs"
  fi
  case "$behavior" in
    no-marker*) ;;
    *) info "Command line arguments: $args" ;;
  esac
  case "$behavior" in
    no-start) ;;
    no-harness)
      info "Initializing new game with mods:"
      printf '%s\n' "${mods//,/$'\n'}" | grep -v -x -F mlrtest.harness | sed 's/^/  - /'
      echo "    at Verse.Log.Message(String text) [0x19]"
      ;;
    cr-start) info "[MLRTEST] start scenario=$scenario run=$start_run mods=$logged_mods moreorlessrebuff=$dll"$'\r' ;;
    *) info "[MLRTEST] start scenario=$scenario run=$start_run mods=$logged_mods moreorlessrebuff=$dll" ;;
  esac
  case "$behavior" in
    no-start | no-harness) ;;
    fail)
      echo "$(stamp) WARNING [Verse] [MLRTEST] FAIL a check (what went wrong)"
      info "[MLRTEST] RESULT FAIL scenario=$scenario checks=1 failed=1 errors=0"
      ;;
    zero-checks) info "[MLRTEST] RESULT PASS scenario=$scenario checks=0 failed=0 errors=0" ;;
    no-result) info "[MLRTEST] PASS a check" ;;
    *)
      info "[MLRTEST] PASS a check"
      if [ "$behavior" = skip ]; then
        info "[MLRTEST] SKIP the settings window checks: a headless game draws no UI"
      fi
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
  # Until run.sh stops it. The game would log an error as it is stopped, which run.sh must leave out.
  no-start | no-harness)
    trap 'echo "$(stamp) ERROR [Verse] Exception as the game was stopped" >>"$log"; exit 143' TERM
    while :; do sleep 1; done
    ;;
esac
