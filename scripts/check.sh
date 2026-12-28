#!/usr/bin/env bash
# Default check, matching GitHub Actions: stage the game (including TypeScript UI) and run headless tests
# against the pinned Rusty Engine and Rusty Worlds releases.
#
#   scripts/check.sh          everything
#   scripts/check.sh walk     only the walk from the granary to Northbank, by far the longest test
#   scripts/check.sh terrain  the rest of VoxelTerrainTests (runs sequentially inside one class)
#   scripts/check.sh long     the long-running classes named below
#   scripts/check.sh rest     every other test, so a new one is never left out, and the buildings
#
# GitHub runs walk, terrain, long and rest side by side, each on a machine of its own.
set -euo pipefail
cd "$(dirname "$0")/.."
unset WorldsSource

# Tests are picked by a part of their full name. Whatever isn't named here is in the rest.
walk=(.VoxelTerrainTests.Walking_granary_to_northbank_with_real_workers)
terrain=(.VoxelTerrainTests.)
long=(.CottagePartyTests. .GrainEconomyTests. .PostsSuccessionTests. .WagonRoadTests. .SavingTests. .DuelTests.)

only() { local filter; printf -v filter '|FullyQualifiedName~%s' "$@"; echo "${filter:1}"; }
allBut() { local filter; printf -v filter '&FullyQualifiedName!~%s' "$@"; echo "${filter:1}"; }

part=${1:-everything}
case $part in
  everything) tests=() ;;
  walk) tests=(--filter "$(only "${walk[@]}")") ;;
  terrain) tests=(--filter "$(only "${terrain[@]}")&$(allBut "${walk[@]}")") ;;
  long) tests=(--filter "$(only "${long[@]}")") ;;
  rest) tests=(--filter "$(allBut "${terrain[@]}" "${long[@]}")") ;;
  *) echo "There is no part '$part': walk, terrain, long, rest, or none for everything." >&2; exit 2 ;;
esac

CI=true dotnet build src/Chaos/Chaos.csproj --nologo -t:StageRustyEngineCoreClrProduct
if [[ $part == everything || $part == rest ]]; then
  CI=true dotnet build -c Release authoring/tools/buildings/BuildingCheck --nologo
  dotnet authoring/tools/buildings/BuildingCheck/bin/Release/net10.0/BuildingCheck.dll check content/buildings --strict
fi
CI=true dotnet test tests/Chaos.Tests --nologo "${tests[@]}" -- RunConfiguration.TreatNoTestsAsError=true
