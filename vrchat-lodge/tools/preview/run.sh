#!/usr/bin/env bash
# Builds the world outside Unity (Mono) and renders preview shots with three.js in headless Chromium.
# Needs mono/mcs, node and Playwright's Chromium. Usage: tools/preview/run.sh [shot-name-filter]
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
lodge="$here/../../Assets/PinecrestLodge"
work="$here/web/data"; mkdir -p "$work" "$here/../../previews"
mcs -langversion:experimental -nowarn:0414,0169,0649,0219,0618,0067,0108,0114 -out:"$here/preview.exe" -define:UNITY_EDITOR \
    "$here/Real.cs" "$here/Stubs2.cs" "$here/Harness.cs" "$lodge"/Scripts/*.cs "$lodge"/Editor/*.cs
mono "$here/preview.exe" "$work" > /dev/null
cd "$here/web"
[ -d node_modules/three ] || npm install --silent
node shots.js "$here/../../previews" "${1:-}"
