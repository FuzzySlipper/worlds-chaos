# Land Generation & Small-Cube Voxel Terrain

Chaos and Opportunity uses [`RustyWorlds.Land`](https://github.com/FuzzySlipper/rusty-worlds/blob/main/docs/land.md)
for seeded country geography and will render the playable environment with
**small-cube voxels** ([Rusty Engine small cubes](https://wiki.dragonden.stream/wiki/rusty-engine/small-cubes):
6.25 cm or 12.5 cm cubes drawn as merged meshes with `CubeRelief`, cube levels
for distance, and planted cube meshes for trees—not heightfields or smooth
voxels).

## Why `Chaos.Land` outputs stratified columns instead of heightfield tiles

Because terrain is realized as breakable small cubes rather than a continuous
`IHeightfieldSampler`:

1. **Stratified materials per `(x, z)` column (`ChaosColumn`).** Every query
   returns surface elevation, water surface/kind, slope, biome, rock kind, soil
   depth, and three distinct material layers (`TopMaterial`,
   `SubsurfaceMaterial`, `BedrockMaterial`). When artillery or explosives crater
   a hillside in small cubes, the voxel volume naturally exposes topsoil,
   subsoil/clay/gravel, and underlying shale/sandstone/limestone/granite.
2. **Voxel-pitch alignment and flat site pads (`ChaosSitePad`).** Small-cube
   meshing merges flat runs into minimal faces. Settlement pads (`Redgate`,
   `Northbank`, and outposts) quantize their target elevation to the cube pitch
   (12.5 cm) and blend cleanly into surrounding slopes so town yards and roads
   stay crisp, walkable, and cheap to mesh.
3. **Graded road corridors (`ChaosRoadSegment`).** Roads between settlements
   carry a half-width, blend skirt, and surface material (`RoadDirt` /
   `RoadCobble`), and can also produce `RustyWorlds.Roads.Road` polylines draped
   at land height for off-screen convoys.
4. **Engine-free determinism.** `ChaosLandRecipe` and `ChaosLand` have no
   dependency on `Rusty.Engine` and are safe to query from background worker
   threads while streaming voxel chunks. A campaign save stores only
   `LandFields` plus per-place voxel deltas (`places.md`), never generated
   chunks.

## Next integration stage (separate from Step 4)

Integrating small-cube voxel chunks into live play will be its own stage:

- Stream local small-cube voxel chunks around the player from `ChaosLand.ColumnAt(x, z)`.
- Configure `CubeRelief` per `ChaosTerrainMaterial`, vertex occlusion, and
  `SmallestCube` cube levels.
- Plant cube-mesh trees (`Graphics.CreateCubeMesh`) from biome/slope/moisture
  masks so trees break into voxel bodies when hit.
- Keep player and battle voxel edits as per-place deltas layered over
  `ChaosLand`'s deterministic baseline.
