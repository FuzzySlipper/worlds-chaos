---
id: court-traces
title: Traces of a working at the Court of Hours
type: reference
status: draft
topic: peoples
tags: [visual-ref, working, magic]
summary: A constellation on cheek and hand, an eclipse inside the iris and a tiny sun with two moons. Three fittings on ordinary human residents.
related: [peoples, court-of-hours, hours-wardrobe, court-interiors, art-direction]
---

# Traces of a working

[Watch Ida read the stars](art/traces/reading.mp4). She stops to check
the back of her hand the way another woman might check a watch.

![Ida at the instrument, with one star bright at her wrist](art/traces/mirror.webp)

Suppose a working leaves a trace on the person who tends it. In the
[House of Listening](court-interiors.md#house-of-listening) it might
take years of turning pages to acquire a single point of light. At the
observatory a mirror polisher could wear a finer sky than her patron.

## One face at the meridian

![Mara unmarked and with stars above, then an eclipse and a wandering sun below](art/traces/meridian.webp)

Read across each row. All four are Mara, Lady of the Meridian, in
the same coat, crown and light. The human face, skin, eyes and
eyelids underneath are identical.

**Plain** keeps the jewellery and the [working dial](hours-wardrobe.md#the-moving-jewel)
on her robe. Start here for most people at the Court.

**Stars** makes a single constellation of two parts. A light travels
from the cheek to the [wrist and knuckles](art/traces/wrist.webp).
The long sleeve on the right hides a few points that Ida can see.

![Ida in her work sleeves beside Mara in a long coat](art/traces/reading.webp)

[Watch the astronomer take a reading](art/traces/scholar.mp4).
You can read your own hand, but to see the rest of the figure you
need a colleague. Or a good mirror. That gives the workshop a
rather nice advantage over the chair of astronomy.

**Eclipse** leaves a short gold scale below one eye. Watch the bright
edge cross [both irises](art/traces/eclipse.mp4) and return. Keep the
pupil dark and let the upper lid cut the light.

![A gold crescent moving across the human iris](art/traces/eyes.webp)

**Wanderer** lifts the eight-pointed star off the embroidery.
[Two stones circle it](art/traces/sun.mp4) in opposite directions.
While Oskar stands at his instrument, the red one makes two circuits
in the time the blue one takes to make one. Give this to one person
in a room. It is easy to spot from the door.

![The astronomer with two small moons beside his ear](art/traces/astronomer.webp)

## On the steps

![Lida, Oskar, Nels and Anja outside the tower](art/traces/steps.webp)

Try to pick out the two marked people at this distance. The cloth and
hats should carry most of the scene. Step closer to see the light
under Lida's eye and the little sun beside Oskar.

## Try the fitting

In **Wardrobe → Village cast → Court of Hours**, use seed **18**.
Select a portrait and try the **Traces** row. Drag the model to
see the marks turn with the face. Choose **Hand** to inspect the
wrist. Switch coats to see how much a cuff covers.

![Lida in the Wardrobe portrait view](art/traces/studio.webp)

In Chaos on world seed 7, open **~ → Studies → Court of Hours · Traces**.
The gesture lives in the game. These commands also work in the console.

```text
chaos.trace celestial mixed 18 first
chaos.trace celestial stars 18 ida-read
chaos.trace celestial stars 18 ida-hand
chaos.trace celestial stars 18 oskar-read
chaos.trace celestial eclipse 18 mara
chaos.trace celestial wanderer 18 oskar
chaos.trace celestial plain 18 mara
```

The mixed fitting uses the wearer keys in `workings` in
[roster.json](../content/atelier/village/roster.json). Ida, Lida and
Mara carry stars. Bela and Linus have the eclipse. Oskar has the
wanderer. Six people remain unmarked. These are examples for comparing the
effects. Keep this deliberately generous display separate from town odds.

## Population recipes

[The observatory household](../content/places/court-of-hours.json)
keeps four particular people and draws eight more. Ida has Stars,
Linus has Eclipse, Oskar keeps the Wanderer and Mara is unmarked.
At seed 18 Roshanak Shirazi also drew Stars. The other seven
generated residents are unmarked. This leaves one little sun in
the household without a rule that could change somebody’s appearance
when a new colleague arrives.

![Ida, Oskar, Linus and Mara as drawn for the household](art/traces/circle.webp)

Leave `working` out of a named entry for a fresh draw, set it to
`stars`, `eclipse` or `wanderer` to fix the choice, or write
`"working": "plain"` to keep someone unmarked. Every ancestry can
carry any of the three. A potter born at the Court has the same odds
when serving another power. A visitor wearing a Court coat brings
the odds of their own cultural origin.

The [roster](../content/atelier/village/roster.json) holds relative
weights in `workingWeights`. A culture without its own table uses
`default`. For a first draw the [practitioner trade](../content/places/trades.json)
multiplies the weights of all three marks by four and leaves the plain
weight alone. All other trades currently use a multiplier of one.
Wealth, ancestry, allegiance and dress have no part in the draw.

| Cultural origin and first trade | Plain | Stars | Eclipse | Wanderer |
| --- | ---: | ---: | ---: | ---: |
| Court, ordinary trade | 78% | 18% | 3.7% | 0.3% |
| Court, practitioner | 46.99% | 43.37% | 8.92% | 0.72% |
| Other, ordinary trade | 98% | 1.65% | 0.33% | 0.02% |
| Other, practitioner | 92.45% | 6.23% | 1.25% | 0.08% |

The result lives on the drawn person and survives a change of job,
a move or a new uniform. Existing saved looks without this field stay
plain. [WorkingTests](../tests/Chaos.Tests/WorkingTests.cs) checks this
and samples each table across 100,000 seeds.

## Beyond the Court

[Inspect a place](people-rendering.md#inspect-a-place) to see what
the population draw gave someone. Use
`chaos.people.place court-of-hours all drawn` on level ground.
These are stills from the shared crowd renderer on the steps.
The preview brings people here to compare them in the same light.

![The household at the foot of the tower](art/traces/household.webp)

![Corin Hal, Rosa Fallow and Lkhagva Tumen with stars](art/traces/road.webp)

Corin keeps the night watch at Winter Porte. Rosa is a visitor on
Wind Road, where Lkhagva rides escort. All three drew Stars from
their own place recipes with seed 18. Their place files leave the choice open.

![An eclipse on ivory, stars on a river pilot and a sun beside the speaker](art/traces/visitors.webp)

Here the trace alone was selected for each wearer. Look for Lida’s
blue brushwork under the gold scale, the pilot’s own lights beneath the
stars and the two little stones in the clear beside the speaker's horn.

```text
chaos.people.place winter-porte porte-corin drawn
chaos.people.place wind-road road-guest drawn
chaos.people.place wind-road road-rider drawn
chaos.people.place railway-cut rail-lida eclipse
chaos.people.place survey-strand strand-pilot stars
chaos.people.place wind-road road-speaker wanderer
chaos.people.place off all drawn
```

## Making the marks

From the repository root, run
`node scripts/atelier/resident/court-traces.mjs` after a change to a
head or a sleeve pattern. The [chart](../scripts/atelier/resident/court-traces.mjs)
fits the points on a 2 mm grid to the existing skin triangles.
Fit the Two-Sighted on their finished head so the long muzzle does
not pull a point of light into a stripe. Each
pattern shares a hand map across its dyes. The three channels store
strength, time within the figure and kind of light. Both Wardrobe and
[the game](../content/shaders/mapmaker.wgsl) sample these with nearest
filtering. The glint advances in small steps over eight seconds of
presentation time, independent of the world clock.

The [sun](../scripts/atelier/resident/wanderer.mjs) uses a head fitting
on each adult frame with two extra joints. The six-second
[reading](../src/Chaos/Field/CourtReading.cs) turns the head, raises
the forearm and rolls the wrist on the fitted skeleton. Breathing,
fingers and blinks continue through it. This is a pose study on the
two Court frames. Check sleeve clearance before assigning it to another
work outfit.
