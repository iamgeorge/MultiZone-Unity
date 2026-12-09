#!/bin/bash
# Run Unity on this project without a window (Unity calls this batch mode),
# one run at a time, and print a short summary of the log.
#
#   bash run-unity.sh compile    open the project, compile the scripts, and quit
#   bash run-unity.sh build      build the Part 1 and Part 2 scenes with MZSceneBuilder.BuildAll
#   bash run-unity.sh editmode   run the EditMode tests
#   bash run-unity.sh playmode   run the PlayMode tests, which also save screenshots
#   bash run-unity.sh method MultiZone.EditorTools.MZSceneBuilder.BuildAll
#                                run one static editor method and quit
#
# Optional settings:
#   MZ_TARGET=visionos or MZ_TARGET=standalone switches the build target before
#     the run. After a Standalone run, the script switches Library back to
#     visionOS, so the project always opens on visionOS (set MZ_KEEP_TARGET=1
#     to skip that). Without MZ_TARGET, Unity uses the target that Library
#     already has.
#   MZ_RUN_DIR is the folder for logs, test results, and screenshots. The
#     default is Logs/batch in this project, and git ignores Logs.
#   MZ_TEST_CATEGORY picks the test categories of an editmode or playmode run,
#     as a list separated by semicolons. A name with ! in front leaves that
#     category out. The default is !Recording, which leaves out tests in the
#     category Recording. No test is in that category now, so a run without
#     this setting runs every test.
#   UNITY_PATH is the Unity program to run. The default is
#     /Applications/Unity/Hub/Editor/6000.3.19f1/Unity.app/Contents/MacOS/Unity
#
# Before it starts Unity, the script checks that Library will not be on an
# exFAT or FAT drive (see setup-library.sh), that no other project owns the
# folder that Library links to, that Unity does not have the project open
# already, and that no other Unity has the asset database in that folder open.
# The lock folder Logs/run-unity.lock makes a second run in this project wait
# up to 20 minutes for the first one to finish. The lock belongs to this
# project, so it does not stop a run in another copy of the project.
#
# The script exits with Unity's exit code: 0 means success, 1 means an error,
# and 2 after a test run means that some tests failed. If Unity exits with 0
# after a test run but the test results are missing or do not say Passed, the
# script exits with 1. It exits with 64 when the command is wrong and with 69
# when it does not start Unity for another reason.

if [ -z "${BASH_VERSION:-}" ]; then
  echo "Run this script with bash, for example: bash run-unity.sh playmode" >&2
  exit 64
fi
set -u
unset CDPATH

UNITY="${UNITY_PATH:-/Applications/Unity/Hub/Editor/6000.3.19f1/Unity.app/Contents/MacOS/Unity}"
BUILD_METHOD=MultiZone.EditorTools.MZSceneBuilder.BuildAll
WAIT_LIMIT=1200   # seconds to wait for another run
LSOF="$(command -v lsof || echo /usr/sbin/lsof)"

say() { printf '%s\n' "$@"; }
refuse() { printf '%s\n' "$@" >&2; exit 69; }

usage() {
  say "Usage: bash run-unity.sh compile | build | editmode | playmode | method <Namespace.Class.Method>" \
      "Optional settings: MZ_TARGET=visionos or standalone, MZ_RUN_DIR=<folder>, MZ_TEST_CATEGORY=<categories>, UNITY_PATH=<Unity program>."
}

wrong_command() {
  printf '%s\n' "$@" >&2
  usage >&2
  exit 64
}

# Succeed if an existing path is on a drive formatted as exFAT or FAT.
on_fat_drive() {
  df -P -T exfat,msdos "$1" >/dev/null 2>&1
}

# 1. Read the command.
MODE="${1:-}"
case "$MODE" in
  -h|--help|help) usage; exit 0 ;;
  "") wrong_command "run-unity.sh needs a mode." ;;
  compile|build|editmode|playmode)
    if [ $# -ne 1 ]; then wrong_command "The $MODE mode takes no other arguments."; fi ;;
  method)
    if [ $# -ne 2 ]; then
      wrong_command "The method mode needs exactly one method name, such as $BUILD_METHOD."
    fi
    METHOD="$2"
    case "$METHOD" in
      ""|*[!A-Za-z0-9_.]*|.*|*.|*..*) wrong_command "The method name $METHOD is not valid. Use the full name, such as $BUILD_METHOD." ;;
      *.*) ;;
      *) wrong_command "The method name $METHOD needs a class name in front, such as $BUILD_METHOD." ;;
    esac ;;
  *) wrong_command "Unknown mode: $MODE." ;;
esac

# Tests in the category Recording are left out unless MZ_TEST_CATEGORY asks for
# them. No test is in that category now.
TEST_CATEGORY="${MZ_TEST_CATEGORY:-!Recording}"
case "$TEST_CATEGORY" in
  *[!A-Za-z0-9_\;!]*) wrong_command "MZ_TEST_CATEGORY may hold only letters, digits, _, ; and !, such as Recording or !Recording. It is now set to \"$TEST_CATEGORY\"." ;;
esac

case "${MZ_TARGET:-}" in
  "") BUILD_TARGET="" ;;
  visionos) BUILD_TARGET=VisionOS ;;
  standalone) BUILD_TARGET=OSXUniversal ;;
  *) wrong_command "MZ_TARGET must be visionos or standalone, or not set. It is now set to \"$MZ_TARGET\"." ;;
esac

# 2. Find the project, the output folder, and Unity. The project is the folder
# that holds this script. If the script was started through a link, follow the
# link to the real script first.
SRC="${BASH_SOURCE[0]}"
HOPS=0
while [ -L "$SRC" ] && [ "$HOPS" -lt 40 ]; do
  LINK="$(readlink "$SRC")"
  case "$LINK" in
    /*) SRC="$LINK" ;;
    *) SRC="$(dirname "$SRC")/$LINK" ;;
  esac
  HOPS=$((HOPS + 1))
done
PROJECT="$(cd -- "$(dirname "$SRC")" && pwd -P)" || refuse "The script could not open the folder that holds it."
if [ ! -f "$PROJECT/ProjectSettings/ProjectVersion.txt" ]; then
  refuse "The folder $PROJECT is not a Unity project, because it has no ProjectSettings/ProjectVersion.txt." \
         "Run the run-unity.sh that sits in the MultiZone project folder."
fi
RUN_DIR="${MZ_RUN_DIR:-$PROJECT/Logs/batch}"
case "$RUN_DIR" in
  /*) ;;
  *) RUN_DIR="$PWD/$RUN_DIR" ;;
esac
while [ "${#RUN_DIR}" -gt 1 ] && [ "${RUN_DIR%/}" != "$RUN_DIR" ]; do RUN_DIR="${RUN_DIR%/}"; done

if [ ! -f "$UNITY" ] || [ ! -x "$UNITY" ]; then
  refuse "Unity was not found at $UNITY." \
         "Install Unity 6000.3.19f1 with Unity Hub, or set UNITY_PATH to the Unity program inside Unity.app/Contents/MacOS."
fi
if [ ! -x "$LSOF" ]; then
  refuse "The script cannot check whether Unity is open, because the program lsof is missing."
fi

# 3. Check that Unity's asset database will not end up on an exFAT or FAT drive.
LIB="$PROJECT/Library"
if [ -L "$LIB" ]; then
  if [ ! -d "$LIB" ]; then
    refuse "Library links to $(readlink "$LIB"), which does not exist." \
           "Run bash setup-library.sh first, then run this script again."
  fi
  LIB_REAL="$(cd -- "$LIB" && pwd -P)"
  if on_fat_drive "$LIB_REAL"; then
    refuse "Library links to $LIB_REAL, which is on a drive formatted as exFAT or FAT, where Unity's asset database crashes." \
           "Run bash setup-library.sh to link Library to a folder on the internal disk."
  fi
  NOTE="${LIB_REAL%/*}/.multizone-project"
  if [ -f "$NOTE" ]; then
    OWNER="$(head -n 1 "$NOTE")"
    if [ "$OWNER" != "$PROJECT" ]; then
      refuse "Library links to $LIB_REAL, which belongs to the project at $OWNER, as the file $NOTE says." \
             "Two projects must not share one Library folder. Run bash setup-library.sh in this project to give it a folder of its own."
    fi
  fi
elif [ -d "$LIB" ]; then
  if on_fat_drive "$PROJECT"; then
    refuse "Library is a real folder on a drive formatted as exFAT or FAT, where Unity's asset database crashes." \
           "Close Unity, delete the Library folder (Unity can rebuild it), and run bash setup-library.sh."
  fi
elif [ -e "$LIB" ]; then
  refuse "Library is a file, not a folder or a link. Move it out of the project and run bash setup-library.sh."
elif on_fat_drive "$PROJECT"; then
  refuse "This project is on a drive formatted as exFAT or FAT and has no Library link yet, so Unity would make a real Library folder here and crash." \
         "Run bash setup-library.sh first, then run this script again."
fi

# 4. Take the lock, so that only one run of this script uses the project at a time.
# The lock is the folder Logs/run-unity.lock, which holds the process number of
# the run that holds it.
LOCK="$PROJECT/Logs/run-unity.lock"

# Succeed if a process number belongs to a running copy of this script.
run_is_alive() {
  [ -n "$1" ] && ps -p "$1" -o command= 2>/dev/null | grep -q "run-unity"
}

release_lock() {
  if [ "$(cat "$LOCK/pid" 2>/dev/null)" = "$$" ]; then
    rm -f "$LOCK/pid"
    rmdir "$LOCK" 2>/dev/null
  fi
}

mkdir -p "$PROJECT/Logs" || refuse "The script could not make the folder $PROJECT/Logs."
trap release_lock EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
trap 'exit 129' HUP
trap 'exit 141' PIPE
WAITED=0
while :; do
  if mkdir "$LOCK" 2>/dev/null; then
    { printf '%s\n' "$$" > "$LOCK/pid"; } 2>/dev/null
    # Two runs that remove a stopped run's lock at the same moment can both get
    # here. The run whose number is in the pid file a second later holds the
    # lock, and the other run waits again.
    sleep 1
    if [ "$(cat "$LOCK/pid" 2>/dev/null)" = "$$" ]; then break; fi
    continue
  fi
  HOLDER="$(cat "$LOCK/pid" 2>/dev/null)"
  STALE=no
  if [ -n "$HOLDER" ] && ! run_is_alive "$HOLDER"; then STALE=yes; fi
  if [ -z "$HOLDER" ] && [ -n "$(find "$LOCK" -maxdepth 0 -mmin +2 2>/dev/null)" ]; then STALE=yes; fi
  if [ "$STALE" = yes ]; then
    say "The lock $LOCK was left by a run that has stopped, so the script removes it."
    # Remove the pid file only if it still names the stopped run, because
    # another run may have removed the old lock and taken a new one already.
    if [ "$(cat "$LOCK/pid" 2>/dev/null)" = "$HOLDER" ]; then rm -f "$LOCK/pid"; fi
    rmdir "$LOCK" 2>/dev/null
    if [ -d "$LOCK" ] && [ "$(cat "$LOCK/pid" 2>/dev/null)" = "$HOLDER" ]; then
      refuse "The script could not remove the old lock folder $LOCK. Delete it and run this script again."
    fi
    continue
  fi
  if [ "$WAITED" -ge "$WAIT_LIMIT" ]; then
    refuse "Another run of run-unity.sh (process ${HOLDER:-unknown}) still holds the lock after $((WAIT_LIMIT / 60)) minutes." \
           "If that run has stopped, delete the folder $LOCK and run this script again."
  fi
  if [ $((WAITED % 60)) -eq 0 ]; then
    say "Waiting for another run of run-unity.sh (process ${HOLDER:-unknown}) to finish."
  fi
  sleep 5
  WAITED=$((WAITED + 5))
done

# 5. Unity itself must not have the project open already, and no other Unity
# may have the asset database in the Library folder open. That happens when a
# copy of the project kept the Library link and is open in Unity.
if [ -e "$PROJECT/Temp/UnityLockfile" ]; then
  PIDS="$("$LSOF" -t -- "$PROJECT/Temp/UnityLockfile" 2>/dev/null | sort -u | tr '\n' ' ' | sed 's/ $//')"
  if [ -n "$PIDS" ]; then
    refuse "Unity already has this project open (process $PIDS)." \
           "Close that Unity, or wait for it to finish, and run this script again."
  fi
fi
if [ -d "$LIB" ]; then
  LIB_CHECK="$(cd -- "$LIB" && pwd -P)"
  USERS="$("$LSOF" -t -- "$LIB_CHECK/SourceAssetDB" "$LIB_CHECK/SourceAssetDB-lock" "$LIB_CHECK/ArtifactDB" "$LIB_CHECK/ArtifactDB-lock" 2>/dev/null | sort -u | tr '\n' ' ' | sed 's/ $//')"
  if [ -n "$USERS" ]; then
    refuse "Another Unity program (process $USERS) has files in $LIB_CHECK open, so another copy of the project uses this Library folder." \
           "Close that Unity, delete the Library link in the copy, and run bash setup-library.sh there."
  fi
fi

# When Connect on Play is Enabled in Window > Play To Device, PolySpatial also tries to
# connect to the selected Play to Device hosts when a batch run enters Play mode. The
# setting is per user, in UserSettings/PolySpatialUserSettings.asset. Say so before a
# PlayMode run, because a running host app then shows the test scenes.
if [ "$MODE" = playmode ] && grep -q "m_ConnectToPlayToDevice: 1" "$PROJECT/UserSettings/PolySpatialUserSettings.asset" 2>/dev/null; then
  say "Note: Connect on Play is Enabled in Window > Play To Device, so this run also tries to connect to the" \
      "selected Play to Device hosts. A host app that is running shows the test scenes, and one that is not adds a short wait."
fi

# 6. Name the output files after the mode, the target, and the time.
CATEGORY_TAG=""
if [ -n "${MZ_TEST_CATEGORY:-}" ]; then CATEGORY_TAG="-$(printf '%s' "$MZ_TEST_CATEGORY" | tr -c 'A-Za-z0-9' '_')"; fi
NAME="$MODE${MZ_TARGET:+-$MZ_TARGET}$CATEGORY_TAG-$(date +%Y%m%d-%H%M%S)"
BASE_NAME="$NAME"
N=2
while [ -e "$RUN_DIR/logs/$NAME.log" ]; do NAME="$BASE_NAME-$N"; N=$((N + 1)); done
LOG="$RUN_DIR/logs/$NAME.log"
RESULTS="$RUN_DIR/results/$NAME.xml"
SHOTS="$RUN_DIR/shots/$NAME"
mkdir -p "$RUN_DIR/logs" "$RUN_DIR/results" "$SHOTS" || refuse "The script could not make the folders in $RUN_DIR."

ARGS=(-batchmode)
case "$MODE" in
  compile)  ARGS+=(-quit) ;;
  build)    ARGS+=(-quit -executeMethod "$BUILD_METHOD") ;;
  method)   ARGS+=(-quit -executeMethod "$METHOD") ;;
  editmode) ARGS+=(-runTests -testPlatform EditMode -testCategory "$TEST_CATEGORY" -testResults "$RESULTS") ;;
  playmode) ARGS+=(-runTests -testPlatform PlayMode -testCategory "$TEST_CATEGORY" -testResults "$RESULTS") ;;
esac
if [ -n "$BUILD_TARGET" ]; then ARGS+=(-buildTarget "$BUILD_TARGET"); fi
ARGS+=(-projectPath "$PROJECT" -logFile "$LOG")

# 7. Run Unity. The tests save screenshots to the folder in MZ_SHOTS_DIR.
if [ "$MODE" = editmode ] || [ "$MODE" = playmode ]; then
  say "Running Unity: mode $MODE, build target ${MZ_TARGET:-unchanged}, test categories $TEST_CATEGORY." "Log: $LOG"
else
  say "Running Unity: mode $MODE, build target ${MZ_TARGET:-unchanged}." "Log: $LOG"
fi
START=$(date +%s)
MZ_SHOTS_DIR="$SHOTS" "$UNITY" "${ARGS[@]}"
CODE=$?
SECONDS_TAKEN=$(( $(date +%s) - START ))

# 8. Print the summary.
section() {
  local lines
  lines="$(cat)"
  say "" "$1"
  if [ -n "$lines" ]; then say "$lines"; else say "None."; fi
}

say "" "Unity finished with exit code $CODE after $SECONDS_TAKEN seconds."
if [ ! -f "$LOG" ]; then
  say "Unity wrote no log file, so it may not have started."
else
  grep -E "error CS[0-9]+" "$LOG" | sort -u | head -40 | section "Compiler errors (up to 40):"
  grep -n -E "^Error|Exception:|\[MZ\].*(FAIL|ERROR)|Assertion failed|MDB_|Crash|Aborting" "$LOG" \
    | grep -v -E "Licensing|ShaderCompiler|CoreBusinessMetrics" | head -30 | section "Other errors (up to 30):"
  grep -F "[MZ]" "$LOG" | tail -40 | section "[MZ] lines (last 40):"
fi

if [ "$MODE" = editmode ] || [ "$MODE" = playmode ]; then
  say "" "Test results: $RESULTS"
  if [ ! -f "$RESULTS" ]; then
    say "No test results file was written, so the tests did not run. Read the log to see why."
  elif command -v python3 >/dev/null 2>&1; then
    python3 -I - "$RESULTS" <<'PY'
import sys
import xml.etree.ElementTree as ET

root = ET.parse(sys.argv[1]).getroot()
run = root if root.tag == "test-run" else root.find(".//test-run")
a = run.attrib if run is not None else {}
print("Result %s: %s total, %s passed, %s failed, %s skipped, %s inconclusive." % (
    a.get("result", "unknown"), a.get("total", "?"), a.get("passed", "?"),
    a.get("failed", "?"), a.get("skipped", "?"), a.get("inconclusive", "?")))
for case in root.iter("test-case"):
    if case.get("result") == "Failed":
        print("FAILED " + case.get("fullname", case.get("name", "?")))
        message = (case.findtext("failure/message") or "").strip()
        if message:
            print("  " + message[:600].replace("\n", "\n  "))
PY
  else
    # Without python3, read the totals and the names of failed tests with grep and sed.
    RUN_TAG="$(grep -o '<test-run [^>]*>' "$RESULTS" | head -1)"
    attr() { printf '%s' "$RUN_TAG" | sed -n -E "s/.* $1=\"([^\"]*)\".*/\1/p"; }
    say "Result $(attr result): $(attr total) total, $(attr passed) passed, $(attr failed) failed, $(attr skipped) skipped, $(attr inconclusive) inconclusive."
    grep -o '<test-case [^>]*result="Failed"[^>]*>' "$RESULTS" | sed -E 's/.* fullname="([^"]*)".*/FAILED \1/'
  fi
fi

if { [ "$MODE" = editmode ] || [ "$MODE" = playmode ]; } && [ "$CODE" -eq 0 ]; then
  if [ ! -f "$RESULTS" ] || ! grep -q '<test-run [^>]*result="Passed"' "$RESULTS"; then
    say "" "Unity exited with 0, but the test results do not say Passed, so this script exits with 1."
    CODE=1
  fi
fi

# 9. After a Standalone run, switch Library back to visionOS, so that the
# project always opens on the visionOS platform. The Play To Device menu and
# PolySpatial in the Editor exist only on visionOS. Set MZ_KEEP_TARGET=1 to skip
# this step, for example when several Standalone runs follow each other.
if [ "${MZ_TARGET:-}" = standalone ] && [ "${MZ_KEEP_TARGET:-}" != 1 ]; then
  BACK_LOG="$RUN_DIR/logs/switch-back-visionos-$(date +%Y%m%d-%H%M%S).log"
  say "" "Switching Library back to the visionOS platform. Log: $BACK_LOG"
  if "$UNITY" -batchmode -quit -buildTarget VisionOS -projectPath "$PROJECT" -logFile "$BACK_LOG"; then
    say "Library is on the visionOS platform again."
  else
    say "Switching back to visionOS failed. Open the project and use File > Build Profiles > visionOS > Switch Platform."
    if [ "$CODE" -eq 0 ]; then CODE=1; fi
  fi
fi

SHOT_COUNT=$(find "$SHOTS" -type f -name '*.png' 2>/dev/null | wc -l | tr -d ' ')
if [ "$SHOT_COUNT" -gt 0 ]; then
  say "" "Screenshots: $SHOT_COUNT files in $SHOTS"
else
  rmdir "$SHOTS" 2>/dev/null
fi
exit "$CODE"
