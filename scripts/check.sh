#!/usr/bin/env bash
# Default check, matching GitHub Actions: stage the game (including TypeScript UI) and run headless tests
# against the pinned Rusty Engine and Rusty Worlds releases.
set -euo pipefail
cd "$(dirname "$0")/.."
unset WorldsSource

CI=true dotnet build src/Chaos/Chaos.csproj --nologo -t:StageRustyEngineCoreClrProduct
CI=true dotnet test tests/Chaos.Tests --nologo
