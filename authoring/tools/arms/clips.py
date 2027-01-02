#!/usr/bin/env python3
"""Turns the recorded first-person motion into clips on the standard first-person rig, with Chaos's own gloves.

    dotnet run --project authoring/tools/arms/ArmsRecord -c Release -- content <takes folder>
    python3 authoring/tools/arms/clips.py <takes folder>

Writes the recorded clips and the keys traced from them into authoring/motion/arms/source, the gloves and arms.json into
content/atelier/arms, and bakes the clips (see bake.py). Says how far the clips are from what was recorded. Clips whose keys
were edited since keep their edits, which then apply to the new recording."""

from __future__ import annotations

import json
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np
from scipy.spatial.transform import Rotation as R, Slerp

import arms_glb
import bake
import trace
from rig import DIGITS, FLIP, FOREARM, UPPER, Glove, Skeleton, along, fit_digits, fit_grip, grips, metres, sampled, unit

ROOT = Path(__file__).resolve().parents[3]
OUT = ROOT / "content/atelier/arms"
KEYS = ROOT / "authoring/motion/arms"
# Hands that hold.py fitted to a stock. The rest are fitted here, to the lines of the gloves they stand in for.
HOLDS = Path(__file__).resolve().parent / "holds.json"
FIT_RATE = 60
TURN_WITHIN, MOVE_WITHIN = np.radians(0.05), 0.00005
# The sleeve joints of each arm, by the joint its glove hangs from.
SLEEVES = {
    "right": ("Shooting forearm", "Shooting upper sleeve"),
    "left": ("Elbow", "Upper sleeve"),
    "both": ("{} forearm", "{} upper sleeve"),
}
# How each model lies on the rig's weapon joint, which points along the barrel or blade with the weapon's top up.
BARREL = R.from_euler("y", 180, degrees=True)
# A blade or a haft stands along +Y and strikes with its -Z side.
HAFT = R.from_matrix(np.array([[-1.0, 0, 0], [0, 0, 1], [0, 1, 0]]))
LIES = {"sword": HAFT, "pickaxe": HAFT, "sledgehammer": HAFT, "carbine": BARREL, "flint-rifle": BARREL, "flint-pistol": BARREL, "pistol": BARREL}
# An arm that has nothing to do waits here, below the view.
STOWED = {"wrist": np.array([0.20, -0.50, -0.26]), "elbow": np.array([0.27, -0.62, -0.07]), "shoulder": np.array([0.26, -0.30, 0.02])}


def rotation(m) -> np.ndarray:
    return R.from_matrix(m).as_matrix()


def frame(a: np.ndarray, b: np.ndarray) -> np.ndarray:
    """A turn for each pair of directions: the first kept, the second as near as it goes."""
    a = unit(a)
    b = unit(b - a * (a * b).sum(-1, keepdims=True))
    return np.stack([a, b, np.cross(a, b)], -1)


class Takes:
    def __init__(self, folder: Path):
        self.index = json.loads((folder / "takes.json").read_text())
        self.bytes = np.memmap(folder / "takes.bin", np.float32, "r")

    def read(self, take: dict) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
        """Times, then place and turn of the weapon and every joint in view space, then each joint's scale."""
        names = self.index["models"][take["model"]]
        n = take["frames"]
        raw = np.array(self.bytes[take["offset"] // 4:][:n * (len(names) + 1) * 8], float).reshape(n, len(names) + 1, 8)
        hold = R.from_quat(raw[:, 0, 3:7]).as_matrix()
        turn = R.from_quat(raw[:, 1:, 3:7].reshape(-1, 4)).as_matrix().reshape(n, -1, 3, 3)
        place = np.einsum("nij,nkj->nki", hold, raw[:, 1:, :3]) + raw[:, :1, :3]
        turn = np.einsum("nij,nkjl->nkil", hold, turn)
        return np.linspace(0, take["length"], n), np.concatenate([raw[:, :1, :3], place], 1), np.concatenate([hold[:, None], turn], 1), raw[:, 1:, 7], names


def hand_over(glove: Glove, built: dict, hand: dict, fitted, times, place, turn, scale, names, given=None) -> dict:
    """What one arm does through a take: where its wrist, elbow and shoulder are, how each turns, and its digits' bends."""
    rest = np.array([metres(j["centre"]) for j in built["joints"]])
    # A weapon's model may have more joints than the glove was built with, always after them.
    at = {i: names.index(j["name"]) for i, j in enumerate(built["joints"])}
    palm = hand["palm"]
    grip_turn, grip_at, bends, _ = fitted
    j = at[palm] + 1
    shown = scale[:, at[palm]] > 0.5
    wrist = place[:, j] + np.einsum("nij,j->ni", turn[:, j], grip_at - rest[palm])
    hand_turn = turn[:, j] @ grip_turn

    side = hand["side"]
    pair = SLEEVES["both"] if "Left arm" in names else SLEEVES[side]
    fore, upper = (names.index(n.format(side.capitalize())) for n in pair)
    back = metres(hand["wrist"])
    bone = rest[next(i for i, x in at.items() if x == fore)] - back
    across = metres(hand["across"]) * 100
    # The sleeve as it was. The wrist sits a little further back in the open glove, so aim at the same elbow from there.
    elbow_was = place[:, fore + 1]
    shoulder_was = elbow_was + np.einsum("nij,j->ni", turn[:, upper + 1], unit(bone)) * UPPER
    elbow = wrist + unit(elbow_was - wrist) * FOREARM
    shoulder = elbow + unit(shoulder_was - elbow) * UPPER
    straight = frame(np.array([0, 0, 1.0]), np.array([0, 1.0, 0]))
    fore_turn = frame(elbow - wrist, np.einsum("nij,j->ni", turn[:, fore + 1], across)) @ straight.T
    upper_turn = frame(shoulder - elbow, np.einsum("nij,j->ni", turn[:, upper + 1], across)) @ straight.T

    # Lines only move against the palm where a digit has joints of its own.
    digits = [*hand["fingers"], hand["thumb"]]
    lines = [metres(d["path"]) for d in digits]
    weights = []
    for d in digits:
        # As the leather is weighted: each joint takes over about its own place on the line.
        w = np.zeros((len(d["path"]), 1 + len(d["joints"])))
        w[:, 0] = 1
        for k, (_, where) in enumerate(d["joints"]):
            s = np.clip(0.5 + (np.arange(len(w)) - where) * 0.91, 0, 1)
            s = s * s * (3 - 2 * s)
            w[:, k] *= 1 - s
            w[:, k + 1] = s
            w[:, :k] *= (1 - s)[:, None]
        weights.append(w)

    def lines_at(n: int) -> list[np.ndarray]:
        out = []
        for d, line, w in zip(digits, lines, weights):
            total = np.zeros_like(line)
            for k, b in enumerate([palm, *[x[0] for x in d["joints"]]]):
                world = place[n, at[b] + 1] + (line - rest[b]) @ turn[n, at[b] + 1].T
                total += w[:, k:k + 1] * world
            out.append((total - wrist[n]) @ hand_turn[n])
        return out

    count = len(times)
    all_bends = np.repeat(bends[None], count, 0)
    gap = np.zeros(count)
    moving = [at[b] + 1 for d in digits for b, _ in d["joints"]]
    if given and moving:
        # The digits keep to that hold and take only what moves: a finger on a trigger.
        for i, d in enumerate(digits[:4]):
            if d["joints"]:
                j = at[d["joints"][0][0]] + 1
                local = R.from_matrix(np.einsum("nji,njk->nik", turn[:, at[palm] + 1], turn[:, j]))
                pull = (local * local[0].inv()).as_rotvec() @ across / np.linalg.norm(across)
                all_bends[:, 4 * i] += np.abs(pull)
        if "aside" in given:
            j = at[hand["thumb"]["joints"][0][0]] + 1
            off = R.from_matrix(np.einsum("nji,njk->nik", turn[:, at[palm] + 1], turn[:, j])).magnitude() / np.radians(95.1)
            all_bends[:, 16:] += off[:, None] * (np.array(given["aside"]) - bends[16:])
    elif moving and count > 1:
        step = max(1, round((count - 1) / (times[-1] * FIT_RATE)))
        keys = sorted({*range(0, count, step), count - 1})
        last, last_shape, got = bends, None, []
        for n in keys:
            shape = np.concatenate([(turn[n, at[palm] + 1].T @ turn[n, m]).ravel() for m in moving])
            if shown[n] and (last_shape is None or np.abs(shape - last_shape).max() > 1e-5):
                last, last_shape = fit_digits(glove, lines_at(n), last), shape
            got.append(last)
        all_bends = np.stack([np.interp(np.arange(count), keys, np.array(got)[:, c]) for c in range(len(bends))], -1)
    elif moving:
        all_bends[0] = fit_digits(glove, lines_at(0), bends) if shown[0] else bends
    for n in range(0, count, max(1, count // 60)):
        miss = []
        for i, line in enumerate(lines_at(n)):
            joints = (glove.finger(i, all_bends[n, 4 * i:4 * i + 4]) if i < 4 else glove.thumb_at(all_bends[n, 16:]))[1]
            points, left = sampled(joints)
            miss.append(np.linalg.norm(points - along(line, left), axis=1)[3:])
        gap[n] = np.median(np.concatenate(miss)) * 1000 if shown[n] else 0
    return dict(shown=shown, wrist=wrist, hand=hand_turn, elbow=elbow, shoulder=shoulder, fore=fore_turn, upper=upper_turn, bends=all_bends, gap=gap)


def stowed(glove: Glove, count: int) -> dict:
    flip = np.array([glove.sign, 1, 1])
    w, e, s = (STOWED[k] * flip for k in ("wrist", "elbow", "shoulder"))
    e = w + unit(e - w) * FOREARM
    s = e + unit(s - e) * UPPER
    straight = frame(np.array([0, 0, 1.0]), np.array([0, 1.0, 0]))
    up = np.array([-glove.sign * 0.5, 0.2, -1.0])
    one = lambda m: np.repeat(np.asarray(m)[None], count, 0)  # noqa: E731
    fore = frame(e - w, up) @ straight.T
    bends = np.concatenate([np.radians([30, 0, 35, 20])] * 4 + [np.zeros(6)])
    return dict(shown=np.zeros(count, bool), wrist=one(w), hand=one(fore), elbow=one(e), shoulder=one(s), fore=one(fore),
                upper=one(frame(s - e, up) @ straight.T), bends=one(bends), gap=np.zeros(count))


def hold_hidden(arm: dict) -> dict:
    """While a hand was not drawn, it waits where it was last seen or will first be: below the view either way."""
    seen = np.flatnonzero(arm["shown"])
    if len(seen) in (0, len(arm["shown"])):
        return arm
    near = seen[np.abs(np.arange(len(arm["shown"]))[:, None] - seen[None]).argmin(1)]
    return {k: (v if k in ("shown", "gap") else v[near]) for k, v in arm.items()}


def held(model: str) -> dict:
    """The hands hold.py fitted to this model."""
    return json.loads(HOLDS.read_text()).get(model, {})


SKELETON = Skeleton()


def mount(model: str) -> dict | None:
    """Where the model lies on the weapon joint. The joint is at the middle of the right hand's grip."""
    if model not in LIES:
        return None
    hand = next(h for h in grips(model)["hands"] if h["side"] == "right")
    point = np.mean([along(metres(f["path"]), np.array([0.03, 0.06])).mean(0) for f in hand["fingers"][1:]], 0)
    turn = LIES[model]
    return {"at": point, "turn": turn.as_matrix()}


def reach(model: str) -> float:
    """Metres from a model's origin to its muzzle or point."""
    g, _ = arms_glb.read_glb(ROOT / f"content/atelier/bare/{model}.glb")
    boxes = [g["accessors"][p["attributes"]["POSITION"]] for p in g["meshes"][0]["primitives"]]
    return max(b["max"][1] for b in boxes) if LIES[model] is HAFT else -min(b["min"][2] for b in boxes)


MOUNTS = {m: mount(m) for m in LIES}
SEATS = {m: {"at": (-(h["turn"].T @ h["at"])).round(6).tolist(), "turn": R.from_matrix(h["turn"].T).as_quat().round(7).tolist()} for m, h in MOUNTS.items()}
KNUCKLES = {side: glove.fingers[1][0] * [0, 1, 1] for side, glove in SKELETON.gloves.items()}
RIGS = {f"{side}-hand": trace.hand_rig(side, SKELETON.turned[f"hand_{side[0]}"], KNUCKLES[side]) for side in SKELETON.gloves}
RIGS |= {m: trace.weapon_rig(m, SEATS[m], h["at"], LIES[m] is HAFT, reach(m)) for m, h in MOUNTS.items()}


def convert(job: tuple) -> dict:
    folder, take, fits, mounts = job
    takes = Takes(Path(folder))
    times, place, turn, scale, names = takes.read(take)
    count = len(times)
    arms = {}
    built = grips(take["model"])
    for hand in built["hands"]:
        # A hand fitted to the wood keeps its own hold. One that was only turned still follows the built-in digits.
        own = held(take["model"]).get(hand["side"], {})
        arms[hand["side"]] = hold_hidden(hand_over(SKELETON.gloves[hand["side"]], built, hand, fits[take["model"]][hand["side"]], times, place, turn, scale, names, own if "aside" in own else None))
    if "with" in take:
        other = take["with"]
        t2, p2, r2, s2, n2 = takes.read(other)
        built = grips(other["model"])
        hand = next(h for h in built["hands"] if h["side"] == "left")
        arms["left"] = hold_hidden(hand_over(SKELETON.gloves["left"], built, hand, fits[other["model"]]["left"], t2, p2, r2, s2, n2))
    for side, glove in SKELETON.gloves.items():
        if side not in arms or not arms[side]["shown"].any():
            arms[side] = stowed(glove, count)

    world = {n: (np.repeat((FLIP @ r)[None], count, 0), np.repeat((FLIP @ p)[None], count, 0)) for n, (r, p) in SKELETON.rest.items()}
    here = mounts.get(take["model"])
    if here:
        world["weapon_r"] = (turn[:, 0] @ here["turn"], place[:, 0] + np.einsum("nij,j->ni", turn[:, 0], here["at"]))
    for side, arm in arms.items():
        k, glove, turned = side[0], SKELETON.gloves[side], SKELETON.turned

        def put(name, r, p):
            world[f"{name}_{k}"] = (r @ turned[f"{name}_{k}"], p)

        put("upperarm", arm["upper"], arm["shoulder"])
        for n, where in (("upperarm_twist_01", 0.35), ("upperarm_twist_02", 0.7)):
            put(n, arm["upper"], arm["shoulder"] + (arm["elbow"] - arm["shoulder"]) * where)
        put("lowerarm", arm["fore"], arm["elbow"])
        put("lowerarm_twist_01", arm["fore"], arm["elbow"] + (arm["wrist"] - arm["elbow"]) * 0.8)
        half = R.from_rotvec((R.from_matrix(arm["upper"]) * R.from_matrix(arm["fore"]).inv()).as_rotvec() / 2) * R.from_matrix(arm["fore"])
        put("lowerarm_twist_02", half.as_matrix(), arm["elbow"])
        put("hand", arm["hand"], arm["wrist"])
        base = SKELETON.glove_space(side)
        digits = [[glove.finger(i, b[4 * i:4 * i + 4]) for b in arm["bends"]] for i in range(4)] + [[glove.thumb_at(b[16:]) for b in arm["bends"]]]
        for i, d in enumerate((*DIGITS, "thumb")):
            r = np.array([x[0] for x in digits[i]])
            p = np.array([x[1] for x in digits[i]])
            for j in range(3):
                put(f"{d}_0{j + 1}", arm["hand"] @ r[:, j], arm["wrist"] + np.einsum("nij,nj->ni", arm["hand"], p[:, j]))
            if i < 4:
                rest = FLIP @ SKELETON.rest[f"{d}_metacarpal_{k}"][1] - base
                put(f"{d}_metacarpal", arm["hand"], arm["wrist"] + np.einsum("nij,j->ni", arm["hand"], rest))

    # From the view to the rig, and each joint against its parent.
    tracks, moved = {}, {}
    fp = {n: (FLIP @ r, p @ FLIP.T) for n, (r, p) in world.items()}
    for name, parent in zip(SKELETON.joints, SKELETON.parent):
        r, p = fp[name]
        if parent >= 0:
            pr, pp = fp[SKELETON.joints[parent]]
            r, p = np.einsum("nji,njk->nik", pr, r), np.einsum("nji,nj->ni", pr, p - pp)
        q = R.from_matrix(r).as_quat()
        q[1:] *= np.where(np.cumsum((q[1:] * q[:-1]).sum(1) < 0) % 2, -1, 1)[:, None]
        tracks[name] = thin(times, q, True)
        if name.startswith(("weapon_r", "upperarm_l", "upperarm_r")) and "twist" not in name:
            moved[name] = thin(times, p, False)
    bent = {}
    for side, arm in arms.items():
        if arm["shown"].any():
            v = np.einsum("nji,nj->ni", arm["hand"], unit(arm["wrist"] - arm["elbow"]))[arm["shown"]]
            s = SKELETON.gloves[side].sign
            # Ahead is -Z in the glove, the palm is on -X for the right hand and the index up.
            bent[side] = (float(np.degrees(np.arctan2(v[:, 0] * s, -v[:, 2])).min()), float(np.degrees(np.arctan2(v[:, 0] * s, -v[:, 2])).max()),
                          float(np.degrees(np.arcsin(v[:, 1])).min()), float(np.degrees(np.arcsin(v[:, 1])).max()))
    paths = []
    bones = {side: arm["elbow"] - arm["wrist"] for side, arm in arms.items()}
    cues = take.get("cues") or {}
    if here:
        # Hands that hold the weapon or work at it go with it. One on guard beside a pistol does not.
        both = arms["left"]["shown"].any() and "with" not in take or take["name"].endswith("_reload")
        paths.append(trace.spec(take["name"], RIGS[take["model"]], times, place[:, 0], turn[:, 0], bones["right"], bones["left"] if both else None, cues))
    for side in SKELETON.gloves:
        hand = arms[side]
        alone = not here or side == "left" and ("with" in take or any(k in take["name"] for k in ("reload", "fix_")))
        if alone and hand["shown"].any():
            knuckles = hand["wrist"] + np.einsum("nij,j->ni", hand["hand"], KNUCKLES[side])
            paths.append(trace.spec(take["name"], RIGS[f"{side}-hand"], times, knuckles, hand["hand"], bones[side], None, cues))
    return dict(name=take["name"], paths=paths, length=float(times[-1]), tracks=tracks, moved=moved, gap={s: float(a["gap"].max()) for s, a in arms.items()}, bent=bent,
                check=check(times, tracks, moved, fp))


def thin(times: np.ndarray, values: np.ndarray, turns: bool) -> tuple[np.ndarray, np.ndarray]:
    """Drops every key that its neighbours already say."""
    if len(times) == 1:
        return np.array([0, 1.0]), np.repeat(values, 2, 0)

    def off(a, b):
        u = ((times[a:b + 1] - times[a]) / (times[b] - times[a]))[:, None]
        v = values[a] * (1 - u) + values[b] * u
        if not turns:
            return np.linalg.norm(v - values[a:b + 1], axis=1).max() > MOVE_WITHIN
        v = Slerp([0, 1], R.from_quat(values[[a, b]]))(u[:, 0]).as_quat()
        return 2 * np.arccos(np.clip(np.abs((v * values[a:b + 1]).sum(1)), 0, 1)).max() > TURN_WITHIN

    keep, a, n = [0], 0, len(times)
    while a < n - 1:
        low, high = a + 1, a + 2
        while high < n and not off(a, high):
            low, high = high, min(a + 2 * (high - a), n - 1) if high < n - 1 else n
        high = min(high, n - 1)
        while high - low > 1:
            mid = (low + high) // 2
            low, high = (mid, high) if not off(a, mid) else (low, mid)
        a = low
        keep.append(a)
    return times[keep], values[keep]


def check(times, tracks, moved, fp) -> dict:
    """Plays the thinned clip back and says how far it strays from the recording, in millimetres."""
    at = np.linspace(0, times[-1], min(len(times), 120)) if len(times) > 1 else np.zeros(1)
    nearest = np.rint(at / times[-1] * (len(times) - 1)).astype(int) if len(times) > 1 else np.zeros(1, int)
    at = times[nearest]
    world = {}
    for name, parent in zip(SKELETON.joints, SKELETON.parent):
        t, q = tracks[name]
        r = Slerp(t, R.from_quat(q))(at).as_matrix()
        rest_r, rest_p = SKELETON.rest[name]
        up = SKELETON.rest[SKELETON.joints[parent]] if parent >= 0 else (np.eye(3), np.zeros(3))
        p = np.repeat((up[0].T @ (rest_p - up[1]))[None], len(at), 0)
        if name in moved:
            p = np.stack([np.interp(at, moved[name][0], moved[name][1][:, c]) for c in range(3)], -1)
        if parent >= 0:
            pr, pp = world[SKELETON.joints[parent]]
            r, p = pr @ r, pp + np.einsum("nij,nj->ni", pr, p)
        world[name] = (r, p)
    return {n: float(np.linalg.norm(world[n][1] - fp[n][1][nearest], axis=1).max() * 1000) for n in ("weapon_r", "hand_r", "hand_l", "index_03_r", "index_03_l")}


def gloves_glb() -> tuple[dict, bytearray]:
    """The casting gloves and sleeves, without the spell's sparks, on the rig."""
    g, data = arms_glb.read_glb(ROOT / "content/atelier/casting.glb")
    names = [g["nodes"][i]["name"] for i in g["skins"][0]["joints"]]
    to = {}
    for side in SKELETON.gloves:
        k, s = side[0], side.capitalize()
        to |= {f"{s} palm": f"hand_{k}", f"{s} forearm": f"lowerarm_{k}", f"{s} upper sleeve": f"upperarm_{k}", f"{s} elbow fold": f"lowerarm_twist_02_{k}",
               f"{s} thumb": f"thumb_01_{k}", f"{s} thumb tip": f"thumb_03_{k}"}
        for i, d in enumerate(DIGITS):
            to |= {f"{s} finger {i}": f"{d}_01_{k}", f"{s} middle {i}": f"{d}_02_{k}", f"{s} tip {i}": f"{d}_03_{k}"}
    out = {"asset": {"version": "2.0", "generator": "worlds-chaos authoring/tools/arms", "extras": {"rigProfile": "fp-view-68", "contractVersion": "first-person-v1", "boneCount": 68}},
           "scene": 0, "buffers": [{}], "bufferViews": [], "accessors": [], "materials": [], "meshes": [{"name": "Redgate gloves", "primitives": []}]}
    blob = bytearray()

    def store(values: np.ndarray, kind: str, component: int, bounds=False) -> int:
        blob.extend(bytes(-len(blob) % 4))
        out["bufferViews"].append({"buffer": 0, "byteOffset": len(blob), "byteLength": values.nbytes})
        blob.extend(values.tobytes())
        acc = {"bufferView": len(out["bufferViews"]) - 1, "componentType": component, "count": len(values), "type": kind}
        if bounds:
            acc |= {"min": values.min(0).tolist(), "max": values.max(0).tolist()}
        out["accessors"].append(acc)
        return len(out["accessors"]) - 1

    def array(i: int) -> np.ndarray:
        a = g["accessors"][i]
        view = g["bufferViews"][a["bufferView"]]
        kind = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}[a["componentType"]]
        width = arms_glb.WIDTH[a["type"]]
        start = view.get("byteOffset", 0) + a.get("byteOffset", 0)
        stride = view.get("byteStride", 0) or width * np.dtype(kind).itemsize
        return np.lib.stride_tricks.as_strided(np.frombuffer(data, kind, -1 if False else (stride * (a["count"] - 1)) // np.dtype(kind).itemsize + width, start), (a["count"], width), (stride, np.dtype(kind).itemsize)).copy()

    finishes = []
    for prim in g["meshes"][0]["primitives"]:
        a = prim["attributes"]
        joints, weights = array(a["JOINTS_0"]).astype(int), array(a["WEIGHTS_0"])
        tri = array(prim["indices"])[:, 0].reshape(-1, 3)
        main = np.array(names)[joints[np.arange(len(joints)), weights.argmax(1)]]
        tri = tri[~np.char.startswith(main[tri[:, 0]].astype(str), "Spark")]
        if not len(tri):
            continue
        used, tri = np.unique(tri, return_inverse=True)
        tri = tri.reshape(-1, 3)
        side = np.char.startswith(main[used].astype(str), "Left")
        base = np.where(side[:, None], SKELETON.glove_space("left"), SKELETON.glove_space("right"))
        index = np.array([[SKELETON.joints.index(to[names[j]]) if w > 0 else 0 for j, w in zip(js, ws)] for js, ws in zip(joints[used], weights[used])], np.uint16)
        position = ((array(a["POSITION"])[used] + base) @ FLIP.T).astype(np.float32)
        finish = g["materials"][prim["material"]]
        finishes.append(finish["name"])
        metal = finish["name"] in ("steel", "iron", "gold", "bronze")
        # For Asset Studio's first-person tab. The game has finishes of its own.
        out["materials"].append({**finish, "pbrMetallicRoughness": {"metallicFactor": 0.3 if metal else 0, "roughnessFactor": 0.5 if metal else 0.9}})
        out["meshes"][0]["primitives"].append({"material": len(out["materials"]) - 1, "indices": store(tri.ravel().astype(np.uint32)[:, None], "SCALAR", 5125), "attributes": {
            "POSITION": store(position, "VEC3", 5126, True), "NORMAL": store((array(a["NORMAL"])[used] @ FLIP.T).astype(np.float32), "VEC3", 5126),
            "TEXCOORD_0": store(array(a["TEXCOORD_0"])[used], "VEC2", 5126), "COLOR_0": store(array(a["COLOR_0"])[used], "VEC3", 5126),
            "JOINTS_0": store(index, "VEC4", 5123), "WEIGHTS_0": store(weights[used], "VEC4", 5126)}})

    nodes, binds = [], []
    for name, parent in zip(SKELETON.joints, SKELETON.parent):
        r, p = SKELETON.rest[name]
        binds.append(np.block([[r.T, (-r.T @ p)[:, None]], [np.zeros((1, 3)), 1]]).T.ravel())
        if parent >= 0:
            pr, pp = SKELETON.rest[SKELETON.joints[parent]]
            r, p = pr.T @ r, pr.T @ (p - pp)
            nodes[parent].setdefault("children", []).append(len(nodes))
        nodes.append({"name": name, "translation": p.tolist(), "rotation": R.from_matrix(r).as_quat().tolist()})
    nodes.append({"name": "Redgate gloves", "mesh": 0, "skin": 0})
    out |= {"nodes": nodes, "scenes": [{"nodes": [0, len(nodes) - 1]}],
            "skins": [{"joints": list(range(len(SKELETON.joints))), "skeleton": 0, "inverseBindMatrices": store(np.array(binds, np.float32), "MAT4", 5126)}]}
    return (out, blob), finishes


def bones_only(model: tuple[dict, bytearray]) -> tuple[dict, bytearray]:
    """The rig as the gloves have it, with one speck of a mesh: readers look for a skin."""
    g, data = model
    blob = bytearray(np.zeros((3, 3), np.float32).tobytes() + np.zeros((3, 4), np.uint16).tobytes() + np.tile(np.float32([1, 0, 0, 0]), (3, 1)).tobytes())
    binds = g["accessors"][g["skins"][0]["inverseBindMatrices"]]
    start = g["bufferViews"][binds["bufferView"]]["byteOffset"] + binds.get("byteOffset", 0)
    blob += data[start:start + binds["count"] * 64]
    views, at = [], 0
    for size in (36, 24, 48, binds["count"] * 64):
        views.append({"buffer": 0, "byteOffset": at, "byteLength": size})
        at += size
    nodes = json.loads(json.dumps(g["nodes"]))
    nodes[-1]["name"] = "Speck"
    return {"asset": g["asset"], "scene": 0, "scenes": g["scenes"], "nodes": nodes, "buffers": [{}], "bufferViews": views,
            "skins": [{**g["skins"][0], "inverseBindMatrices": 3}],
            "meshes": [{"primitives": [{"attributes": {"POSITION": 0, "JOINTS_0": 1, "WEIGHTS_0": 2}}]}],
            "accessors": [{"bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 0], "max": [0, 0, 0]},
                          {"bufferView": 1, "componentType": 5123, "count": 3, "type": "VEC4"}, {"bufferView": 2, "componentType": 5126, "count": 3, "type": "VEC4"},
                          {"bufferView": 3, "componentType": 5126, "count": binds["count"], "type": "MAT4"}]}, blob


def with_clips(model: tuple[dict, bytearray], clips: list[dict]) -> tuple[dict, bytearray]:
    g, data = model
    node = {n: i for i, n in enumerate(SKELETON.joints)}
    data.extend(bytes(-len(data) % 4))
    start, block, kept = len(data), bytearray(), {}
    view = len(g["bufferViews"])

    def store(values, kind, timed):
        raw = np.asarray(values, np.float32).tobytes()
        if (kind, raw) not in kept:
            acc = {"bufferView": view, "byteOffset": len(block), "componentType": 5126, "count": len(values), "type": kind}
            if timed:
                acc |= {"min": [float(np.float32(values[0]))], "max": [float(np.float32(values[-1]))]}
            block.extend(raw)
            g["accessors"].append(acc)
            kept[kind, raw] = len(g["accessors"]) - 1
        return kept[kind, raw]

    g["animations"] = []
    for clip in clips:
        samplers, channels = [], []
        for path, tracks, kind in (("rotation", clip["tracks"], "VEC4"), ("translation", clip["moved"], "VEC3")):
            for name, (t, v) in tracks.items():
                samplers.append({"input": store(t, "SCALAR", True), "output": store(v, kind, False)})
                channels.append({"sampler": len(samplers) - 1, "target": {"node": node[name], "path": path}})
        g["animations"].append({"name": clip["name"], "samplers": samplers, "channels": channels})
    g["bufferViews"].append({"buffer": 0, "byteOffset": start, "byteLength": len(block)})
    return g, data + block


def main() -> None:
    folder = Path(sys.argv[1])
    takes = Takes(folder).index["takes"]
    by_name = {t["name"]: t for t in takes}
    jobs = []
    fits = {m: {h["side"]: fit_grip(SKELETON.gloves[h["side"]], h) for h in grips(m)["hands"]} for m in {t["model"] for t in takes}}
    for m in fits:
        fits[m] |= {side: (R.from_quat(h["turn"]).as_matrix(), np.array(h["at"]), np.array(h["bends"]), 0.0) for side, h in held(m).items()}
    for take in takes:
        if take["name"] in ("revolver_reload_left", "fists_offguard"):
            continue
        # Where the game draws the left hand as a model of its own, one clip holds both.
        other = {"revolver_reload": "revolver_reload_left", "revolver_guard": "fists_offguard", "flintpistol_guard": "fists_offguard"}.get(take["name"])
        if other:
            take = take | {"with": by_name[other]}
        jobs.append((str(folder), take, fits, MOUNTS))
    with ProcessPoolExecutor(12) as pool:
        clips = list(pool.map(convert, jobs))
    model, finishes = gloves_glb()
    source = KEYS / "source"
    arms_glb.write_glb(source / "arms.clips.glb", *with_clips(bones_only(model), clips))
    arms_glb.write_glb(OUT / "arms.glb", *model)
    for name, rig in RIGS.items():
        path = KEYS / f"rigs/{name}.weapon-rig.json"
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps(rig, indent=2) + "\n")
    kept = []
    for path in (p for c in clips for p in c["paths"]):
        was, now, new = source / f"{path['name']}.motion.json", KEYS / f"{path['name']}.motion.json", trace.text(path)
        if now.exists() and was.exists() and now.read_text() != was.read_text():
            kept.append(path["name"])
        else:
            now.write_text(new)
        was.write_text(new)
    looks = {}
    for path in sorted((ROOT / "content/atelier/bare").glob("*.glb")):
        g, _ = arms_glb.read_glb(path)
        looks[path.stem] = [g["materials"][p["material"]]["name"] for p in g["meshes"][0]["primitives"]]
    (OUT / "arms.json").write_text(json.dumps({"finishes": {"arms": finishes, **looks}, "weapons": SEATS,
        "clips": {c["name"]: {"length": round(c["length"], 5), **({"cues": {k: round(v, 5) for k, v in by_name[c["name"]]["cues"].items()}} if by_name[c["name"]]["cues"] else {})} for c in clips}}, indent=2) + "\n")
    bake.main(["bake"])
    if kept:
        print(f"Kept the edits of {', '.join(kept)}: look at them again")
    print(f"{'clip':26}{'grip gap mm':>14}{'play-back mm':>14}   wrist: flexion, towards thumb (degrees)")
    for c in clips:
        gap = "/".join(f"{c['gap'][s]:.1f}" for s in ("left", "right"))
        bent = "  ".join(f"{s[0].upper()} {b[0]:.0f}..{b[1]:.0f}, {b[2]:.0f}..{b[3]:.0f}" for s, b in c["bent"].items())
        print(f"{c['name']:26}{gap:>14}{max(c['check'].values()):14.2f}   {bent}")
    keys = sum(len(t) for c in clips for t, _ in [*c["tracks"].values(), *c["moved"].values()])
    print(f"{len(clips)} clips, {keys} keys, {(OUT / 'arms.glb').stat().st_size / 1e6:.1f} MB")


if __name__ == "__main__":
    main()
