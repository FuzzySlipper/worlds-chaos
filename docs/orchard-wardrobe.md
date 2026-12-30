# The Orchard Cross wardrobe

[Open Wardrobe in Asset Studio](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Awardrobe)
and select **Village cast**. The twelve names and occupations stay in
place while the cast seed changes their appearance. Seed 18 shows every
cut. Seed 31 is a second reading of the same jobs.

[![Twelve residents on the green](art/orchard-wardrobe/green.webp)](art/orchard-wardrobe/green.webp)

## How to dress someone

1. Pick a face in the contact sheet. Drag to turn the figure. Check
   **Portrait** for eyes and hair, **Outfit** for the silhouette and
   **Walk** for hems, elbows and the collar.
2. Change a field to keep that choice. The small circle beside a field
   also keeps its current value. Keeping hair fixes the head it was
   fitted to. Choosing another head releases that hairstyle.
3. Try **Next cast**. The curved arrow releases a single choice.
   **Release choices** clears the selected person's overrides.
   **Revert** restores the last saved cast.
4. **Save cast** writes the seed and the kept choices to
   [roster.json](../content/atelier/village/roster.json) in the active
   project. Start a new build to see the same cast in play. Studio
   shows the fitted game meshes in neutral light. The pictures below
   use the game's room and daylight shaders.

**Eye studies** keeps the original [Marta, Ivar and Pavel comparison](orchard-residents.md#wardrobe)
with its own save controls. The twelve new people are an opt-in fitting
study. They do not have schedules, collision or entries in a saved game.

## Check the cast in play

On world seed 7, choose **~ → Studies → Orchard Cross residents**.
The Wardrobe buttons show the full group and three groups of four.
The cast seed is independent of the landscape seed.

| Command | View |
| --- | --- |
| `chaos.cast saved green` | All twelve on the green |
| `chaos.cast 18 first` | Lida the postmistress, Oskar the surveyor, Nels the wheelwright, Anja the beekeeper |
| `chaos.cast 18 second` | Ida the ink maker, Silas the toll clerk, Mara the schoolmistress, Finn the orchard hand |
| `chaos.cast 18 third` | Bela the bookbinder, Petra the fruit seller, Linus the cooper, Rosa the dyer |
| `chaos.cast 31 first` | Another draw for the first four occupations |
| `chaos.cast 18 anja` | Portrait, framed for Anja's height |
| `chaos.cast 18 anja-home` | Full figure in the mapmaker's cottage |
| `chaos.cast 18 anja-path` | Outdoor fitting |
| `chaos.cast 18 anja-walk` | Walk across the lane |
| `chaos.eyes next` / `chaos.eyes recipe` | Cycle or restore the eyes |
| `chaos.ivar off` | End either resident study |

Open the sheets at full size. They follow the order in the table. The
portrait sheet uses lossless crops of 3840 × 2160 game frames.

[![Seed 18 in the mapmaker's room](art/orchard-wardrobe/faces.webp)](art/orchard-wardrobe/faces.webp)

[![The twelve working outfits](art/orchard-wardrobe/clothes.webp)](art/orchard-wardrobe/clothes.webp)

### Same jobs, different wearers

Follow Oskar's survey coat from ink to spruce. Compare the person in
the brick leather apron and the way the ochre dress hangs on a shorter
frame. An occupation can favour several cuts and palettes.

[![First four jobs on cast seeds 18 and 31](art/orchard-wardrobe/second-roll.webp)](art/orchard-wardrobe/second-roll.webp)

## Art and assembly

Keep the [grouped skin](portrait-paint.md), separate 24-pixel eyes,
4 mm lines and 9 mm cloth marks. A coat or apron should read across
the lane. Save the small contrasts for a face, cuff, seam or button.
Two body frames share the walking and idle clips across their matched
pieces. Each has six heads, two hair meshes per head and six cuts.
The catalogue also supplies eight hair dyes and ten cloth palettes.
Cloth uses three dye areas for the outer garment, shirt and lower
garment. Leather and metal details keep their own paint. Exposed skin
takes its colour from the wearer's head.

[OrchardCast.Dress](../src/Chaos/Field/OrchardCast.cs) and the
[Studio preview](../authoring/tools/wardrobe/dress.mjs) draw from the
same catalogue. They reserve chosen faces first, prefer unused faces
and cuts, and use independent draws for height, hair, eyes and fabric.
The fitting session shares meshes and textures. Each resident owns its
own pose and materials. Treat this as a close-up art library. A crowded
town still needs distance models, streaming and timings with residents.

The reference is Wandering's [separate collar and garment exports](https://github.com/FuzzySlipper/rusty-wandering/blob/1d895ab1/authoring/tools/people/fitted.mjs),
[wardrobe browser](https://github.com/FuzzySlipper/rusty-wandering/blob/1d895ab1/authoring/tools/people/wardrobe/plugin.mjs)
and [FittedFigure](https://github.com/FuzzySlipper/rusty-wandering/blob/1d895ab1/src/CraftSurvive.Game/Modules/People/FittedWardrobe.cs).
Chaos uses its own paint, room light, fitted hair options and trade
rules. The figures share a corrected pelvis track so the hair and head
follow the same foot contact as every compatible outfit.

## Rebuild

Use the [fitting prerequisites](mapmaker-study.md#rebuild-and-review)
and the matching authoring sources. Run from the Chaos root with
absolute Studio and Wandering checkout paths. A single fit can be
rebuilt by narrowing the loop. The last step shares the ground contact
across the existing pieces on that frame.

```sh
for id in alder birch ash elm yew oak plum sorrel rue quince rose lilac; do
  node scripts/atelier/resident/bake.mjs "$STUDIO" "$WANDERING" "$id"
  node scripts/atelier/resident/separate.mjs "$STUDIO" "$WANDERING" "$id"
done
node scripts/atelier/resident/stride.mjs
node scripts/atelier/resident/village.test.mjs
```

[The fittings](../scripts/atelier/resident/neighbours.mjs) pair each
head with a cut for the initial bake. The game can then dress the head
in any cut on the same frame. Check both hairstyles before approving a
new head. Check the silhouette from the side, especially on the longer
skirts and open coats.

To rebuild the Studio preview after editing its Three.js source, use
`npm ci --prefix authoring/tools/cms/web` and
`node authoring/tools/wardrobe/build.mjs`. Commit the generated preview
module with its source. Changes confined to the catalogue need no
geometry bake or plug-in build.
