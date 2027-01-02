"""Chaos's open gloves on the standard first-person rig (fp-view-68), and the fit of their fingers to a grip.

Everything here is in metres in a model's own space: -Z ahead, +Y up, +X right, as the game holds it. The rig looks the
other way, so `FLIP` turns what leaves here."""

from __future__ import annotations

import json
from pathlib import Path

import numpy as np
from scipy.optimize import least_squares
from scipy.spatial.transform import Rotation as R

HERE = Path(__file__).resolve().parent
CONTRACT = Path("/home/agent/dev/asset-studio/packages/motion/src/authoring/first-person-rig-contract.json")
FLIP = np.diag([-1.0, 1.0, -1.0])
FOREARM, UPPER = 0.236, 0.322
DIGITS = ("index", "middle", "ring", "pinky")
SIDES = {"left": -1, "right": 1}


def unit(v):
    v = np.asarray(v, float)
    return v / np.linalg.norm(v, axis=-1, keepdims=True)


def metres(p):
    """The workshop's centimetres, with its depth turned round."""
    return np.asarray(p, float)[..., :3] * [0.01, 0.01, -0.01]


def grips(name: str) -> dict:
    return json.loads((HERE / "grips" / f"{name}.json").read_text())


class Glove:
    """One open glove: where its joints are, with the wrist at the origin and the fingers straight ahead."""

    def __init__(self, side: str):
        self.side, self.sign = side, SIDES[side]
        built = grips("casting")
        hand = next(h for h in built["hands"] if h["side"] == side)
        self.fingers = [metres(d["path"])[[1, 3, 5, 6]] for d in hand["fingers"]]
        thumb = metres(hand["thumb"]["path"])
        # The leather has two thumb joints. The rig's middle one sits between them and rides with the first.
        self.thumb = np.array([thumb[1], (thumb[2] + thumb[3]) / 2, thumb[4], thumb[6]])

    # Flexion is towards the palm, which faces across the body.
    def finger(self, i: int, bend: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
        """Turns (3) and joints (4, the tip last) of a finger for [flex, spread, middle, tip] in radians, in the hand."""
        s = self.sign
        rest = self.fingers[i]
        a = R.from_euler("YX", [s * bend[0], bend[1]]).as_matrix()
        b = a @ R.from_rotvec([0, s * bend[2], 0]).as_matrix()
        c = b @ R.from_rotvec([0, s * bend[3], 0]).as_matrix()
        p1 = rest[0] + a @ (rest[1] - rest[0])
        p2 = p1 + b @ (rest[2] - rest[1])
        return np.array([a, b, c]), np.array([rest[0], p1, p2, p2 + c @ (rest[3] - rest[2])])

    def thumb_at(self, bend: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
        rest = self.thumb
        a = R.from_rotvec(bend[:3]).as_matrix()
        c = a @ R.from_rotvec(bend[3:6]).as_matrix()
        p1, p2 = rest[0] + a @ (rest[1] - rest[0]), rest[0] + a @ (rest[2] - rest[0])
        return np.array([a, a, c]), np.array([rest[0], p1, p2, p2 + c @ (rest[3] - rest[2])])


def along(path: np.ndarray, at: np.ndarray) -> np.ndarray:
    """Points on a line at distances back from its end. Past its start it carries on straight."""
    path = path[::-1]
    steps = np.linalg.norm(np.diff(path, axis=0), axis=1)
    reached = np.concatenate([[0], np.cumsum(steps)])
    out = np.stack([np.interp(at, reached, path[:, k]) for k in range(3)], -1)
    beyond = at > reached[-1]
    out[beyond] = path[-1] + unit(path[-1] - path[-2]) * (at[beyond] - reached[-1])[:, None]
    return out


def sampled(joints: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Points down a digit from its knuckle to its tip, and how far each is from the tip."""
    points = np.concatenate([np.linspace(joints[i], joints[i + 1], 3, endpoint=False) for i in range(3)] + [joints[3:]])
    back = np.concatenate([np.cumsum(np.linalg.norm(np.diff(points, axis=0), axis=1)[::-1])[::-1], [0]])
    return points, back


LOW = np.radians([-20, -14, -5, -5])
HIGH = np.radians([105, 14, 118, 85])
THUMB = np.radians([75, 75, 75, 20, 75, 75])
NEUTRAL = np.radians([35, 0, 40, 25])


def finger_miss(glove: Glove, i: int, bend: np.ndarray, line: np.ndarray) -> np.ndarray:
    points, back = sampled(glove.finger(i, bend)[1])
    # A glove built into a model starts its fingers inside the palm, so the knuckle counts for little.
    weight = np.linspace(0.25, 1, len(points))[:, None]
    return np.concatenate([((points - along(line, back)) * weight).ravel() * 1000, (bend - NEUTRAL) * [0.15, 1.2, 0.15, 0.15]])


def thumb_miss(glove: Glove, bend: np.ndarray, line: np.ndarray) -> np.ndarray:
    points, back = sampled(glove.thumb_at(bend)[1])
    weight = np.linspace(0.15, 1, len(points))[:, None]
    return np.concatenate([((points - along(line, back)) * weight).ravel() * 1000, bend * [1.0, 1.0, 1.5, 1.5, 1.0, 1.0]])


def fit_digits(glove: Glove, lines: list[np.ndarray], start: np.ndarray | None = None) -> np.ndarray:
    """The bends, [4 fingers x 4, thumb x 6], that lay the glove's digits along the lines, given in the hand."""
    start = np.concatenate([NEUTRAL] * 4 + [np.zeros(6)]) if start is None else start
    out = []
    for i in range(4):
        x0 = np.clip(start[4 * i:4 * i + 4], LOW + 1e-4, HIGH - 1e-4)
        out.append(least_squares(lambda b: finger_miss(glove, i, b, lines[i]), x0, bounds=(LOW, HIGH), max_nfev=40).x)
    x0 = np.clip(start[16:], -THUMB + 1e-4, THUMB - 1e-4)
    out.append(least_squares(lambda b: thumb_miss(glove, b, lines[4]), x0, bounds=(-THUMB, THUMB), max_nfev=40).x)
    return np.concatenate(out)


def fit_grip(glove: Glove, hand: dict) -> tuple[np.ndarray, np.ndarray, np.ndarray, float]:
    """Where the open glove's wrist goes, and its bends, to hold what a built-in glove holds. In the built-in's model space.

    Returns turn, place, bends and the middling distance between the two gloves' digits in millimetres."""
    lines = [metres(d["path"]) for d in [*hand["fingers"], hand["thumb"]]]
    wrist = metres(hand["wrist"])
    knuckles = np.array([line[1] for line in lines[:4]])
    ahead = unit(knuckles[1:3].mean(0) - wrist)
    across = unit(knuckles[0] - knuckles[3])
    out_of_back = unit(np.cross(ahead, across)) * glove.sign
    # The glove at rest points down -Z with its index uppermost and its back outward.
    frame = np.stack([out_of_back * glove.sign, np.cross(-ahead, out_of_back * glove.sign), -ahead], -1)
    first = R.from_matrix(frame)

    def split(x):
        return (R.from_rotvec(x[:3]) * first).as_matrix(), wrist + x[3:6] / 100, x[6:]

    def miss(x):
        turn, at, bends = split(x)
        local = [(line - at) @ turn for line in lines]
        parts = [finger_miss(glove, i, bends[4 * i:4 * i + 4], local[i]) for i in range(4)]
        return np.concatenate([*parts, thumb_miss(glove, bends[16:], local[4]), x[3:6] * 1.5, x[:3] * 2])

    low = np.concatenate([[-1.2] * 3, [-5] * 3, *[LOW] * 4, -THUMB])
    high = np.concatenate([[1.2] * 3, [5] * 3, *[HIGH] * 4, THUMB])
    x0 = np.concatenate([np.zeros(6), *[NEUTRAL] * 4, np.zeros(6)])
    best = least_squares(miss, x0, bounds=(low, high), max_nfev=300)
    turn, at, bends = split(best.x)
    gaps = []
    for i, line in enumerate(lines):
        joints = (glove.finger(i, bends[4 * i:4 * i + 4]) if i < 4 else glove.thumb_at(bends[16:]))[1]
        points, back = sampled(joints)
        gaps.append(np.linalg.norm(points - along((line - at) @ turn, back), axis=1)[3:])
    return turn, at, bends, float(np.median(np.concatenate(gaps)) * 1000)


def fit_turned(glove: Glove, hand: dict, degrees: float) -> tuple[np.ndarray, np.ndarray, np.ndarray, float]:
    """`fit_grip` with the hand turned round what it holds, by `degrees` out of a wrist bent back, and its fingertips where
    they were. Returns turn, place, bends and the furthest a tip is from its place in millimetres."""
    turn, at, bends, _ = fit_grip(glove, hand)
    lines = [metres(d["path"]) for d in [*hand["fingers"], hand["thumb"]]]
    across = unit(turn @ (glove.fingers[0][0] - glove.fingers[3][0])) * glove.sign
    held = np.mean([along(line, np.array([0.03, 0.06])).mean(0) for line in lines[1:4]], 0)
    by = R.from_rotvec(across * np.radians(degrees))
    turn, near = by.as_matrix() @ turn, held + by.apply(at - held)

    def miss(x):
        local = [(line - near - x[:3] / 100) @ turn for line in lines]
        return np.concatenate([*(finger_miss(glove, i, x[3 + 4 * i:7 + 4 * i], local[i]) for i in range(4)), thumb_miss(glove, x[19:], local[4]), x[:3] * 1.5])

    low, high = (np.concatenate([[b] * 3, *[f] * 4, t]) for b, f, t in ((-8, LOW, -THUMB), (8, HIGH, THUMB)))
    x = least_squares(miss, np.clip(np.concatenate([np.zeros(3), bends]), low + 1e-4, high - 1e-4), bounds=(low, high), max_nfev=200).x
    at, bends = near + x[:3] / 100, x[3:]
    tips = [(glove.finger(i, bends[4 * i:4 * i + 4]) if i < 4 else glove.thumb_at(bends[16:]))[1][-1] for i in range(5)]
    return turn, at, bends, float(max(np.linalg.norm(turn @ tip + at - line[-1]) for tip, line in zip(tips, lines)) * 1000)


# ---- The rig ----------------------------------------------------------------------------------------


class Skeleton:
    """fp-view-68 with Chaos's arm lengths and hands. Joint turns keep the contract's axes."""

    def __init__(self):
        contract = json.loads(CONTRACT.read_text())
        self.joints = [j["name"] for j in contract["joints"]]
        self.parent = [self.joints.index(j["parent"]) if j["parent"] else -1 for j in contract["joints"]]
        rest = {}
        for j in contract["joints"]:
            m = np.array(j["world"], float).reshape(4, 4)
            m = m.T if abs(m[3, :3]).sum() > 0 else m
            rest[j["name"]] = (m[:3, :3], m[:3, 3])
        self.contract = dict(rest)
        self.gloves = {s: Glove(s) for s in SIDES}
        # Arms straight ahead at rest, shoulders where the casting hands keep them.
        for side, glove in self.gloves.items():
            k = side[0]
            shoulder = np.array([glove.sign * 0.253, -0.173, -0.045])
            self._arm(rest, glove, k, shoulder)
        self.rest = rest
        # A glove joint's turn from straight ahead, carried into the joint's own axes.
        self.turned = {n: FLIP @ r for n, (r, _) in rest.items()}

    def _arm(self, rest, glove, k, shoulder):
        old = self.contract
        at = lambda n: old[f"{n}_{k}"][1]  # noqa: E731
        x = np.array([1.0, 0, 0])
        ahead, up = np.array([0, 0, -1.0]), np.array([0, 1.0, 0])

        def carry(name, was, now):
            """Turns a joint as its bone and the thumb side were turned: each frame is two directions."""
            def frame(a, b):
                a = unit(a)
                b = unit(b - a * np.dot(a, b))
                return np.stack([a, b, np.cross(a, b)], -1)
            return FLIP @ frame(*now) @ frame(*was).T @ old[name][0]

        elbow = shoulder + ahead * UPPER
        wrist = elbow + ahead * FOREARM
        put = lambda n, r, p: rest.__setitem__(f"{n}_{k}", (r, FLIP @ p))  # noqa: E731
        thumb_side = at("index_01") - at("pinky_01")
        fore = carry(f"lowerarm_{k}", (at("hand") - at("lowerarm"), thumb_side), (ahead, up))
        upper = carry(f"upperarm_{k}", (at("lowerarm") - at("upperarm"), thumb_side), (ahead, up))
        put("upperarm", upper, shoulder)
        put("lowerarm", fore, elbow)
        for n, where, turn in [("upperarm_twist_01", 0.35, upper), ("upperarm_twist_02", 0.7, upper)]:
            put(n, turn, shoulder + ahead * UPPER * where)
        put("lowerarm_twist_01", fore, elbow + ahead * FOREARM * 0.8)
        # The sleeve folds over a joint half way round the elbow. This is the forearm twist next to it.
        put("lowerarm_twist_02", fore, elbow)
        hand = carry(f"hand_{k}", (at("middle_01") - at("hand"), thumb_side), (glove.fingers[1][0], up))
        put("hand", hand, wrist)
        for i, d in enumerate(DIGITS):
            chain = glove.fingers[i]
            share = np.linalg.norm(at(f"{d}_metacarpal") - at("hand")) / np.linalg.norm(at(f"{d}_01") - at("hand"))
            put(f"{d}_metacarpal", carry(f"{d}_metacarpal_{k}", (at(f"{d}_01") - at(f"{d}_metacarpal"), thumb_side), (chain[0], up)), wrist + chain[0] * share)
            for j in range(3):
                was = at(f"{d}_0{j + 2}") - at(f"{d}_0{j + 1}") if j < 2 else at(f"{d}_03") - at(f"{d}_02")
                put(f"{d}_0{j + 1}", carry(f"{d}_0{j + 1}_{k}", (was, thumb_side), (chain[j + 1] - chain[j], up)), wrist + chain[j])
        palm = -glove.sign * x
        was_palm = np.cross(thumb_side, at("middle_01") - at("hand")) * (1 if k == "r" else -1)
        was_palm = was_palm * np.sign(np.dot(was_palm, at("thumb_03") - at("hand"))) if abs(np.dot(was_palm, at("thumb_03") - at("hand"))) > 1e-5 else was_palm
        for j in range(3):
            was = at(f"thumb_0{j + 2}") - at(f"thumb_0{j + 1}") if j < 2 else at("thumb_03") - at("thumb_02")
            put(f"thumb_0{j + 1}", carry(f"thumb_0{j + 1}_{k}", (was, was_palm), (glove.thumb[j + 1] - glove.thumb[j], palm)), wrist + glove.thumb[j])

    def glove_space(self, side: str) -> np.ndarray:
        """Where the glove's own origin (its wrist) is at rest."""
        return FLIP @ self.rest[f"hand_{side[0]}"][1]
