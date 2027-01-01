---
id: mantle-study
title: Watching the pass
type: reference
topic: peoples
status: draft
tags: [visual-ref, working]
summary: The High Mantles on three slopes. Compare the hidden silhouette, seven moving lids and the amber signal in play.
related: [high-mantles, art-direction, environment-art, peoples]
---

# Watching the pass

Start with one [High Mantle](../wiki/factions/high-mantles.md).
Hold still. Look for the small movement at the bottom of the cloth.

![One figure on a bare ridge](art/mantles/lone.webp)

The first shape comes from the broad shoulders and narrow feet of
the figures in Patch's two cliff photographs. Keep the head small
and the shoulder almost level. Leave a gap between the head and the
top of the cloth, with just a handful of pale spars across it.

## A warning you can see

[Watch the signal cross the ridge](art/mantles/signal.mp4).
The watcher at the lip opens its right-hand fold as seen from below.
When the next one answers, the first fan is still open. The last
reply comes from the other side of the pass. Let the eye follow the
amber. Give the onlooker time to wonder who else saw it.

![The amber lining at full span beside the tall watcher](art/mantles/signal.webp)

The study is available on world seed **7** in **~ → Studies →
High Mantles**. The equivalent console command is
`chaos.mantles ridge`. Use the following choices in place of `ridge`.

| Choice | What to try |
| --- | --- |
| `lone` | Watch the solitary silhouette over the dunes. It stays quiet. |
| `ridge` | Start 23 m out. Walk towards the broad red mantle or pass well to one side. |
| `close` | Start inside the approach. Step away before the call or stand through the reply. |
| `relay` | Replay the same exchange every eight seconds for inspection. |
| `dune`, `grass`, `steppe` | Try open sky, a grassy slope and the edge of the pines. |
| `line` | Compare the three cuts together. They keep their fans folded. |
| `sill`, `reed`, `fold` | Approach one wearer on the limestone shelf. |
| `off` | Remove the watchers. |

In the responsive views the approach is a 5.5 m wide strip running
from 13 m in front of the first watcher to 2 m behind it. Staying in
that strip for 1.6 seconds starts one call. Step clear sooner and
the watcher lets you go. After a call, leave the vicinity before
trying again. This is a local pose and timing study with three fixed
perches. Cave placement, obstruction checks, the den's needs, combat
and persistent population belong to the proposed encounter.

## What is under it?

![Fold, Sill and Reed on a limestone shelf](art/mantles/line.webp)

* **Fold** has the low, almost closed collar and a dusty wrap. Its
  silhouette is the easiest to mistake for a stone.
* **Sill** is the broad middle figure. Its plummet hangs over the
  chest from a ring. Keep this as the first clear sight of one.
* **Reed** has the longest exposed throat. The high side of the
  shoulder looks much thinner as it turns away.

[Look at the eyes](art/mantles/blink.mp4). The blink takes a little
over a second to travel across the crown. Some of the eyes always
remain open. The head can follow someone on the track without the
body giving anything away.

![The three figures in the high meadow](art/mantles/meadow.webp)

Three splayed feet hold the body steady. The amber pleats lie along
ten jointed stays on one side. All the rest can stay a question.
One possibility is a very narrow animal that has to fold itself
lengthways to get home.

## The lower road

[Watch a party at the den mouth](art/mantles/den.mp4). Keep your
eyes on the figure at ground level when the high one on the right
answers. It still has all its cloth. The three rolls behind its head
are the length of mantle it has drawn up to get its legs free.

![Two posts and the defender at the lower opening](art/mantles/mouth.webp)

### A working party

![Crook, Tongs and Smother bracing on the sand](art/mantles/defenders.webp)

* [Crook](art/mantles/crook.mp4) has a long iron return on the staff.
  When the shaft goes upright the hook is about to come down. Watch
  the pull on the way back. This one can take a grate out of a fire.
* [Tongs](art/mantles/fern.mp4) splays the two jaws, takes nine quick
  steps and plants the third foot well behind. The tips close first
  and the teeth hold what is caught. A good shape for lifting a log.
* [Smother](art/mantles/smother.mp4) spreads one heavy screen across
  the path. The pale edge comes down flat. It uses the same folding
  principle as the signal, with eighteen pleats instead of nine.

![The three working edges in motion](art/mantles/tools.webp)

The original ridge posts and the ground party share a crown, the
wave of blinks and the stepped dyes. Keep the short triangle on the
front even with the cloth pinned up. Let the tools change the outer
shape. The three cuts are jobs within a household.

### In the game

Try these at **~ → Studies → High Mantles** on world seed **7**.
For a console view use `chaos.mantles` followed by one of the choices
below. `off` clears the whole scene, including the temporary rock lip.

| Choice | View |
| --- | --- |
| `crew` | The three defenders together, repeating their seven-second movements. |
| `crook`, `tongs`, `smother` | One at a time. Walk round to see the footwork and the return. |
| `den` | The cleft, both signals and the sortie on a ten-second loop. |
| `below`, `fern` | The exchange on a bare slope and at the tree line. |
| `approach` | Come straight up the lower road, then stop as the ledge comes near. The ground party waits for the second signal. Back out far enough to clear the approach and try again. |

This is an art and movement study. The defender follows a prepared
line and returns to its starting place. It does no damage and has no
target selection. The [rock lip](../src/Chaos/Field/MantleHollow.cs)
is scenery for the study. It has no collision and does not dig a
permanent cave into the land.

## Authoring

From the repository root, run `npm ci --prefix scripts/atelier` on
a fresh checkout. Then run the following commands.

```sh
node scripts/atelier/mantles/build.mjs
node scripts/atelier/mantles/model.test.mjs
node scripts/atelier/mantles/stride.test.mjs
dotnet test tests/Chaos.Tests --filter FullyQualifiedName~MantleTests
```

The [cut list](../scripts/atelier/mantles/build.mjs) controls the
height, shoulder span, taper, neck, wool dyes and side of the signal.
[Weave](../scripts/atelier/mantles/weave.mjs) paints stepped ramps on
a 512-pixel atlas. The long folds, little wet reflections and counting
bars use the valley's nearest-filtered character materials. Keep the
fan's pale underside brighter than any of the outer trim.

The [ridge mesh](../scripts/atelier/mantles/model.mjs) carries its own
skeleton. The [study](../src/Chaos/Field/HighMantles.cs) drives
the fan with the signal clip and poses the crown, lids and weighted
hem separately. It places the feet on the given terrain. Other seeds
change that terrain, so the same coordinates can give a different
sightline.

The [ground rig](../scripts/atelier/mantles/low.mjs) adds three
independently planted legs. [Stride](../scripts/atelier/mantles/stride.mjs)
solves the hips, knees and ankles at 30 frames per second, five frames
per step out and six back. The [tools](../scripts/atelier/mantles/tools.mjs)
have their own pins. Inspect the points of contact on the level shelf.
The clip has no runtime foot placement on rough terrain.
