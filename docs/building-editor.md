# Chaos Building & Town Editor

Chaos and Opportunity's Asset Studio authoring suite for destructible small-cube buildings (Phase 1, active now) and square town blocks (Phase 2, awaiting Crossroads `#12974` and Rusty Worlds `#12973`).

## Architecture (One Truth)

- **Role surfaces & half-cube reliefs:** [content/buildings/surfaces.json](../content/buildings/surfaces.json) (`surface_set` `chaos_roles`). Buildings name architectural roles (`wall`, `wall_upper`, `plinth`, `quoin`, `trim`, `beam`, `roof`, `floor`, `stair`, `door`, `shutter`, `window_frame`, `window_glass`, `chimney`, `crate`), never hard-coded town colours.
- **Town palettes:** [content/buildings/palettes.json](../content/buildings/palettes.json) maps each role to Chaos's concrete `ChaosStructureSlot` materials (`redgate`, `poor_quarter`, `rich_quarter`, `northbank`), complete with Engine half-cube surface reliefs in `ChaosVoxelPalette`.
- **Authored building files (`content/buildings/*.json`):** Standard Asset Studio Voxel Lab `voxel_model` files carrying a `chaos` metadata block (`kind`, `plot`, `front`, `palette`, `blockMetres`, `hollow`, `storeys`, `doors`, `rooms`, `spots`, `parametric`).
  - **Sculpting cubes & reliefs:** Open the **Voxel Lab** tab in Asset Studio (`preset: "voxel-kit"`), or click **Sculpt Cubes in Voxel Lab** from the Buildings tab. No second cube editor is written.
  - **Architectural metadata, palettes, variants, LODs & blast tests:** Open the **Buildings** tab in Asset Studio (`authoring/tools/cms/server.py` + `authoring/tools/cms/web/dist/buildings.mjs`).
- **Authoritative game check:** `authoring/tools/buildings/BuildingCheck` compiles against `src/Chaos` directly (`ChaosBuilding`, `ChaosBuildingValidator`, `ChaosBuildingVariants`, `ChaosBuildingLod`, `ChaosBuildingDestruction`). Studio refuses any save that fails `BuildingCheck`, detects disk changes via SHA-256 (`409 Conflict`), and locks writes on `main` unless unlocked or working in a git worktree. `scripts/check.sh` runs `BuildingCheck check content/buildings --strict` automatically.

## Order of Proofs

1. **Redgate Granary (`content/buildings/redgate_granary.json`):** Loaded directly by `ChaosStructures.AppendRedgate`; `BuildingTests.Redgate_granary_file_matches_original_hardcoded_cubes_voxel_for_voxel` proves 100% cube-for-cube identity across >200,000 12.5 cm cubes (59,325 solid cubes, 9 greedy boxes, 44 greedy faces).
2. **Cube-Size Comparison (`townhouse_125.json` vs `townhouse_0625.json`):** Same 7.5 × 7.0 × 8.0 m hollow two-storey 19th-century town house (interior floors, climbable stairs, front & back doors, recessed windows with shutters, brick chimney, 6 fixed spots) in both sizes:
   - **12.5 cm** (in land's Ring 0 + 6.25 cm half-cube relief): `36,984` solid cubes, `2,068` greedy faces. Street of 20 (5 variants × 2 palettes): `644,264` cubes, `31,190` faces, `~0.93 s` live build in Ring 0/1/2.
   - **6.25 cm** (dedicated `SpatialSession` + 3.125 cm relief): `292,835` solid cubes (`7.92×`), `3,294` greedy faces (`1.59×`), `86` chunks. Street of 20: `5,066,420` cubes, `43,730` faces, `1,300` chunks, `~4.73 s` live build.
3. **5 Parametric Variants × 2 Palettes:** `narrow`, `standard`, `cottage_one`, `tall` (3-storey hipped), and `wide_merchant` (stepped gable) generated from numbers in `ChaosBuildingVariants.cs` and swappable across `poor_quarter`, `rich_quarter`, `redgate`, and `northbank`.
4. **Doors, Floors, Stairs & Spots:** Checked by `ChaosBuildingValidator` (person doors ≥ 0.75 m, wagon gates ≥ 1.25 m, clear openings & doorsteps, hollow rooms ≥ 50% open air, climbable multi-storey stair BFS, standable spots with headroom, 6-connected ground support).
5. **Blast Holes & Distance LODs:** `ChaosBuildingDestruction` carves spherical shell cavities, flood-fills structural support from `y = 0`, marks unsupported falling cubes, and recomputes surviving roof shelter & spots. `ChaosBuildingLod` previews Near (12.5/6.25 cm), Mid (50 cm, >40 m), and Far (2 m, >180 m).

## Judge in the Running Game

In `rusty dev --live-debug`, open the console (`` ` ``) and run:

```text
chaos.compare redgate                           # Side-by-side 12.5 cm vs 6.25 cm townhouse
chaos.building townhouse_125 rich_quarter tall  # Single building + palette + variant on showcase plot
chaos.street 125 poor_quarter rich_quarter 10   # 5 variants x 2 palettes along a street (use 20 for benchmark)
chaos.street 0625 poor_quarter rich_quarter 20  # 6.25 cm street of 20 benchmark
chaos.building.clear                            # Clear showcase plot
```

## Agent & Command-Line Workflow

```bash
# Validate all buildings and variants (runs in scripts/check.sh)
dotnet authoring/tools/buildings/BuildingCheck/bin/Release/net10.0/BuildingCheck.dll check content/buildings --strict

# List, inspect, compare, blast, or render proof sheets
python3 authoring/tools/buildings/chaos_buildings.py list
python3 authoring/tools/buildings/chaos_buildings.py compare
python3 authoring/tools/buildings/chaos_buildings.py render-sheet townhouse_125 --out /tmp/townhouse-proof.png
python3 authoring/tools/buildings/chaos_buildings.py render-compare --out /tmp/cube-size-compare.png
python3 authoring/tools/buildings/chaos_buildings.py render-street --out /tmp/street-variants.png

# Studio Voxel Lab CLI check
studio voxel validate content/buildings/redgate_granary.json
studio voxel validate content/buildings/townhouse_125.json
studio voxel validate content/buildings/townhouse_0625.json
```
