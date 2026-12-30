# The Orchard Cross wardrobe

[Open Wardrobe in Asset Studio](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Awardrobe)
and select **Village cast**. The twelve names and occupations stay in
place while the cast seed changes their appearance. Seed 18 shows every
village cut and all twelve village hats. Seed 31 is a second reading
of the same jobs. Switch to [Railway Cut and its garrison](railway-wardrobe.md),
[Winter Porte and the Straits Guard](porte-wardrobe.md),
[Court of Hours and the Meridian Guard](hours-wardrobe.md),
[Painted Heights and the Terrace Guard](heights-wardrobe.md),
[Still Current and the Canal Rifles](current-wardrobe.md),
[Survey Strand and the River Survey Corps](strand-wardrobe.md),
[the Long Caravan and Wind Lancers](caravan-wardrobe.md) or
[Green Register and Works Reserve](register-wardrobe.md) to see
the same wearers dressed for town.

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
4. **Save cast** writes the seed, weights and kept choices to
   [roster.json](../content/atelier/village/roster.json) in the active
   project. Start a new build to see the same cast in play. Studio
   shows the fitted game meshes in neutral light. The pictures below
   use the game's room and daylight shaders.

**Eye studies** keeps the original [Marta, Ivar and Pavel comparison](orchard-residents.md#wardrobe)
with its own save controls. The twelve new people are an opt-in fitting
study. They do not have schedules, collision or entries in a saved game.

## Body presets

Chaos uses two adult frames, each with its own list of approved builds.
Choose **Body presets** to hold the wearer, clothes, height and pose
steady. Try **Three-quarter** and **Waist up** on Silas to see how the
waistcoat sits on the ribs. Switch to Anja and look at the silhouette
of the bodice and belt. Click a picture to keep that build for this person.

| Silas in a waistcoat | Anja in a day dress |
| --- | --- |
| [![Eight builds for Silas](art/orchard-wardrobe/silas.webp)](art/orchard-wardrobe/silas.webp) | [![Eight builds for Anja](art/orchard-wardrobe/anja.webp)](art/orchard-wardrobe/anja.webp) |

The rows read **Trim, Regular, Broad, Soft** then **Solid, Round,
Powerful, Heavy**. The first six account for 96% of new draws.
The last two each start at 2%. Height is independent. The two sheets
are in-game views, so the wearers can shift their weight a little.

- **Change frequency** in the comparison. Weights are relative within
  each frame. Zero makes a build available for hand selection only.
  Use **Save cast** to keep these changes.
- **Edit a shape** in [Body Library](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=editor-bodies).
  Keep the fitted adult frame (`m_med_nrw` or `f_med_nrw`). Update a
  preset under its existing key, or give a new one its own key and
  approve it. Keep at least one approved body per frame.
- Return to **Wardrobe → Body presets → Publish bodies**. This fits
  the approved shapes to the clothes, exposed skin and long hair.
  New keys start at weight 1. A retired key falls back to a draw on
  its own frame. Check the profile, walking sleeves and hem after a
  large edit.

## Barber

Choose **Barber** to compare the same jaw, haircut and dye. As with
builds, the weights apply to the next draw. Click a picture to keep
that style. A beard can stay pinned across a change of face. The
corresponding jaw fit travels with it.

[![Oskar in twelve barber fittings](art/orchard-wardrobe/barber.webp)](art/orchard-wardrobe/barber.webp)

From left to right in the game sheet, Oskar wears the following cuts.

| First | Second | Third | Fourth |
| --- | --- | --- | --- |
| Clean shaven | Moustache | Swept | Walrus |
| Whiskers | Mutton chops | Friendly chops | Chin curtain |
| Van Dyke | Full | Bushy | Long |

[Compare the men's hairlines](art/orchard-wardrobe/hair.webp) on the six
heads. The alternatives include waves, combed back, receding, thinning
and balding. Each man has two of these options in addition to short
and side-parted hair.

## Hats and bonnets

Choose **Hats & bonnets** to see one person bareheaded and wearing each
piece fitted to their frame, including service caps. Try **Three-quarter** for
the depth of the brim or **Back** for the gathers over a bun. Click a
picture to keep the hat. **Next cast** can change the face and hair
under it. **Bareheaded** stays bare until you release the choice.

Each Orchard Cross trade draws from three styles in the roster. Two people can wear
the same hat. Changing that list leaves faces, clothes, builds and
whiskers alone. The **Hat** field lets you choose beyond that trade's
usual three. Use **Save cast** to keep the choice in the roster.

[![The dozen in daylight outside the mapmaker's house](art/orchard-wardrobe/daylight.webp)](art/orchard-wardrobe/daylight.webp)

Read left to right, in cast order. The keys work with `chaos.hat`.

| First | Second | Third | Fourth |
| --- | --- | --- | --- |
| Lida · feathered riding hat (`riding`) | Oskar · survey felt (`slouch`) | Nels · wheelwright's cap (`flat`) | Anja · sunbonnet (`sun`) |
| Ida · gathered linen cap (`coif`) | Silas · toll cap (`kepi`) | Mara · poke bonnet (`poke`) | Finn · harvest straw (`harvest`) |
| Bela · silk top hat (`silk`) | Petra · market kerchief (`kerchief`) | Linus · felt bowler (`derby`) | Rosa · ribbon boater (`boater`) |

Compare Anja's open brim with the deeper shade inside Mara's bonnet.
Indoors, check the painted shadow at the brow against the
[same faces bareheaded](art/orchard-wardrobe/faces.webp). The indoor
and outdoor views are fittings. The study keeps the hat on until you
change it.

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
| `chaos.fit oskar keep friendly-chops portrait` | Keep the saved build and change the whiskers for one viewing |
| `chaos.fit anja f-solid keep walk` | Walk in a chosen build without changing the recipe |
| `chaos.hat mara poke portrait` | Try a poke bonnet on the saved wearer for one viewing |
| `chaos.hat finn none path` | See the hair outside without the straw hat |
| `chaos.eyes next` / `chaos.eyes recipe` | Cycle or restore the eyes |
| `chaos.ivar off` | End either resident study |

Open the sheets at full size. They follow the order in the table. The
portrait sheet uses lossless crops of 3840 × 2160 game frames.

[![Seed 18 in the mapmaker's room](art/orchard-wardrobe/hats.webp)](art/orchard-wardrobe/hats.webp)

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
pieces. Each has six heads and six rural cuts. Women's heads have two fitted
hair meshes each and men's heads have four.
The village uses eight hair dyes and ten cloth palettes.
Village cloth uses three dye areas for the outer garment, shirt and lower
garment. Leather and metal details keep their own paint. Exposed skin
takes its colour from the wearer's head.

[OrchardCast.Dress](../src/Chaos/Field/OrchardCast.cs) and the
[Studio preview](../authoring/tools/wardrobe/dress.mjs) draw from the
same catalogue. They reserve chosen faces first, prefer unused faces
and cuts, and use independent draws for build, height, hair, whiskers,
hats, eyes and fabric.
The fitting session shares meshes and textures. Each resident owns its
own pose and materials. Treat this as a close-up art library. A crowded
town still needs distance models, streaming and timings with residents.

The reference is Wandering's [separate collar and garment exports](https://github.com/FuzzySlipper/rusty-wandering/blob/1d895ab1/authoring/tools/people/fitted.mjs),
[wardrobe browser](https://github.com/FuzzySlipper/rusty-wandering/blob/1d895ab1/authoring/tools/people/wardrobe/plugin.mjs)
and [FittedFigure](https://github.com/FuzzySlipper/rusty-wandering/blob/1d895ab1/src/CraftSurvive.Game/Modules/People/FittedWardrobe.cs).
Chaos uses its own paint, room light, fitted hair options and trade
rules. The figures share a corrected pelvis track so the hair and head
follow the same foot contact as every compatible outfit.

[The body publisher](../scripts/atelier/resident/bodies.py) follows
[Wandering's bind-space transfer](https://github.com/FuzzySlipper/rusty-wandering/blob/aac29400/authoring/tools/people/publish_bodies.py).
It reads interleaved vertices, keeps the shoe soles in place and lets
the ends of the braids clear the new bodice. [The barber](../scripts/atelier/resident/groom.mjs)
uses Wandering's [face guides](https://github.com/FuzzySlipper/rusty-wandering/blob/aac29400/authoring/tools/people/gear/beard-surface.js)
and [combed locks](https://github.com/FuzzySlipper/rusty-wandering/blob/aac29400/authoring/tools/people/gear/whiskers.js).
Chaos stores one mesh per beard with a shape key per fitted jaw.
The head joint carries it through idle and walk. Speaking would need
additional lip and jaw movement.

The [milliner](../scripts/atelier/resident/millinery.mjs) measures the
head with Wandering's [hat tools](https://github.com/FuzzySlipper/rusty-wandering/blob/4a6e34d6/authoring/tools/people/gear/hats.js).
It uses [gathered panels and cap bands](https://github.com/FuzzySlipper/rusty-wandering/blob/4a6e34d6/authoring/tools/people/gear/millinery.js)
and [binds them to the head](https://github.com/FuzzySlipper/rusty-wandering/blob/4a6e34d6/authoring/tools/people/gear/part.js).
Chaos keeps [its own cuts, trim and paint](../scripts/atelier/resident/hats.mjs)
and one mesh per style. Like [Wandering's fitted wardrobe](https://github.com/FuzzySlipper/rusty-wandering/blob/4a6e34d6/src/CraftSurvive.Game/Modules/People/FittedWardrobe.cs),
it makes room for a hat by changing the hair underneath.

- **Block** pieces fit the skull. Asset Studio's Parahuman `hatRoom`
  and `pressUnder` give each haircut one shared `hat-seat` shape that
  presses the crown under a tight band. A kerchief uses this fit too.
  Removing the hat restores the full crown. **Publish bodies** keeps
  this shape alongside the long hair's adjustments for the shoulders.
- **Sewn** pieces fit the head and hairstyle together. The bonnet or
  coif expands over the actual hair. Check the tied ribbon against
  the chin in profile and the rear edge on both buns and braids.

## Rebuild

Use the [fitting prerequisites](mapmaker-study.md#rebuild-and-review)
and the matching authoring sources. Run from the Chaos root with
absolute Studio and Wandering checkout paths. The body publisher uses
Python 3, NumPy, SciPy and the Studio CLI. For a preset edit alone,
run only the body publisher and tests. The barber and milliner read
the source heads in `local/resident/village`, so keep those when refitting
one face. For changes confined to hat cuts or paint, rerun the milliner,
stride and tests. If you change the body frames or regenerate every cut,
also [refit the town patterns](railway-wardrobe.md#refit-the-cuts)
before publishing the bodies.

```sh
for id in alder birch ash elm yew oak plum sorrel rue quince rose lilac; do
  node scripts/atelier/resident/bake.mjs "$STUDIO" "$WANDERING" "$id"
  node scripts/atelier/resident/separate.mjs "$STUDIO" "$WANDERING" "$id"
done
node scripts/atelier/resident/groom.mjs "$STUDIO" "$WANDERING"
node scripts/atelier/resident/millinery.mjs "$STUDIO" "$WANDERING"
node scripts/atelier/resident/stride.mjs
python3 scripts/atelier/resident/bodies.py "$STUDIO"
node scripts/atelier/resident/village.test.mjs
```

Commit [the approved library](../parahuman-bodies.json), the
[published keys](../content/atelier/village/bodies.json), changed
meshes and any weights or pins together. The game reads the published
files locally.

[The fittings](../scripts/atelier/resident/neighbours.mjs) pair each
head with a cut for the initial bake. The game can then dress the head
in any cut on the same frame. Check every hairstyle before approving a
new head. Check the silhouette from the side, especially on the longer
skirts and open coats.

To rebuild the Studio preview after editing its Three.js source, use
`npm ci --prefix authoring/tools/cms/web` and
`node authoring/tools/wardrobe/build.mjs`. Commit the generated preview
module with its source. Changes confined to the catalogue need no
geometry bake or plug-in build.
