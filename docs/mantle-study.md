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

## Authoring

From the repository root, run `npm ci --prefix scripts/atelier` on
a fresh checkout. Then run the following commands.

```sh
node scripts/atelier/mantles/build.mjs
node scripts/atelier/mantles/model.test.mjs
dotnet test tests/Chaos.Tests --filter FullyQualifiedName~MantleTests
```

The [cut list](../scripts/atelier/mantles/build.mjs) controls the
height, shoulder span, taper, neck, wool dyes and side of the signal.
[Weave](../scripts/atelier/mantles/weave.mjs) paints stepped ramps on
a 512-pixel atlas. The long folds, little wet reflections and counting
bars use the valley's nearest-filtered character materials. Keep the
fan's pale underside brighter than any of the outer trim.

The [mesh](../scripts/atelier/mantles/model.mjs) carries its own
skeleton. The [study](../src/Chaos/Field/HighMantles.cs) drives
the fan with the signal clip and poses the crown, lids and weighted
hem separately. It places the feet on the given terrain. Other seeds
change that terrain, so the same coordinates can give a different
sightline.
