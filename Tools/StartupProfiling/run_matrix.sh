#!/usr/bin/env bash
# Startup measurement matrix for the DeepMine standalone player.
# Usage: run_matrix.sh <label>[,<label>...] <buildDir>[,<buildDir>...] <outRoot> <warmRuns> <coldRuns> [workers...]
#   label/buildDir : one or more builds (folders with DeepMine.exe, release). With several builds every configuration is run
#                    for each build back to back (A B, then B A for the next repetition), so slow drift of the machine (heat,
#                    background work) lands on both builds alike. Use this for before/after comparisons.
#   outRoot        : results go to <outRoot>/<label>/<scenario>_<workers>_<start>_<run>/ (an existing run folder is never
#                    reused: the script stops instead).
#   Saves for the "load" scenario are prepared once per worker count in <outRoot>/saves/<workers>/ (dmMakeSave, first
#   build) and copied into every run, so every build loads the very same file.
# Cold start: the player runs from a fresh hard-linked copy of the build at a new, unique path. The D3D12 shader cache (and
# the driver's per-application cache) are keyed by executable path, so the copy starts with empty shader caches without
# deleting anything shared. The OS file cache cannot be flushed without administrator rights, so build files may still be
# in memory; this is recorded in the report as a condition.
# Warm start: the same path is launched again after at least one previous launch.
# Input is isolated inside the player (mouse/keyboard devices disabled), so using the PC does not disturb the runs.
# Extra player arguments for every run: EXTRA_ARGS="..."; for one label only: ARGS_<label>="...". Labels must be valid shell
# names (letters, digits, _). The same build may be listed under several labels to compare arguments (A/B of a setting).
# The warm-up launch of each label gets the same extra arguments as its measured runs.
# Record length: RECORD_SECONDS (default 20).
set -u
IFS=',' read -r -a LABELS <<< "$1"
IFS=',' read -r -a BUILDS <<< "$2"
ROOT="$3"; WARM="$4"; COLD="$5"; shift 5
WORKERS="${*:-1 100 500 1000}"
RECORD="${RECORD_SECONDS:-20}"
EXTRA="${EXTRA_ARGS:-}"
if [ "${#LABELS[@]}" -ne "${#BUILDS[@]}" ]; then
  echo "labels and builds differ in count"; exit 1
fi
for l in "${LABELS[@]}"; do
  if [[ ! "$l" =~ ^[A-Za-z_][A-Za-z0-9_]*$ ]]; then
    echo "label '$l' must be a valid shell name (letters, digits, _)"; exit 1
  fi
done
mkdir -p "$ROOT/saves" "$ROOT/coldcopies"
for l in "${LABELS[@]}"; do mkdir -p "$ROOT/$l"; done
winpath() { cygpath -w "$1"; }

prepare_save() {
  local n="$1"
  local dir="$ROOT/saves/$n"
  if [ -f "$dir/slot0.json" ]; then return; fi
  mkdir -p "$dir"
  "${BUILDS[0]}/DeepMine.exe" -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -dmNewGame -dmSaveDir "$(winpath "$dir")" \
    -dmMakeSave "$n" -dmMakeSaveSeconds 60 -logFile "$(winpath "$dir")\\make.log" > /dev/null
  if [ ! -f "$dir/slot0.json" ]; then
    echo "save $n was not written (see $dir/make.log)"; exit 1
  fi
  echo "save $n: $(ls "$dir")"
}

run_one() {
  local label="$1" exe="$2" scenario="$3" n="$4" start="$5" r="$6"
  local dir="$ROOT/$label/${scenario}_${n}_${start}_${r}"
  if [ -e "$dir" ]; then
    echo "$dir already exists: use a new label"; exit 1
  fi
  mkdir -p "$dir"
  local args=(-screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -dmStartupProfile "$(winpath "$dir")" -dmRecordSeconds "$RECORD"
    -dmScenario "$scenario" -dmWorkers "$n" -dmStart "$start" -dmRun "$r" -logFile "$(winpath "$dir")\\player.log")
  if [ "$scenario" = "new" ]; then
    args+=(-dmNewGame -dmSaveDir "$(winpath "$TEMP")\\dm_profile_new")
  else
    local sv="$dir/save"
    mkdir -p "$sv"
    if ! cp "$ROOT/saves/$n/slot0.json" "$sv/slot0.json"; then
      echo "no save for $n workers"; exit 1
    fi
    args+=(-dmSaveDir "$(winpath "$sv")")
  fi
  local per="ARGS_${label}"
  # shellcheck disable=SC2086
  "$exe" "${args[@]}" $EXTRA ${!per:-} > /dev/null
  echo "$(date +%H:%M:%S) $label $scenario $n $start run $r -> $(test -f "$dir/frames.csv" && echo ok || echo MISSING)"
}

# Build order for repetition r: forward on odd repetitions, reversed on even ones.
order() {
  local r="$1"
  local k
  if [ $((r % 2)) -eq 1 ]; then
    for k in $(seq 0 $((${#LABELS[@]} - 1))); do echo "$k"; done
  else
    for k in $(seq $((${#LABELS[@]} - 1)) -1 0); do echo "$k"; done
  fi
}

for n in $WORKERS; do prepare_save "$n"; done

# Warm runs: one launch of every build first so every configuration starts warm, then interleave configurations per repetition.
for k in $(seq 0 $((${#LABELS[@]} - 1))); do
  per="ARGS_${LABELS[$k]}"
  # shellcheck disable=SC2086
  "${BUILDS[$k]}/DeepMine.exe" -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -dmNewGame -dmSaveDir "$(winpath "$TEMP")\\dm_profile_new" \
    -dmStartupProfile "$(winpath "$ROOT/${LABELS[$k]}")\\_warmup" -dmRecordSeconds 3 -logFile "$(winpath "$ROOT/${LABELS[$k]}")\\_warmup.log" $EXTRA ${!per:-} > /dev/null
done
for r in $(seq 1 "$WARM"); do
  for scenario in new load; do
    for n in $WORKERS; do
      for k in $(order "$r"); do run_one "${LABELS[$k]}" "${BUILDS[$k]}/DeepMine.exe" "$scenario" "$n" warm "$r"; done
    done
  done
done
# Cold runs: a new hard-linked copy (new, unique path) per run.
stamp="$(date +%Y%m%d%H%M%S)_$$"
for r in $(seq 1 "$COLD"); do
  for scenario in new load; do
    for n in $WORKERS; do
      for k in $(order "$r"); do
        copy="$ROOT/coldcopies/${LABELS[$k]}_${scenario}_${n}_${r}_${stamp}"
        if [ -e "$copy" ]; then
          echo "$copy already exists"; exit 1
        fi
        cp -al "${BUILDS[$k]}" "$copy"
        if [ "$(stat -c %i "$copy/DeepMine.exe")" != "$(stat -c %i "${BUILDS[$k]}/DeepMine.exe")" ]; then
          echo "$copy is not a hard link of ${BUILDS[$k]}"; exit 1
        fi
        run_one "${LABELS[$k]}" "$copy/DeepMine.exe" "$scenario" "$n" cold "$r"
      done
    done
  done
done
