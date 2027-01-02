#!/usr/bin/env bash
# Default check, matching GitHub Actions: stage the game (including TypeScript UI) and run headless tests
# against the pinned Rusty Engine and Rusty Worlds releases.
#
#   scripts/check.sh          everything
#   scripts/check.sh walk     the Northbank walk, town blocks, Winter Porte, demolition and player view
#   scripts/check.sh terrain  the other VoxelTerrainTests, land, rock, water and building studies
#   scripts/check.sh long     the long-running simulation, economy, living, mortality and save classes
#   scripts/check.sh combat   firearms, melee, duels, artillery, powder/fire, spells and fight saves
#   scripts/check.sh travel   convoy robbery, sightings, ambush and map/field travel
#   scripts/check.sh rest     every other test, so a new one is never left out, and the buildings
#
# GitHub runs walk, terrain, long, combat, travel and rest side by side, each on a machine of its own.
set -euo pipefail
cd "$(dirname "$0")/.."
unset WorldsSource

# Run the Winter Porte streaming walk and wardrobe/people checks with the other district walks.
# Keep the classes sharing LandTests.ReadOnlySeed in the same process.
walk=(.VoxelTerrainTests.Walking_granary_to_northbank_with_real_workers .FerryTownTests.Valley_town_stays_dormant .TownBlockTests. .FerryLayoutTests. .FerryHouseTests. .DistrictTests. .DemolitionTests. .WinterPorteTownTests. .ReliefMapTests. .PeopleRecipesTests. .PeopleRendererTests. .AncestryTests. .WorkingTests. .OrchardCastTests. .PlayerViewTests.)
terrain=(.VoxelTerrainTests. .LandTests. .GroundDetailTests. .InlandWaterTests. .OceanCoastTests. .RockTests. .RockLightTests. .FerryTownTests. .RoadNetworkTests. .SignpostTravelTests. .BuildingStudyTests.)
long=(.CottagePartyTests. .GrainEconomyTests. .PostsSuccessionTests. .WagonRoadTests. .SavingTests. .LivingTests. .MortalityTests.)
combat=(.TownFireTests. .TownShotTests. .CannonTests. .FightSaveTests. .IndependentHandsTests. .MageTests. .MeleeTests. .PlayerCastingTests. .PowderAndFireTests. .PowderTests. .RangeTests. .ReloadTests. .SpellFolioTests. .DuelTests.)
travel=(.ConvoyRobberyLoopTests. .MapTravelTests. .FieldTravelTests. .WagonSightingsTests. .RoadBandAmbushTests.)

only() { local filter; printf -v filter '|FullyQualifiedName~%s' "$@"; echo "${filter:1}"; }
allBut() { local filter; printf -v filter '&FullyQualifiedName!~%s' "$@"; echo "${filter:1}"; }

part=${1:-everything}
case $part in
  everything) tests=() ;;
  walk) tests=(--filter "$(only "${walk[@]}")") ;;
  terrain) tests=(--filter "($(only "${terrain[@]}"))&$(allBut "${walk[@]}")") ;;
  long) tests=(--filter "$(only "${long[@]}")") ;;
  combat) tests=(--filter "$(only "${combat[@]}")") ;;
  travel) tests=(--filter "$(only "${travel[@]}")") ;;
  rest) tests=(--filter "$(allBut "${walk[@]}" "${terrain[@]}" "${long[@]}" "${combat[@]}" "${travel[@]}")") ;;
  *) echo "There is no part '$part': walk, terrain, long, combat, travel, rest, or none for everything." >&2; exit 2 ;;
esac

CI=true dotnet build src/Chaos/Chaos.csproj --nologo -t:StageRustyEngineCoreClrProduct
if [[ $part == everything || $part == rest ]]; then
  CI=true dotnet build -c Release authoring/tools/buildings/BuildingCheck --nologo
  dotnet authoring/tools/buildings/BuildingCheck/bin/Release/net10.0/BuildingCheck.dll check content/buildings --strict
  node --test scripts/test-ui-projection.mjs
fi
# Keep individual timings in the Actions log even if the job times out,
# and fail fast with the hanging test's name instead of burning the whole job budget.
if [[ ${GITHUB_ACTIONS:-} == true ]]; then tests+=(--logger "console;verbosity=normal"); fi
CI=true dotnet test tests/Chaos.Tests --nologo --blame-hang-timeout 8m --blame-hang-dump-type none "${tests[@]}" -- RunConfiguration.TreatNoTestsAsError=true
