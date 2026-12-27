#!/usr/bin/env bash
# Default check, matching GitHub Actions: stage the game (including TypeScript UI) and run headless tests
# against the pinned Rusty Engine and Rusty Worlds releases.
set -euo pipefail
cd "$(dirname "$0")/.."
unset WorldsSource

CI=true dotnet build src/Chaos/Chaos.csproj --nologo -t:StageRustyEngineCoreClrProduct
CI=true dotnet build -c Release authoring/tools/buildings/BuildingCheck --nologo
dotnet authoring/tools/buildings/BuildingCheck/bin/Release/net10.0/BuildingCheck.dll check content/buildings --strict
CI=true dotnet test tests/Chaos.Tests --nologo
