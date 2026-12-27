# Environment art

**A bright afternoon in a place that has been lived in for a long time.**
You step off the road. A gust shows the pale backs of the grass. Under the
first oak the air looks cool, and the trunk is thick enough to take cover
behind. Across the field, sunlight has reached a strip of grass beyond
the well. The cottage door is still in shade.

That is the *broken sun* direction for Chaos and Opportunity. Patch picked
the quieter meadow and the combination of forked oaks and painted bark.
Keep the pleasure of a colourful VGA landscape and the weight of the
nineteenth-century world underneath it. These are game captures. The
[art direction guide](art-direction.md) covers the figures, equipment and
how the finished image is sampled.

[![Warm grass and cool shade under the forked oaks near the cottage](art/painted-oaks.webp)](art/painted-oaks.webp)

*Follow the low limb on the left. Its silhouette steps, the light turns
across it, and the end disappears into a mass of leaves. The little gap
between the two trunks opens as you walk.*

## What carries the picture

At a glance, read the ground you can cross, the shelter of the trees and
the way into the building. At arm’s length, find a split in the bark,
a worn edge or the joint between two boards. Step back again. Most of
those marks should have joined up into larger shapes.

- **Spend the light unevenly.** A strip of honey-green meadow can carry
  the sunshine for a whole view. Let the neighbouring field stay olive.
  The underside of a crown can go as far as bottle green. Let a distant
  trunk take on the colour of the air between you and it.
- **Leave room for the people.** Put a quiet patch of ground behind a boot
  and a broad shadow behind a face. Give the strongest small glints to
  steel, glass and the eyes. A warm window still needs a dark recess.
- **Let the construction show.** Keep cubes where a player could follow
  a joint, stand on a step or break a wall. Carry the colour of a single
  piece of stone or timber across many cubes. Reserve changes of colour
  for changes in the material, the light or the way a surface has worn.
- **Give motion a scale.** A patch of grass bends together. A few sprays
  stir at the rim of a heavy crown. Keep the trunk, roots and the dark
  mass above a fork quiet enough to see that movement against them.

Bright grass, round crowns, crisply outlined stones and cheerful yellow
windows can each work in isolation. Put the same little highlight on all
of them and a town starts to look like a toy. First take detail out of
the surface that is drawing the eye away from the action.

## From the verge into the woods

[![Pine in a clearing among lower spreading oaks, with a band of sunlight across the grass](art/northbank-pine.webp)](art/northbank-pine.webp)

*Compare the pine’s single upright line to the oak on the right. The grass
carries the slope through the gaps between the tall seed heads.*

**Paint the ground first.** The [meadow shader](../content/shaders/meadow.wgsl)
gives grass, meadow and forest floor connected patches of colour. The
[short fans and taller clumps](../src/Chaos/Voxels/ChaosGrassSystem.cs)
break their edges in the wind. Match the root of a tuft to the ground
showing between its blades. Save individual strokes for the few seed
heads above a patch. In a yard, keep the walk to the door clear. Let
growth get away from the gardener against a post, a ditch or a wall.

**Grow the oak from both ends.** Start with a substantial foot and roots
that enter the earth at different distances. A few unequal limbs fork
as they reach neighbouring parts of the crown. The
[wood is still made of 12.5 cm cubes](../src/Chaos/Voxels/ChaosCubeTrees.cs).
Blend some of the surrounding curve into the light on each face and let
[long marks in the bark](../content/shaders/bark.wgsl) carry across the
steps. Keep a pine straighter. Extra stubs sticking out in regular ranks
made it look like a ladder in the study.

**Give leaves a shaded underside.** A dark fork, overlapping middle
tones, a few lighter edges and irregular holes for the sky make one
crown. Use [smaller sprays](../content/shaders/foliage-cards.wgsl)
to break its outline. Keep a few places where a branch is visible
between two masses. Walk under it and look back towards the sun.
Watch for a whole card turning white, a flat slice cutting across the
view or a row of highlights crawling along a branch.

The [atlas source](../scripts/atelier/foliage.mjs) paints the oak sprays
and grass fans. Change their shapes and colour steps there. Run
`npm ci --prefix scripts/atelier` and `node scripts/atelier/foliage.mjs`
from the repository root to rebuild them.

## Review at walking height

Use the same camera, weather and post setting for each pair of captures.
The party has its own exposure range and treatment of greens. Judge
the difference within each view. Start at 1280 × 720 and keep a short
normal-speed turn or walk with the stills.

| View | Look for |
| --- | --- |
| **8** on the path | The route to the door reads through the grass. The roof stays distinct from the trees behind it. |
| **9** with the party | The coats, faces and carbine hold attention. The turf leaves space around the feet. |
| **Shift+T** in either view | Compare painted grass and trees with Dagger grass and hybrid trees. Let the crowns finish loading. **T** cycles trees alone. **G** cycles grass outside the party. |
| **V** through mist and rain | The far tree line recedes. A wet stone catches light while the field keeps its colour. |
| Walk towards a sunlit edge, turn and retrace the route | Tall clumps settle into the colour of the ground at distance. Painted marks stay with their surfaces. |

For the seed 7 woodland frames above use `chaos.weather fine`,
`chaos.grass painted` and `chaos.trees painted`, then
`chaos.view -1908 75 1.7 123 12` for the oaks or
`chaos.view 2607 -827 1.7 109 8` for the pine. These are starting views
for a walk. The light and weather can change while you look.
