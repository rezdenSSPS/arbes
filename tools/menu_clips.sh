#!/bin/zsh
# Records the main-menu background video clips (Assets/Resources/MenuClips) from real matches with bots.
# One Unity batch run per map / mode; two 6-second clips each; see Assets/Editor/MenuShotsCapture.Clips.cs.
# Usage: tools/menu_clips.sh [index ...]   (indexes into combos below, default all;
#        the project must not be open in the Unity editor)
U=${UNITY:-/Applications/Unity/Hub/Editor/6000.6.8f1/Unity.app/Contents/MacOS/Unity}
cd "$(dirname "$0")/.."
# map  mode  weapon  delay      (modes: 1 FFA, 2 TDM, 5 CTF, 6 DOM, 8 Bomb, 9 VIP; maps: 0 Town, 1 Warehouse, 2 Outpost, 3 Forest, 4 Harbor, 5 Alpine)
combos=(
  "0 2 5 0"
  "1 1 3 0"
  "2 6 6 0"
  "3 8 8 8"
  "0 5 2 0"
  "3 2 9 0"
  "2 9 0 8"
  "1 6 4 0"
  "4 2 6 0"
  "5 6 8 0"
  "4 5 3 0"
  "5 2 9 0"
)
pick=(${@:-$(seq 1 ${#combos})})
for k in $pick; do
  set -- ${=combos[$k]}
  echo "map $1 mode $2"
  "$U" -batchmode -projectPath "$PWD" -executeMethod AirsoftFPS.Editor.MenuShotsCapture.RunBatch -shotVideo 1 \
    -shotMode $2 -shotMap $1 -shotWeapon $3 -shotDelay $4 -shotSeed $RANDOM -logFile "$PWD/Logs/menuclips_m$1_g$2.log"
  grep -E "Menu clip|Menu shots|error CS" "$PWD/Logs/menuclips_m$1_g$2.log"
done
