---
id: watch-and-brigades
title: South Gate watch and fire brigades
type: reference
status: active
topic: places
tags: [visual-ref]
summary: Sera's enlisted coat, ten port work recipes and two adult fits for each of nine fire companies.
related: [winter-porte, porte-wardrobe, valley-districts, factions]
---

# South Gate watch and fire brigades

## A key for the wicket

![The two enlisted watch coats in the deep water issue](art/brigades/sentries.webp)

Sera and Corin stand different watches at the same gate. Give them
the same red fez, lamb collar, sloping row of buttons and leather
belt with the brass diamond. The skirt has one narrow woven hem.
The great gate key and the small wicket key hang from one ring.
Keep the loops, medals and tall cap for the [lantern officer](porte-wardrobe.md#the-straits-guard).

![The ring and its two keys below the belt](art/brigades/post.webp)

In **Wardrobe → Village cast → Port shifts**, choose **South Gate
watch**. Try [Ice road](art/brigades/cold.webp) and Imperial wine.
The fitting uses Lida and Nels as models for the uniforms. The town
chooses the wearers' identities and shifts. The gate watch uses
`quay_guard/sentry_f` on the female frame and `quay_guard/nels`
on the male frame. The issue for the original four guards and the
pins in this fitting can be saved independently.

## A day's work on the quay

![Bale Wharf, Sail Court and the Silk Market, in order](art/brigades/hands.webp)

| Fitting | From left to right | Look for |
| --- | --- | --- |
| Bale Wharf | Two porters, packet purser, ferryman | Folded shoulder pads, two ticket books and the mooring line |
| Sail Court | Chandler, cooper, weaver, sailmaker | Wick ends, mallet and driver, five swatches, shears and sail needles |
| Silk Market | Two hawkers, silk mercer, coffee house keeper | The market traders borrow existing pieces and wear the local sash |

In `content/atelier/village/roster.json`, the extra `winter_porte`
roles are `porter_f`, `porter_m`, `purser_m`, `ferryman_m`, `chandler_m`,
`cooper_m`, `weaver_f`, `sailmaker_m`, `hawker_f` and `hawker_m`.
The `fittings` entries put those roles on the familiar adult cast.
The original twelve roles and their draw stay in place. For a
particular trade, use its matching role before trying a fallback.

## The pump company

![Winter Porte pump crew from the front and back](art/brigades/pump.webp)

Start with two rows of brass buttons on a high wool coat, turned boot
tops and a crested helmet with a peak over the neck. The branch pipe
sits in a leather loop opposite a coil of rescue line. Follow the canvas
hose round the carrier to the brass union at the shoulder. The straps
go over the coat and meet the belt clear of the buttons.

[Watch the two uniforms cross the quay](art/brigades/quay-walk.mp4).
These are costume fittings. The tools stay on the clothes and the
companies have no alarm, dispatch or firefighting behaviour.

![Nine brigades in their own streets](art/brigades/companies.webp)

Read across each row in both sheets. The districts share the two
pump coats and have their own helmet patterns, metals and dyes.

| Left | Middle | Right |
| --- | --- | --- |
| Winter Porte · customs diamond | Iron Counties · rails and sleepers | Orchard Cross · apple |
| Soundings Company · compass | Stair Cities · terraces | Long Caravan · paired swifts |
| Court of Hours · star | Still Current · water | Green Register · enamel six |

![Helmet plates in the same order](art/brigades/crests.webp)

The [high comb](art/brigades/helmets.webp) is clearest in profile.
Give Survey Strand the broadest brim and longest curtain. Keep the
village volunteers' red shell low. The Register takes the green of the
works and the six from the [Works Reserve](register-wardrobe.md#works-reserve).

## Try a fitting

Use world seed 7 and the **~ → Studies** menu under **Porte watch and
wharf** or **Fire brigades**. The number in a command selects the
cast. Substitute `saved` to see the last seed saved in Wardrobe.

| Command | View |
| --- | --- |
| `chaos.dress south_gate 18 green` | Both uniforms together outside customs |
| `chaos.dress south_gate 18 lida-walk` | The enlisted skirt and key ring in motion |
| `chaos.dress bale_wharf 18 green` | Port workers. Also try `sail_court` and `silk_market` |
| `chaos.dress winter_porte_fire 18 green` | Both pump coats in the port |
| `chaos.dress fire-mill 18 lida` | Village helmet indoors |
| `chaos.ivar off` | Clear the fitting |

In Wardrobe choose **Village cast → Fire brigades**. Each
`<district>_fire` service set has an `oskar` slot for `pump-m` and
a `lida` slot for `pump-f`. The set's single livery names the
local issue. Keep service selection separate from military rank.
These are the district keys in picture order.

```text
winter_porte    utilitarian     rural
colonial        heights         long_caravan
celestial       still_current   necromancers
```

## Rebuild

Use the [prepared garment patterns](porte-wardrobe.md#rebuild)
and the [body library](orchard-wardrobe.md#body-presets). From the
repository root run

```sh
p=scripts/atelier/resident
node "$p/tailor.mjs" quay-sentry wharf hauler passage ferryman tallow hoops sailcloth samples pump-m pump-f
node "$p/millinery.mjs" "$STUDIO" "$WANDERING" --brigade
node "$p/stride.mjs"
OPENBLAS_NUM_THREADS=1 python3 "$p/bodies.py" "$STUDIO"
node "$p/village.test.mjs"
```
