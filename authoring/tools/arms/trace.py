"""Keys for the path a recorded clip takes, as Asset Studio's FPS Lab edits them (motion-spec/1), and the rigs they place.

A key says where the grip is from the eye, which way the weapon points and how it is turned about that. Its own path between
keys is only near the recording: a bake moves the recorded clip by what changed between two specs, so near is enough."""

from __future__ import annotations

import json
import re
from pathlib import Path

import numpy as np
from scipy.interpolate import PchipInterpolator
from scipy.spatial.transform import Rotation as R

from rig import unit

KEYS = Path(__file__).resolve().parents[3] / "authoring/motion/arms"
NEAR_M, NEAR_DEG, MOST_KEYS, APART_S = 0.012, 5.0, 24, 0.045
# The still pose each clip belongs to, by how its name goes on. Saving the pose takes the clips along: every key, or those
# that stand in it.
HOLDS = [("fire_bayonet", "idle_bayonet", "all"), ("reload_bayonet", "idle_bayonet", "all"), ("fix", "idle_bayonet", "all"), ("aim_fire", "aim", "all"), ("fire", "idle", "all"), ("reload", "idle", "all"), ("unfix", "idle", "all"), ("idle_bayonet", "idle", "all"),
         ("stock", "idle", "ends"), ("whip", "idle", "ends"), ("swing", "idle", "ends"), ("overhead", "idle", "ends"), ("sweep", "idle", "ends"),
         ("forehand", "idle", "ends"), ("backhand", "idle", "ends"), ("jab", "idle", "ends"), ("cross", "idle", "ends"), ("hook", "idle", "ends"),
         ("quick", "idle", "ends"), ("long", "idle", "ends"), ("channel", "idle", "all"), ("carry", "idle", "all"), ("throw", "idle", "ends")]


def hold_of(clip: str) -> dict | None:
    family, _, does = clip.partition("_")
    if does == "thrust":
        # A sabre's, or a fixed bayonet's.
        return {"clip": clip.replace("thrust", "idle" if family == "sabre" else "idle_bayonet"), "keys": "ends"}
    for start, hold, keys in HOLDS:
        if does.startswith(start):
            side = re.search(r"_(left|right)$", does) if family == "cast" else None
            return {"clip": f"{family}_{hold}{side.group(0) if side else ''}", "keys": keys}
    return None


def angles(v: np.ndarray) -> np.ndarray:
    """Degrees right and up of straight ahead."""
    v = unit(v)
    return np.degrees(np.stack([np.arctan2(v[..., 0], -v[..., 2]), np.arcsin(np.clip(v[..., 1], -1, 1))], -1))


def seen(v: np.ndarray) -> np.ndarray:
    """Right, up and ahead."""
    return v * [1, 1, -1]


def choose(times: np.ndarray, at: np.ndarray, turn: np.ndarray, always: list[float], eased: bool) -> list[int]:
    """The fewest moments whose blend stays near the path: the worst one left out is added until none is far off."""
    n = len(times)
    keep = {0, n - 1, *(int(np.abs(times - t).argmin()) for t in always)}
    q = R.from_matrix(turn)
    axes = np.concatenate([at, *(turn[:, :, c] * 0.3 for c in (1, 2))], 1)
    while len(keep) < MOST_KEYS:
        keys = sorted(keep)
        t = times[keys]
        if eased:
            i = np.clip(np.searchsorted(t, times, "right") - 1, 0, len(t) - 2)
            u = np.clip((times - t[i]) / (t[i + 1] - t[i]), 0, 1)
            u = (u * u * (3 - 2 * u))[:, None]
            path = axes[keys][i] * (1 - u) + axes[keys][i + 1] * u
        else:
            path = PchipInterpolator(t, axes[keys])(times)
        b, c = unit(path[:, 3:6]), path[:, 6:9]
        c = unit(c - b * (b * c).sum(1, keepdims=True))
        off = np.maximum(np.linalg.norm(path[:, :3] - at, axis=1) / NEAR_M, np.degrees((R.from_matrix(np.stack([np.cross(b, c), b, c], -1)) * q.inv()).magnitude()) / NEAR_DEG)
        off[np.abs(times[:, None] - t[None]).min(1) < APART_S] = 0
        worst = int(off.argmax())
        if off[worst] <= 1:
            break
        keep.add(worst)
    return sorted(keep)


def edited(clip: str) -> list[float]:
    """The moments the clip's keys stand at now. The recording needs keys there too: each stretch between two keys starts and
    stops softly, so with other moments a bake would add that difference to the motion."""
    path = KEYS / f"{clip}.motion.json"
    return [k["t"] for k in json.loads(path.read_text())["layers"][0]["keys"]] if path.exists() else []


def spec(clip: str, rig: dict, times, at, turn, forearm, off_forearm, cues: dict) -> dict:
    """`at` and `turn` place the weapon's model in the view. The forearms run from wrist to elbow."""
    side, grip = rig["side"], np.array(rig["parts"]["primaryGrip"]["point"])
    axis, edge = (turn @ np.array(v, float) for v in (rig["aim"]["axis"], rig["parts"]["cuttingEdge"]["dir"]))
    point = at + turn @ grip
    still = len(times) == 1
    eased = still or any(k in clip for k in ("reload", "fix_", "channel"))
    picked = [0] if still else choose(times, point, turn, [*cues.values(), *(t for t in edited(clip + (".left" if side == "L" else "")) if t <= times[-1])], eased)
    keys = []
    for i in picked:
        key = {"t": round(float(times[i]), 4), "pos": [*angles(point[i]).round(2).tolist(), round(float(np.linalg.norm(point[i])), 4)],
               "aim": angles(axis[i]).round(2).tolist(), "edgeDir": seen(edge[i]).round(4).tolist(), "forearm": seen(unit(forearm[i])).round(3).tolist()}
        if off_forearm is not None:
            key["offForearm"] = seen(unit(off_forearm[i])).round(3).tolist()
        key |= {name: True for name, t in cues.items() if abs(t - times[i]) < 0.002}
        if re.search(r"_aim(_fire)?$", clip) and i == 0:
            key["sights"] = True
        keys.append(key)
    left = side == "L"
    out = {"schema": "motion-spec/1", "rig": "parahuman-mpfb-123-v1", "id": clip + (".left" if left else ""), "name": clip + (".left" if left else ""), "weapon": rig["id"]}
    # Beside a weapon the left hand has no still pose of its own.
    if (hold := hold_of(clip)) and not (left and hold["clip"].partition("_")[0] not in ("fists", "cast", "bomb")):
        out["hold"] = {**hold, "clip": hold["clip"] + (".left" if left else "")}
    out |= {"fps": 60, "duration": 1.0 if still else round(float(times[-1]), 5), "loop": still or "channel" in clip, "stance": "relaxed",
            "events": [{"time": round(t, 4), "name": name} for name, t in cues.items()],
            "layers": [{"weaponIk": side, "mode": "set", "curve": "eased" if eased else "flow", "posAt": "primaryGrip", "leadWith": "cuttingEdge",
                        "lockOffHand": off_forearm is not None, "label": "Left hand" if left else "Right hand" if rig["id"] == "right-hand" else "Weapon path", "keys": keys}]}
    return out


def text(spec: dict) -> str:
    """Indented, with each key on a line of its own."""
    def flat(match: re.Match) -> str:
        return json.dumps(json.loads(match.group(0)), separators=(", ", ": "))

    return re.sub(r"\{\s+\"(?:t|time)\": [^{}]*\}", flat, json.dumps(spec, indent=2, ensure_ascii=False)) + "\n"


def weapon_rig(name: str, seat: dict, grip: np.ndarray, blade: bool, reach: float) -> dict:
    """A weapon on the rig's weapon joint, pointing along its barrel or blade. Its edge is what it strikes with, or a gun's underside."""
    axis, edge = ([0, 1, 0], [0, 0, -1]) if blade else ([0, 0, -1], [0, -1, 0])
    return {"schema": "asset-studio.weapon-rig/1", "id": name, "weapon": f"{name}.glb", "side": "R", "handBone": "weapon_r",
            "recipe": {"sword": "sword", "pickaxe": "axe", "sledgehammer": "axe", "carbine": "longarm", "flint-rifle": "longarm"}.get(name, "pistol"),
            "socket": {"position": seat["at"], "quaternion": seat["turn"]},
            "aim": {"origin": [0, 0, 0], "axis": axis, "up": [-v for v in edge], "muzzle": [round(v * reach, 4) for v in axis]},
            "parts": {"primaryGrip": {"point": grip.round(6).tolist(), "axis": axis, "facing": edge, "lengthM": 0.1, "radiusM": 0.017},
                      "cuttingEdge": {"dir": edge, "point": [round(v * reach * 0.8, 4) for v in axis]}}}


def hand_rig(side: str, turned: np.ndarray, knuckles: np.ndarray) -> dict:
    """A bare hand, keyed at its knuckles: it points where the straight fingers would, with the thumb on top."""
    return {"schema": "asset-studio.weapon-rig/1", "id": f"{side}-hand", "recipe": "fist", "side": side[0].upper(), "handBone": f"hand_{side[0]}",
            "socket": {"position": (turned.T @ knuckles).round(6).tolist(), "quaternion": R.from_matrix(turned.T).as_quat().round(7).tolist()},
            "aim": {"origin": [0, 0, 0], "axis": [0, 0, -1], "up": [0, 1, 0], "muzzle": [0, 0, -0.1]},
            "parts": {"primaryGrip": {"point": [0, 0, 0], "axis": [0, 0, -1], "facing": [0, -1, 0], "lengthM": 0.08, "radiusM": 0.02},
                      "cuttingEdge": {"dir": [0, -1, 0], "point": [0, 0, 0]}}}
