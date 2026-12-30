# Temporary buildings

Ordinary country play starts with **test buildings off**. The nine
[districts](valley-districts.md), Redgate and Northbank are world content.
The range, its targets, and the Northbank loading door also remain in the
world. Visiting the shooting range does not place a practice barn.

Use **~ → Studies → Test buildings · status** or `chaos.studies status`
to see what is active. **Clear test buildings · return to Redgate**
(`chaos.studies off`) removes the active preview. It is safe to run again
when nothing is active. Ordinary site jumps and road travel also clear
the preview. An explicit study command can start it again.

| Study | Start it with | What goes away |
| --- | --- | --- |
| Cottage | `chaos.goto cottage`, `chaos.goto latch`, `chaos.home`, `chaos.row`, `chaos.porte winter` or another cottage study | Separate scene, door mesh, fittings, lights, vegetation clearing and any seasonal replacement of the live town |
| SupplyBarn | `chaos.goto kegs`, `chaos.goto barn` or `chaos.goto fire` | The range barn stamp in the terrain rings |
| Showcase | `chaos.building`, `chaos.compare` or `chaos.street` | The Redgate preview platform, stamped buildings and separate fine scene |
| TownBlock | `chaos.town 7` | The temporary walk, its clearing and suppression of the real district |

## Adding a preview

Keep its lifetime with [the country study code](../src/Chaos/Voxels/ChaosVoxelCountry.Studies.cs).
Start it only from an explicit preview action. End the previous study
first. Give `StopStudy` the matching teardown, including any registrations
in the terrain sampler and any trees, grass or town meshes it displaced.
Removing a drawing alone can let a ring rebuild put the structure back.
Keep reads such as status, camera updates and world publication passive.

The normal save does not install test buildings. A save made inside the
dedicated cottage party still restores that mode through `InParty`.
Clearing a study does not reset terrain edits or repair real town houses.
The tests in [BuildingStudyTests](../tests/Chaos.Tests/BuildingStudyTests.cs)
cover switching studies, clearing, saving and visiting a real town.
