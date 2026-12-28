#!/usr/bin/env bash
# Default check, matching GitHub Actions: stage the game (including TypeScript UI) and run headless tests
# against the pinned Rusty Engine and Rusty Worlds releases.
#
#   scripts/check.sh              everything
#   scripts/check.sh country      only that part of the tests; GitHub runs each part on a machine of its own
#   scripts/check.sh convoys
#   scripts/check.sh rest         every test class not named below, so a new one is never left out, and the buildings
set -euo pipefail
cd "$(dirname "$0")/.."
unset WorldsSource

# The test classes that take longest, dealt out so that the parts take about as long as each other.
country=(VoxelTerrainTests SavingTests DuelTests)
convoys=(CottagePartyTests GrainEconomyTests PostsSuccessionTests WagonRoadTests)

only() { local filter; printf -v filter '|FullyQualifiedName~.%s.' "$@"; echo "${filter:1}"; }
allBut() { local filter; printf -v filter '&FullyQualifiedName!~.%s.' "$@"; echo "${filter:1}"; }

part=${1:-everything}
case $part in
  everything) tests=() ;;
  country) tests=(--filter "$(only "${country[@]}")") ;;
  convoys) tests=(--filter "$(only "${convoys[@]}")") ;;
  rest) tests=(--filter "$(allBut "${country[@]}" "${convoys[@]}")") ;;
  *) echo "There is no part '$part': country, convoys, rest, or none for everything." >&2; exit 2 ;;
esac

CI=true dotnet build src/Chaos/Chaos.csproj --nologo -t:StageRustyEngineCoreClrProduct
if [[ $part == everything || $part == rest ]]; then
  CI=true dotnet build -c Release authoring/tools/buildings/BuildingCheck --nologo
  dotnet authoring/tools/buildings/BuildingCheck/bin/Release/net10.0/BuildingCheck.dll check content/buildings --strict
fi
CI=true dotnet test tests/Chaos.Tests --nologo "${tests[@]}"
