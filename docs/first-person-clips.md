# First-person arms, weapons and clips

What the player's arms are made of and how to change it. Chaos follows
[the first-person standard](https://github.com/FuzzySlipper/asset-studio/blob/main/docs/motion/first-person-standard.md),
the same as Dagger and Wandering: Parahuman arms, plain weapon models and keyed clips on one rig. The standard explains
every file format. [First-person combat](first-person-combat.md) has the code that times the actions.

## Edit a clip

1. In Asset Studio, open Chaos and then **FPS Studio**.
2. Pick an animation. Its weapon comes along. Keys are on the strip: drag the weapon in the view, or type numbers.
3. **Save** writes the keys and bakes the arms the game loads. Restart the game to see them.

| What | How it behaves |
| --- | --- |
| A still pose (`carbine_idle`, `sabre_idle`, …) | The actions that start and end on it move with it. The aimed and guard poses are poses of their own. |
| `carbine reload (left hand)` and the like | The left hand where it works alone. Other entries move the weapon, and both hands stay on it. |
| A key with a note, such as *the blow lands* | The game's code times that moment and the clip's length. The pose can change, the time cannot: Save says so and writes nothing. |
| Hammer, cylinder, ramrod, speedloader | The game's code moves them. The Lab shows them at rest, and the carbine with its bayonet on. |

Move the weapon before its left hand. The left hand's keys keep the numbers they had, though the hand itself moves along.

## Change the arms

`authoring/specs/arms/arms.json` describes the body, the gloves, the coat sleeves and their colours. Change it, then:

```sh
python3 authoring/tools/arms/bake.py arms     # needs rusty-parahuman beside asset-studio
```

The clips come along. A body with other proportions is refused, because every grip would be off.

## Change a weapon

The weapons are ordinary textured models: `content/atelier/held/<weapon>.glb`. Open one in any 3D tool.

- Keep the joints of its moving parts, by name: the game's code turns them.
- After changing a picture in a model, run `bake.py bake`. It writes the copies the game's shader reads (`<weapon>.png`,
  `<weapon>-orm.png`).
- If the handle changes, correct it in `authoring/motion/arms/rigs/<weapon>.weapon-rig.json`, then run
  `studio motion grip-check`.

[held.wgsl](../content/shaders/held.wgsl) lights arms and weapons alike, in whole steps of colour. Spell sparks are
`sparks.glb`.

## Wrists

A wrist may pass through a strained bend, but must not stay in one. The Lab draws strained stretches yellow and red under
the key strip, and **This key** or **Whole clip** turns the elbows to ease them. Every bake lists what is left.

- `bake.py wrists` lists them for all clips. `bake.py ease` turns the elbows of all clips, `bake.py ease sabre_idle` of one.
- When no elbow helps, turn the weapon in the pose, or the hand on it.
- When that looks wrong too, give the weapon another path: move the hand with the arm and turn the blade less, so that the
  arm carries the blow and not the wrist. Keep the marked keys' strike points.
- No clip has a wrist that stays yellow or red. Keep it that way when you edit one.

## Files

- `authoring/motion/arms/*.motion.json`: the keys. `source/` has the clips they started from, and the keys of that moment.
  A bake moves those clips by what changed in the keys, so an untouched clip plays as it was. A key added by script needs
  one at the same moment in `source/`, in the same pose, or the motion around it swings.
- `content/atelier/held/`: what the game loads. `arms.glb`, `arms.json` and the `.png` files are baked; do not edit them.
- `authoring/tools/arms/bake.py`: `bake` rebuilds them from the keys, `bake --check` says whether they are up to date.
  Both need Asset Studio's `studio` command: set `STUDIO`, or keep asset-studio beside this repository.
