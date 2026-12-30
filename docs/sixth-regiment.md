# The Sixth Regiment

The Green Register already marks the [Works Reserve](register-wardrobe.md#works-reserve)
with a small enamel six. Give its dead soldiers the same issue of wool,
the same boots and the same badge. A file of them passing the engine hall
should look like another shift arriving for work.

[![The rifle file passes the engine hall in rain](art/sixth-regiment/march.webp)](art/sixth-regiment/rain.mp4)

[Watch the march and two salutes](art/sixth-regiment/muster.mp4) or
[see the file in rain](art/sixth-regiment/rain.mp4). These are in-game
fittings on world seed 7. The rifles, tools and sabres are carried costume
pieces. The study adds no combatants, commands for troops or saved actors.

## Two rows in the same green

[![Four enlisted uniforms above four officers in Mains](art/sixth-regiment/parade.webp)](art/sixth-regiment/parade.webp)

Read each row from left to right.

| Enlisted | What to look for | Officers | What to look for |
| --- | --- | --- | --- |
| Rifle private | Buff crossbelts, pale blanket, slung rifle | Lieutenant | Rolled papers in the map pouch, one shoulder bar |
| Trench sapper | Ribbed helmet, breast guard, spade and axe | Captain | Short cape, diagonal sash, two bars and sabre |
| Battery corporal | Powder cap, cartridge belt, two chevrons | Survey major | Field glasses, chart tube and three bars |
| Line sergeant | Covered shako, whistle, three chevrons | Colonel | High cap, four bars, copper-bound storm cape |

Judge the [whole company](art/sixth-regiment/company.webp) first.
The field pack makes a short, square shape at shoulder height.
An officer's coat draws the eye down towards the scabbard. The
lieutenant keeps the short rifle coat and riding boots. The survey
major carries optics in place of the sword. Check the
[packs and chart tube from behind](art/sixth-regiment/back.webp).

[![Two and three chevrons, then the shoulder marks of the major and colonel](art/sixth-regiment/rank.webp)](art/sixth-regiment/rank.webp)

At closer range compare [all eight fittings](art/sixth-regiment/faces.webp)
and [the caps in the hall](art/sixth-regiment/caps.webp). Keep the
bone paint from [Second shift](second-shift.md). Even in the tallest
command cap the eye sockets stay dark.

## Issue colours

Use **Mains** for everyday duty. **Limewash** carries the pale linen
of public health onto the parade ground. **Blackout** sets the copper
facings against blue-black wool. Compare [the enlisted uniforms](art/sixth-regiment/enlisted.webp)
and [the officers](art/sixth-regiment/officers.webp) in all three.
The glass, enamel, leather and iron keep their original colours.

[![The colonel salutes in Blackout](art/sixth-regiment/salute.webp)](art/sixth-regiment/salute.webp)

## Fit and inspect

In **Wardrobe → Village cast → Sixth Regiment**, switch between
**Enlisted** and **Officers**. Drag to turn the selected soldier.
Use **Portrait** for the brim, **Details** for the crossbelts,
**Walk** for the scabbard and **Salute** for the elbow and knuckles.
Colour changes here are previews. Set the persistent issue under
**Works Reserve → Save cast**.

In the game use **~ → Studies → Sixth Regiment** or the following
console commands. Substitute `mains`, `limewash`, `blackout` or `saved`
in the first argument. The second takes a group or the name from the
[recipe list](../content/atelier/village/operator/reserve.json).

| Command | View |
| --- | --- |
| `chaos.reserve saved all` | All eight in the saved issue |
| `chaos.reserve mains enlisted` | The first four uniforms |
| `chaos.reserve mains officers-salute` | [The officers at inspection](art/sixth-regiment/inspection.webp) |
| `chaos.reserve limewash enlisted-march` | A file crossing the yard |
| `chaos.reserve blackout colonel-salute` | A single salute |
| `chaos.reserve mains private` | Portrait inside the hall |
| `chaos.reserve limewash major-home` | Full length inside |
| `chaos.reserve mains corporal-path` | Street light |
| `chaos.reserve blackout captain-walk` | A single stride study |
| `chaos.ivar off` | End the study |

[![The Blackout issue in rain](art/sixth-regiment/rain.webp)](art/sixth-regiment/rain.webp)

## Rebuild

Follow the [Second shift rebuild](second-shift.md#refit) with the same
anatomical sources, garment fits and [credits](../content/atelier/village/operator/CREDITS.md).
The bake writes one copy of each shared coat and a separate fitted
kit for each job. The [cap](../scripts/atelier/resident/operator/reserve/headwear.mjs)
follows the head. The [uniform trim](../scripts/atelier/resident/operator/reserve/uniform.mjs)
uses the actual sleeve triangles for bands and chevrons. The
[equipment](../scripts/atelier/resident/operator/reserve/stores.mjs)
hangs from the torso or belt. The three material slots take their
swatches from the civilian sheet.

The four-second salute lifts the right hand past the chest equipment,
holds at the peak and returns to the relaxed pose. Each part of the
fitting samples the same clip time. The original crank cycle remains
available on the hall crew. Run `node scripts/atelier/resident/operator/operator.test.mjs`
to check both movements.
