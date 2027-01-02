# First-person clips

A second way to move the player's arms, beside the [procedural one](first-person-combat.md): every action is a clip that
can be edited key by key in Asset Studio. The procedural arms stay the default. `range.arms clips` switches to the clips,
`range.arms curves` switches back.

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

## Wrists

A wrist may pass through a strained bend, but must not stay in one. The Lab draws strained stretches yellow and red under
the key strip, and **This key** or **Whole clip** turns the elbows to ease them. Every bake lists what is left.

- `bake.py wrists` lists them for all clips. `bake.py ease` turns the elbows of all clips, `bake.py ease sabre_idle` of one.
- When no elbow helps, turn the hand on its weapon: `TURNED` in `hold.py`, then `clips.py`. Or turn the weapon in the pose.
- When that looks wrong too, give the weapon another path: move the hand with the arm and turn the blade less, so that the
  arm carries the blow and not the wrist. Keep the marked keys' strike points.
- No clip has a wrist that stays yellow or red. Keep it that way when you edit one.

## Files

- `authoring/motion/arms/*.motion.json`: the keys. `source/` has the recording of the procedural arms and the keys traced
  from it. A bake moves the recording by what changed in the keys, so an untouched clip plays as recorded. A key added by
  script needs one at the same moment in `source/`, in the recorded pose, or the motion around it swings.
- `content/atelier/arms/`: the baked arms the game loads. Do not edit them by hand.
- `authoring/tools/arms/bake.py`: `bake` rebuilds them from the keys, `bake --check` says whether they are up to date.
  Both need Asset Studio's `studio` command: set `STUDIO`, or keep asset-studio beside this repository.
- `authoring/tools/arms/clips.py`: makes the recording again after the procedural arms change; its first lines say how. Edited keys are kept.
- `authoring/tools/arms/hold.py`: fits the trigger hand round the long guns' stocks, and turns other hands on their weapons where a wrist could not follow.
