# The living staff of the Green Register

The physician has a washable wrap coat. The fitter can reach his spanner
without turning away from a valve. The commissioner gets a longer coat
and a second row of buttons. All three collect their clothes from the
same stores.

[![The twelve outside the main engine hall](art/register-wardrobe/twelve.webp)](art/register-wardrobe/twelve.webp)

This is the human fitting for [the municipal works](green-register.md).
Open [Wardrobe](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Awardrobe)
and choose **Village cast → Green Register**, cast seed **18**. The
wearers keep the faces, builds, hair and heights they had at
[Orchard Cross](orchard-wardrobe.md). Their work changes here. These
are outfit studies, separate from the town's population and schedules.

## Reading the shift

[![Office, floor and ward staff in three groups outside the works](art/register-wardrobe/town.webp)](art/register-wardrobe/town.webp)

| Group | Left | Centre left | Centre right | Right |
| --- | --- | --- | --- | --- |
| First | Lida, chief registrar | Oskar, stroke inspector | Nels, pipe fitter | Anja, relay clerk |
| Second | Ida, washhouse matron | Silas, lift checker | Mara, physician of record | Finn, boiler tender |
| Third | Bela, commissioner of works | Petra, water analyst | Linus, night relief | Rosa, burial records clerk |

Start with the closed front, the high neck and the square of a buckle.
Keep shoulders free at the bench. Save the weight of a second layer
across them for the people who walk the district in all weathers.
Compare the [twelve caps and collars](art/register-wardrobe/profiles.webp)
and [the apron, short coat and wrap coat in motion](art/register-wardrobe/stride.webp).
In [rain on the forecourt](art/register-wardrobe/rain.webp) look for
the pale public health staff standing out against the other offices.

**The enamel check belongs to the department.** In the first fitting on
the left the white number stands out even across the street. Keep the
smaller green check on the right. It picks up the colour of the machinery
and leaves the face as the first bright spot. Look at the numeral when
you are near enough to speak. The clerk who carries the records wears
the seal on the pouch, clear of the strap.

[![Early and final versions of the pipe fitter, including the smaller office check and smoked lenses](art/register-wardrobe/dies.webp)](art/register-wardrobe/dies.webp)

| Mark | Department | Shared detail |
| --- | --- | --- |
| 1 | Register | Green or ink wool, high collar, papers under cover |
| 2 | Transport | Leather case at the gate, oilskin on the night round |
| 3 | Engine floor | Blackened metal, chest harness, leather tool loops |
| 4 | Relay | Short sleeves, green eyeshade, pencils upright |
| 5 | Public health | Pale washable cloth and a narrow clean hem |
| 6 | Works Reserve | Dark straps, square cartridge pouches, porcelain tabs |

## On the floor

[![The inspector between the pressure gallery and the drives](art/register-wardrobe/works.webp)](art/register-wardrobe/works.webp)

[Watch the counter advance beside the cranks](art/register-wardrobe/tally.mp4).
Choose **Oskar → Details** in Wardrobe to see it turn in neutral light.
The same little die cuts each numeral on the plates and the counter.
A wheel carries ten digits under an iron cover. Only the units place
turns. The standing clip loops in eight seconds, so the reading goes
from 040 through 049. This fitting records no production and takes no
signal from the pumps.

[![The physician in the clear service aisle](art/register-wardrobe/ward.webp)](art/register-wardrobe/ward.webp)

## Works Reserve

Compare the [Sixth Regiment on parade](sixth-regiment.md) in the same
three issues. The skeletal uniforms use the saved Works Reserve colours.

[![Four service cuts in Mains, Limewash and Blackout](art/register-wardrobe/metal.webp)](art/register-wardrobe/metal.webp)

From left to right, the district commander, conduit sapper, works
rifleman and field orderly. **Mains** uses the green of the clinker.
**Limewash** repeats the ward linen against the black equipment.
**Blackout** carries only a little copper against blue-black wool.
The field orderly keeps the public health check in all three issues.
Select colours by unit in Wardrobe. The cloth and cap bands take the
dye together while leather, enamel and iron keep their own paint.

## See the fittings

On world seed **7** use **~ → Studies → Green Register staff**. For
a specific view, replace `18` with `saved` after building a saved cast.

| Command | View |
| --- | --- |
| `chaos.dress necromancers 18 green` | The twelve outside the hall |
| `chaos.dress necromancers 18 first` | Four at a time. Also try `second` and `third` |
| `chaos.dress necromancers 18 oskar` | Inspector in the service aisle |
| `chaos.dress necromancers 18 mara-home` | Full-length indoor fitting |
| `chaos.dress necromancers 18 nels-walk` | Check the split apron in a stride |
| `chaos.dress necromancers 18 anja-path` | Outside the glazing |
| `chaos.dress works_reserve saved green` | Unit in its saved issue |
| `chaos.dress mains 18 green` | Temporary issue. Also try `limewash` or `blackout` |
| `chaos.ivar off` | Clear the fitting |

## Second shift

See [the skeletal fittings](second-shift.md) on the same adult rig.
The department checks, spanners and counter travel with them. The
operator positions in the [hall](green-register.md#for-the-inhabitants-pass)
remain available to the future population. A registered worker can
leave the mechanism, be reassigned or be absent.

For preserved tissue the current skin paint and body tools are a good
first test. For bare bone, check the contact of the fingers on the
crank and a clean sleeve opening at the wrist. Keep the coat deformable.

The two adult fittings use 125 base joints. There are individual finger
joints and no independent jaw joint. In a local check of Oskar and
Mara, points rigidly carried by the parent bones reached the same
child joints in 65 samples of each standing and walking clip. Start at
the pelvis, which translates relative to the root. That checks pivot
placement only. It says nothing yet about the shape of a rib, hand or
skull or a loaded turn on a handle.

[Parabot's assembler](https://github.com/FuzzySlipper/asset-studio/blob/f072528ee/packages/parabot/src/assembler.ts)
already binds rigid segments. Its biped targets Mixamo-22. Using the
existing fitted rig keeps the trials for hand contact and issued
clothes on one set of joints.

## Rebuild

Use the [village fittings](orchard-wardrobe.md#rebuild), the
[town cuts](railway-wardrobe.md#refit-the-cuts) and the [weather
patterns](porte-wardrobe.md#rebuild). Keep their plain fitted pieces.

```sh
node scripts/atelier/resident/tailor.mjs register
node scripts/atelier/resident/millinery.mjs "$STUDIO" "$WANDERING" --register
node scripts/atelier/resident/stride.mjs
OPENBLAS_NUM_THREADS=1 python3 scripts/atelier/resident/bodies.py "$STUDIO"
node scripts/atelier/resident/village.test.mjs
```

[Workwear](../scripts/atelier/resident/works-tailor.mjs),
[caps](../scripts/atelier/resident/works-hats.mjs) and the
[enamel dies](../scripts/atelier/resident/works-counter.mjs) are made
in Chaos. The [ratchet](../scripts/atelier/resident/ratchet.mjs) is
shared with the [Court dials](hours-wardrobe.md#the-moving-jewel).
Publish the fits, swatches and [roster](../content/atelier/village/roster.json)
together.
