#!/usr/bin/env bash
# Builds Rattlebone Manor with FirCheckBuilder.BuildMansion inside the simulator and plays it. Needs: mono-mcs mono-runtime
set -e
HERE="$(cd "$(dirname "$0")" && pwd)"
OUT="$(mktemp -d)"
ED="$HERE/../../Assets/FirHorror/Editor"
mcs -langversion:7.2 -d:UNITY_EDITOR -nowarn:0169,0414,0649,0219,0067,0108,0114,0162 -out:"$OUT/mansion.exe" \
    "$HERE/sim_runtime.cs" "$HERE/sim_editor.cs" "$HERE/sim_mansion.cs" \
    "$ED/FirCheckBuilder.cs" "$ED/FirExpansion.cs" "$ED/FirExpansion2.cs" "$ED/FirExpansion3.cs" "$ED/FirRooms.cs" "$ED/FirOrlando.cs" \
    "$ED/FirRooms2.cs" "$ED/FirRooms3.cs" "$ED/FirTownInteriors.cs" "$ED/FirZoo.cs" "$ED/FirWings4.cs" "$ED/FirOptimize.cs" "$ED/FirMansion.cs" "$ED/FirMansionGames.cs" \
    "$HERE/../../Assets/FirHorror/Scripts/"*.cs
FIR_PROJECT="$HERE/../.." mono "$OUT/mansion.exe" "$@"
