#!/bin/bash
# Make this project's Library folder a link to a folder on the internal disk.
#
# Unity keeps its asset database, the index of all imported files, in the
# Library folder. That database crashes when Library is on a drive formatted
# as exFAT, which many external drives use. The project files can stay on the
# exFAT drive if Library is somewhere else. Run this script once before you
# open the project in Unity:
#
#   bash setup-library.sh
#
# Each copy of the project gets its own folder:
#
#   ~/Library/Caches/MultiZone/<code>/Library
#
# The code is the first 8 characters that "pwd -P | shasum" prints in the
# project folder, so it changes when the project path changes. To use another
# folder, set MZ_LIBRARY_DIR to an absolute path, for example:
#
#   MZ_LIBRARY_DIR="$HOME/UnityLibraries/MultiZone/Library" bash setup-library.sh
#
# The script writes a file named .multizone-project in the folder that holds
# the Library folder. That file holds the path of the project that owns the
# folder, and the script will not link a project to a folder that another
# project owns. If you set MZ_LIBRARY_DIR, give each project a folder of its
# own, as in the example above. The script also refuses a folder that sits
# directly inside another Unity project, such as that project's own Library.
#
# If Library already links to a Unity Library folder that no other project
# owns, and the new folder does not exist yet, the script moves the old folder
# to the new place on the same disk, so Unity does not import everything again.
#
# The script never deletes anything, and it refuses to run while Unity has
# the project open. Library only holds files that Unity can rebuild, so the
# target folder is safe to delete when Unity is closed. After you delete it,
# run this script again before you open Unity. After you copy the project to
# another place, delete the Library link in the copy and run this script there.
#
# The script exits with 0 when Library is ready, 1 when it refuses or a
# command fails, and 2 when it gets arguments it does not know or a shell
# other than bash runs it.

if [ -z "${BASH_VERSION:-}" ]; then
  echo "Run this script with bash, for example: bash setup-library.sh" >&2
  exit 2
fi
set -eu
unset CDPATH

NOTE_NAME=.multizone-project
LSOF="$(command -v lsof || echo /usr/sbin/lsof)"

say() { printf '%s\n' "$@"; }
refuse() { printf '%s\n' "$@" >&2; exit 1; }

usage() {
  say "Usage: bash setup-library.sh" \
      "It links Library to a folder on the internal disk. Set MZ_LIBRARY_DIR to an absolute path to choose the folder."
}

if [ $# -gt 0 ]; then
  case "$1" in
    -h|--help) usage; exit 0 ;;
  esac
  say "setup-library.sh takes no arguments." >&2
  usage >&2
  exit 2
fi

# Succeed if an existing path is on a drive formatted as exFAT or FAT.
on_fat_drive() {
  df -P -T exfat,msdos "$1" >/dev/null 2>&1
}

# Print the numbers of the processes that have any of the given files open.
held_by() {
  "$LSOF" -t -- "$@" 2>/dev/null | sort -u | tr '\n' ' ' | sed 's/ $//'
}

# Print the processes that have the asset database files of a Library folder open.
library_users() {
  held_by "$1/SourceAssetDB" "$1/SourceAssetDB-lock" "$1/ArtifactDB" "$1/ArtifactDB-lock"
}

# Succeed if a folder looks like a Unity Library folder.
looks_like_library() {
  local name
  for name in SourceAssetDB ArtifactDB ScriptAssemblies PackageCache; do
    if [ -e "$1/$name" ]; then return 0; fi
  done
  return 1
}

is_empty() {
  [ -z "$(ls -A "$1")" ]
}

# Succeed if the folder that holds a path is a Unity project.
in_unity_project() {
  [ -d "${1%/*}/Assets" ] && [ -d "${1%/*}/ProjectSettings" ]
}

# Succeed if the second path is the first path or inside it.
is_inside() {
  case "$2/" in
    "${1%/}/"*) return 0 ;;
  esac
  return 1
}

# Print the real path of a folder that may not exist yet. That is the real
# path of the nearest folder above it that exists, followed by the rest. If a
# part of the path is a file or a link to nothing, print that part and fail.
real_path() {
  local path="$1" rest="" result
  while [ ! -d "$path" ]; do
    if [ -e "$path" ] || [ -L "$path" ]; then
      printf '%s\n' "$path"
      return 1
    fi
    rest="/${path##*/}$rest"
    path="${path%/*}"
    if [ -z "$path" ]; then path=/; fi
  done
  if ! path="$(cd -- "$path" && pwd -P)"; then
    printf '%s\n' "$1"
    return 1
  fi
  if [ "$path" = / ]; then path=""; fi
  result="$path$rest"
  printf '%s\n' "${result:-/}"
}

# Print the nearest folder at or above a path that exists.
existing_part() {
  local path="$1"
  while [ ! -d "$path" ]; do
    path="${path%/*}"
    if [ -z "$path" ]; then path=/; fi
  done
  printf '%s\n' "$path"
}

# Print the path of the owner note for a Library folder. It sits next to it.
note_for() {
  printf '%s\n' "${1%/*}/$NOTE_NAME"
}

# Print the project path that the owner note names for a Library folder, if any.
owner_of() {
  local note
  note="$(note_for "$1")"
  if [ -f "$note" ]; then head -n 1 "$note"; fi
}

# The project folder is the folder that holds this script. If the script was
# started through a link, follow the link to the real script first.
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
SCRIPT_DIR="$(dirname "$SRC")"
PROJECT="$(cd -- "$SCRIPT_DIR" && pwd -P)"
PROJECT_AS_TYPED="$(cd -- "$SCRIPT_DIR" && pwd -L)"
if [ ! -f "$PROJECT/ProjectSettings/ProjectVersion.txt" ]; then
  refuse "The folder $PROJECT is not a Unity project, because it has no ProjectSettings/ProjectVersion.txt." \
         "Run the setup-library.sh that sits in the MultiZone project folder."
fi
cd -- "$PROJECT"

# 1. Unity must not have the project open, because it keeps files in Library open.
if [ -e Temp/UnityLockfile ]; then
  if [ ! -x "$LSOF" ]; then
    refuse "Temp/UnityLockfile exists, and the script cannot check whether Unity holds it, because lsof is missing." \
           "Close Unity and run this script again."
  fi
  PIDS="$(held_by Temp/UnityLockfile)"
  if [ -n "$PIDS" ]; then
    refuse "Unity has this project open (process $PIDS). Close Unity and run this script again."
  fi
fi

# 2. A real Library folder or a file named Library is left alone.
if [ ! -L Library ] && [ -d Library ]; then
  if on_fat_drive "$PROJECT"; then
    refuse "Library is a real folder here, not a link, and this drive is formatted as exFAT or FAT, where Unity's asset database crashes." \
           "Close Unity, delete the Library folder (Unity can rebuild it), and run this script again."
  fi
  say "Library is a real folder here, not a link. This drive is not formatted as exFAT or FAT, so Unity can keep Library here, and you do not need this script." \
      "Nothing was changed."
  exit 0
fi
if [ ! -L Library ] && [ -e Library ]; then
  refuse "Library is a file here, not a folder or a link. Move it out of the project and run this script again."
fi

# 3. Work out the target folder and check that it is safe to use.
case "${HOME:-}" in
  /*) ;;
  *) refuse "HOME must be set to an absolute path." ;;
esac
if [ -n "${MZ_LIBRARY_DIR:-}" ]; then
  GIVEN="$MZ_LIBRARY_DIR"
  HINT="Set MZ_LIBRARY_DIR to a folder of its own, or leave it unset to use this project's default folder."
else
  CODE="$(printf '%s\n' "$PROJECT" | shasum | cut -c1-8)"
  GIVEN="$HOME/Library/Caches/MultiZone/$CODE/Library"
  HINT="Set MZ_LIBRARY_DIR to a folder of its own."
fi

case "$GIVEN" in
  /*) ;;
  "~"*) refuse "MZ_LIBRARY_DIR must be an absolute path, which means it starts with /. It is now set to \"$GIVEN\"." \
               "The shell does not replace ~ with your home folder inside quotes, so write \$HOME instead." ;;
  *) refuse "MZ_LIBRARY_DIR must be an absolute path, which means it starts with /. It is now set to \"$GIVEN\"." ;;
esac

# Turn repeated slashes into one, and remove slashes at the end.
GIVEN="$(printf '%s' "$GIVEN" | tr -s /)"
while [ "${#GIVEN}" -gt 1 ] && [ "${GIVEN%/}" != "$GIVEN" ]; do GIVEN="${GIVEN%/}"; done
case "$GIVEN/" in
  */./*|*/../*) refuse "MZ_LIBRARY_DIR must not use . or .. as a folder name. It is now set to \"$GIVEN\"." ;;
esac

# Check the path as typed, so that a path into the Library link counts as inside.
for P in "$PROJECT" "$PROJECT_AS_TYPED"; do
  if [ "$GIVEN" = "$P" ]; then
    refuse "The Library folder must be outside the project, but $GIVEN is the project folder itself." \
           "Choose a folder on the internal disk, outside the project."
  fi
  if is_inside "$P" "$GIVEN"; then
    refuse "The Library folder must be outside the project, but $GIVEN is inside $P." \
           "Choose a folder on the internal disk, outside the project."
  fi
done

if ! TARGET="$(real_path "$GIVEN")"; then
  if [ -L "$TARGET" ] && [ ! -e "$TARGET" ]; then
    refuse "$TARGET is a link to something that does not exist, so it cannot hold the Library folder. $HINT"
  elif [ -e "$TARGET" ] && [ ! -d "$TARGET" ]; then
    refuse "$TARGET is a file, not a folder, so it cannot hold the Library folder. $HINT"
  fi
  refuse "The script could not open the folder $TARGET."
fi

if [ "$TARGET" = "$PROJECT" ]; then
  refuse "The Library folder must be outside the project, but $TARGET is the project folder itself." \
         "Choose a folder on the internal disk, outside the project."
fi
if is_inside "$PROJECT" "$TARGET"; then
  refuse "The Library folder must be outside the project, but $TARGET is inside $PROJECT." \
         "Choose a folder on the internal disk, outside the project."
fi
if is_inside "$TARGET" "$PROJECT"; then
  refuse "The Library folder must not hold the project, but $TARGET holds $PROJECT." \
         "Choose a folder of its own, outside the project."
fi
EXISTING="$(existing_part "$TARGET")"
if on_fat_drive "$EXISTING"; then
  refuse "$TARGET is on a drive formatted as exFAT or FAT, where Unity's asset database crashes." \
         "Choose a folder on the internal disk."
fi

if in_unity_project "$TARGET"; then
  refuse "The folder $TARGET is inside the Unity project at ${TARGET%/*}, so it may be that project's own Library folder." \
         "Two projects must not share one Library folder. $HINT"
fi

NOTE="$(note_for "$TARGET")"
OWNER="$(owner_of "$TARGET")"
if [ -n "$OWNER" ] && [ "$OWNER" != "$PROJECT" ]; then
  refuse "The folder $TARGET belongs to the project at $OWNER, as the file $NOTE says." \
         "Two projects must not share one Library folder. $HINT"
fi

# An existing target that no project owns must be empty or a Library folder
# that no other Unity is using.
check_existing_target() {
  local users
  if [ "$OWNER" = "$PROJECT" ] || is_empty "$TARGET"; then return 0; fi
  if ! looks_like_library "$TARGET"; then
    refuse "The folder $TARGET already holds files, and they do not look like a Unity Library folder." \
           "$HINT"
  fi
  users="$(library_users "$TARGET")"
  if [ -n "$users" ]; then
    refuse "Another Unity program (process $users) has files in $TARGET open, so another project uses that folder." \
           "Two projects must not share one Library folder. $HINT"
  fi
}

NOTE_WRITTEN=no
write_note() {
  if [ ! -f "$NOTE" ]; then
    mkdir -p "$(dirname "$TARGET")"
    printf '%s\n' "$PROJECT" > "$NOTE"
    NOTE_WRITTEN=yes
  fi
}

report_note() {
  if [ "$NOTE_WRITTEN" = yes ]; then
    say "The file $NOTE now records that this Library folder belongs to the project at $PROJECT."
  fi
}

# 4. Find the real path of the folder that Library links to now, if any.
OLD=""
if [ -L Library ]; then
  if [ -d Library ]; then
    OLD="$(cd Library && pwd -P)"
  else
    OLD_TEXT="$(readlink Library)"
    case "$OLD_TEXT" in
      /*) ;;
      *) OLD_TEXT="$PROJECT/$OLD_TEXT" ;;
    esac
    OLD="$(real_path "$OLD_TEXT")" || OLD="$OLD_TEXT"
  fi
fi

# The old and the new folder must not be inside each other.
if [ -n "$OLD" ] && [ "$OLD" != "$TARGET" ]; then
  if is_inside "$OLD" "$TARGET"; then
    refuse "$TARGET is inside $OLD, the folder that Library links to now." \
           "Choose a folder outside it."
  fi
  if is_inside "$TARGET" "$OLD"; then
    refuse "$OLD, the folder that Library links to now, is inside $TARGET." \
           "Choose a folder that does not hold it."
  fi
fi

# 5. Library already links to the target.
if [ -n "$OLD" ] && [ "$OLD" = "$TARGET" ]; then
  if [ -d "$TARGET" ]; then
    check_existing_target
    write_note
    say "Library already links to $TARGET."
  else
    mkdir -p "$TARGET"
    write_note
    say "Library links to $TARGET, but that folder did not exist." \
        "The script made the folder again, so Unity will import the whole project when you open it."
  fi
  report_note
  exit 0
fi

# 6. Decide whether to move the old folder to the target, or to leave it.
TARGET_IS_NEW=yes
if [ -d "$TARGET" ]; then
  check_existing_target
  TARGET_IS_NEW=no
fi

MOVE=no
OLD_REMARK=""
if [ -n "$OLD" ]; then
  if [ ! -d "$OLD" ]; then
    OLD_REMARK="That folder does not exist any more."
  else
    OLD_OWNER="$(owner_of "$OLD")"
    if [ -n "$OLD_OWNER" ] && [ "$OLD_OWNER" != "$PROJECT" ]; then
      OLD_REMARK="That folder belongs to the project at $OLD_OWNER, so the script left it in place."
    elif is_empty "$OLD"; then
      OLD_REMARK="That folder is empty, so the script left it in place."
    elif ! looks_like_library "$OLD"; then
      OLD_REMARK="That folder does not look like a Unity Library folder, so the script left it in place."
    elif is_inside "$OLD" "$PROJECT"; then
      OLD_REMARK="That folder holds the project, so the script left it in place."
    elif in_unity_project "$OLD"; then
      OLD_REMARK="That folder is inside the Unity project at ${OLD%/*}, so the script left it in place."
    else
      OLD_USERS="$(library_users "$OLD")"
      if [ -n "$OLD_USERS" ]; then
        OLD_REMARK="Another Unity program (process $OLD_USERS) has files in that folder open, so the script left it in place."
      elif [ "$TARGET_IS_NEW" = no ]; then
        OLD_REMARK="The script left that folder in place, because $TARGET already existed. If no other project uses the old folder, you can delete it when Unity is closed."
      elif [ "$(stat -f %d "$OLD")" != "$(stat -f %d "$EXISTING")" ]; then
        OLD_REMARK="That folder is on another drive, so the script did not move it. If no other project uses it, you can delete it when Unity is closed."
      else
        MOVE=yes
      fi
    fi
  fi
fi

# 7. Make the changes: the owner note, the folder, and then the link.
mkdir -p "$(dirname "$TARGET")"
write_note
if [ "$MOVE" = yes ]; then
  if [ -e "$TARGET" ] || [ -L "$TARGET" ]; then
    refuse "$TARGET appeared while the script was running. Nothing was moved. Run this script again."
  fi
  mv "$OLD" "$TARGET"
elif [ "$TARGET_IS_NEW" = yes ]; then
  mkdir "$TARGET"
fi
ln -sfn "$TARGET" Library

if [ "$MOVE" = yes ]; then
  say "Moved the Library folder from $OLD to $TARGET, so Unity does not need to import the project again."
fi
say "Library now links to $TARGET."
if [ -n "$OLD" ] && [ "$MOVE" = no ]; then
  say "It linked to $OLD before. $OLD_REMARK"
fi
if [ "$MOVE" = no ] && is_empty "$TARGET"; then
  say "The folder is empty, so Unity will import the whole project when you open it."
fi
report_note
exit 0
