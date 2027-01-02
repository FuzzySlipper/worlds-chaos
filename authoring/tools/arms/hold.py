#!/usr/bin/env python3
"""Fits the open glove round a gun's stock, where the glove built into the gun reaches further than a hand can.

    python3 authoring/tools/arms/hold.py

Writes holds.json for clips.py. The built-in glove's thumb is half as long again as the open one's, so a plain fit of the
digits' lines (rig.fit_grip) lifts the whole hand to get it over the stock and pushes the wrist into the wood. This fit
knows where the wood is, keeps the wrist low enough to leave the sights clear, and lets the thumb fall short instead.

Some of the built-in gloves also hold on with a wrist no arm could follow. TURNED turns those hands round what they hold,
with their fingertips where they were."""

from __future__ import annotations

import json
from concurrent.futures import ProcessPoolExecutor

import numba
import numpy as np
from scipy.interpolate import RegularGridInterpolator
from scipy.optimize import least_squares
from scipy.spatial import cKDTree
from scipy.spatial.transform import Rotation as R

from clips import HOLDS, ROOT
from look import Model
from rig import DIGITS, NEUTRAL, Skeleton, along, finger_miss, fit_turned, grips, metres, sampled, thumb_miss, unit  # noqa: F401

ATELIER = ROOT / "content/atelier"
# The stock round the right hand, in the gun's own space, and the way its sleeve runs from the wrist.
LOW, HIGH, STEP = (-0.10, -0.16, -0.06), (0.14, 0.10, 0.22), 0.004
SLEEVE = unit(np.array([0.72, -0.1, 0.68]))
WRIST_BELOW = -0.045
# Aiming and on guard the built-in thumb lies beside the stock, off the sights: it turns this far about the gun's own length.
ASIDE, THUMB_JOINT = R.from_euler("z", -95.1, degrees=True), np.array([0, -0.0254, 0.074])
# Degrees that bring the back of the hand towards the forearm's line. Further than this the fingers leave the weapon.
TURNED = {("carbine", "left"): 20, ("flint-rifle", "left"): 20, ("sword", "right"): 30, ("pickaxe", "left"): 25, ("sledgehammer", "left"): 25}
BEND_LOW, BEND_HIGH = np.radians([-25, -20, -5, -5]), np.radians([105, 20, 115, 80])
THUMB = np.radians([80, 80, 80, 25, 75, 75])


@numba.njit(parallel=True, fastmath=True, cache=True)
def winding(points, tri):
    """How often the surface goes round each point: about 1 inside, about 0 outside."""
    out = np.zeros(len(points))
    for i in numba.prange(len(points)):
        total = 0.0
        for k in range(len(tri)):
            ax, ay, az = tri[k, 0, 0] - points[i, 0], tri[k, 0, 1] - points[i, 1], tri[k, 0, 2] - points[i, 2]
            bx, by, bz = tri[k, 1, 0] - points[i, 0], tri[k, 1, 1] - points[i, 1], tri[k, 1, 2] - points[i, 2]
            cx, cy, cz = tri[k, 2, 0] - points[i, 0], tri[k, 2, 1] - points[i, 1], tri[k, 2, 2] - points[i, 2]
            la, lb, lc = np.sqrt(ax * ax + ay * ay + az * az), np.sqrt(bx * bx + by * by + bz * bz), np.sqrt(cx * cx + cy * cy + cz * cz)
            det = ax * (by * cz - bz * cy) - ay * (bx * cz - bz * cx) + az * (bx * cy - by * cx)
            total += 2 * np.arctan2(det, la * lb * lc + (ax * bx + ay * by + az * bz) * lc + (bx * cx + by * cy + bz * cz) * la + (cx * ax + cy * ay + cz * az) * lb)
        out[i] = total / (4 * np.pi)
    return out


def depth_of(name: str) -> RegularGridInterpolator:
    """Metres from the gun's surface, less than nothing inside it."""
    model = Model(ATELIER / f"bare/{name}.glb")
    tri = model.points[model.faces].astype(float)
    axes = [np.arange(a, b + STEP, STEP) for a, b in zip(LOW, HIGH)]
    grid = np.stack(np.meshgrid(*axes, indexing="ij"), -1).reshape(-1, 3)
    near = tri[((tri.max(1) > np.array(LOW) - 0.05) & (tri.min(1) < np.array(HIGH) + 0.05)).all(1)]
    rng = np.random.default_rng(0)
    area = np.linalg.norm(np.cross(near[:, 1] - near[:, 0], near[:, 2] - near[:, 0]), axis=1)
    pick, u = rng.choice(len(near), 200_000, p=area / area.sum()), rng.random((200_000, 2))
    u = np.where(u.sum(1, keepdims=True) > 1, 1 - u, u)
    surface = near[pick, 0] + (near[pick, 1] - near[pick, 0]) * u[:, :1] + (near[pick, 2] - near[pick, 0]) * u[:, 1:]
    away = cKDTree(surface).query(grid)[0]
    # Nothing in a stock lies deeper than this.
    close = away < 0.035
    away[close] *= np.where(np.abs(winding(grid[close], tri)) > 0.5, -1, 1)
    return RegularGridInterpolator(axes, away.reshape([len(a) for a in axes]), bounds_error=False, fill_value=0.05)


class Skin:
    """The right glove's leather, which follows its digits' bends."""

    def __init__(self, glove):
        self.glove = glove
        m = Model(ATELIER / "casting.glb")
        names = np.array(m.names)
        main = names[m.joints[np.arange(len(m.points)), m.weights.argmax(1)]]
        order = ["Right palm", *[f"Right {k} {i}" for i in range(4) for k in ("finger", "middle", "tip")], "Right thumb", "Right thumb tip"]
        at = {n: i for i, n in enumerate(order)}
        rows = np.flatnonzero(np.isin(main, order))
        self.points, self.weights = m.points[rows].astype(float), np.zeros((len(rows), len(order)))
        for k in range(m.joints.shape[1]):
            np.add.at(self.weights, (np.arange(len(rows)), [at.get(names[j], 0) for j in m.joints[rows, k]]), m.weights[rows, k])

    def posed(self, bends: np.ndarray, rows=slice(None)) -> np.ndarray:
        g, turns = self.glove, [(np.eye(3), np.zeros(3))]
        for i in range(4):
            r, p = g.finger(i, bends[4 * i:4 * i + 4])
            turns += [(r[k], p[k] - r[k] @ g.fingers[i][k]) for k in range(3)]
        r, p = g.thumb_at(bends[16:])
        turns += [(r[k], p[k] - r[k] @ g.thumb[k]) for k in (0, 2)]
        moved = np.einsum("jab,vb->vja", np.stack([t[0] for t in turns]), self.points[rows]) + np.stack([t[1] for t in turns])
        return np.einsum("vj,vja->va", self.weights[rows], moved)


class Fit:
    def __init__(self, name: str):
        self.glove = Skeleton().gloves["right"]
        hand = next(h for h in grips(name)["hands"] if h["side"] == "right")
        self.lines, self.wrist = [metres(d["path"]) for d in [*hand["fingers"], hand["thumb"]]], metres(hand["wrist"])
        self.depth, self.skin = depth_of(name), Skin(self.glove)
        self.rows = np.random.default_rng(1).choice(len(self.skin.points), 1500, replace=False)
        knuckles = np.array([line[1] for line in self.lines[:4]])
        ahead = unit(knuckles[1:3].mean(0) - self.wrist)
        out = unit(np.cross(ahead, unit(knuckles[0] - knuckles[3])))
        self.first = R.from_matrix(np.stack([out, np.cross(-ahead, out), -ahead], -1))
        self.low = np.concatenate([[-2.5] * 3, [-12] * 3, *[BEND_LOW] * 4, -THUMB])
        self.high = np.concatenate([[2.5] * 3, [12] * 3, *[BEND_HIGH] * 4, THUMB])

    def split(self, x):
        return (R.from_rotvec(x[:3]) * self.first).as_matrix(), self.wrist + x[3:6] / 100, x[6:]

    def gaps(self, x) -> list[np.ndarray]:
        """From the knuckle to the tip of each digit, how far each point is from where the built-in glove has it."""
        turn, at, bends = self.split(x)
        out = []
        for i, line in enumerate(self.lines):
            points, back = sampled((self.glove.finger(i, bends[4 * i:4 * i + 4]) if i < 4 else self.glove.thumb_at(bends[16:]))[1])
            out.append(points - along((line - at) @ turn, back))
        return out

    def bent(self, x) -> np.ndarray:
        """Degrees of the wrist towards the back of the hand and towards the thumb."""
        v = self.split(x)[0].T @ -SLEEVE
        return np.degrees([np.arctan2(v[0], -v[2]), np.arcsin(v[1])])

    def deepest(self, x) -> float:
        turn, at, bends = self.split(x)
        return float(-self.depth(self.skin.posed(bends) @ turn.T + at).min() * 1000)

    def miss(self, x):
        turn, at, bends = self.split(x)
        # The tips count, the knuckles do not: the built-in digits start inside the palm.
        tips = np.concatenate([(g * np.linspace(0, 1, 10)[:, None] ** 1.5).ravel() * 1000 for g in self.gaps(x)])
        inside = np.maximum(0, -self.depth(self.skin.posed(bends, self.rows) @ turn.T + at) * 1000 - 1) * 0.9
        back, side = np.abs(self.bent(x))
        easy = [(bends[4 * i:4 * i + 4] - NEUTRAL) * [0.3, 4, 0.3, 0.3] for i in range(4)]
        # A hand closes its joints together, and its fingers side by side.
        root, spread, middle, tip = bends[:16].reshape(4, 4).T
        fist = [(tip - 0.55 * middle) * 25, (middle - 0.9 * root - 0.25) * 15, np.diff(spread) * 40, np.diff(root) * 7.5, np.diff(middle) * 15]
        return np.concatenate([tips, inside, *easy, *fist, bends[16:] * [2, 2, 3, 3, 2, 2], x[3:6] * 0.5, x[:3],
                               [2 * max(0, back - 15), 2 * max(0, side - 10), max(0, (at[1] - WRIST_BELOW) * 800)]])

    def solve(self, seed: int):
        rng = np.random.default_rng(seed)
        loose = 1 if seed else 0
        x0 = np.concatenate([rng.normal(0, 0.4, 3) * loose, rng.normal(0, 2, 3) * loose + [1, 0, 1.5], *[NEUTRAL] * 4, np.zeros(6)])
        best = least_squares(self.miss, np.clip(x0, self.low + 1e-3, self.high - 1e-3), bounds=(self.low, self.high), max_nfev=60)
        return best.cost, best.x

    def aside(self, x) -> np.ndarray:
        """The same hold with the thumb laid beside the stock."""
        turn, at, bends = self.split(x)
        line = ((self.lines[4] - THUMB_JOINT) @ ASIDE.as_matrix().T + THUMB_JOINT - at) @ turn
        rows = np.flatnonzero(self.skin.weights[:, -2:].sum(1) > 0.5)[::4]

        def miss(thumb):
            inside = self.depth(self.skin.posed(np.concatenate([bends[:16], thumb]), rows) @ turn.T + at)
            return np.concatenate([thumb_miss(self.glove, thumb, line), np.maximum(0, -inside * 1000 - 1) * 0.9])

        tries = [least_squares(miss, start, bounds=(-THUMB, THUMB)) for start in (np.zeros(6), np.clip(bends[16:], -THUMB + 1e-3, THUMB - 1e-3))]
        return min(tries, key=lambda t: t.cost).x


def main() -> None:
    holds = {}
    # Both long guns are built on one stock, with one hand.
    fit = Fit("carbine")
    with ProcessPoolExecutor(8) as pool:
        x = min(pool.map(fit.solve, range(8)), key=lambda r: r[0])[1]
    (turn, at, bends), aside = fit.split(x), fit.aside(x)
    tips = [float(np.linalg.norm(g[-3:], axis=1).mean() * 1000) for g in fit.gaps(x)]
    back, side = fit.bent(x)
    print("from the built-in tips: " + ", ".join(f"{d} {t:.1f}" for d, t in zip((*DIGITS, "thumb"), tips)) + f" mm; {fit.deepest(x):.1f} mm into the wood at most; wrist bent {back:.0f}, {side:.0f} degrees")
    for gun in ("carbine", "flint-rifle"):
        holds[gun] = {"right": {"turn": R.from_matrix(turn).as_quat().round(7).tolist(), "at": at.round(6).tolist(), "bends": bends.round(5).tolist(), "aside": aside.round(5).tolist()}}
    for (model, side), degrees in TURNED.items():
        turn, at, bends, off = fit_turned(Skeleton().gloves[side], next(h for h in grips(model)["hands"] if h["side"] == side), degrees)
        holds.setdefault(model, {})[side] = {"turn": R.from_matrix(turn).as_quat().round(7).tolist(), "at": at.round(6).tolist(), "bends": bends.round(5).tolist()}
        print(f"{model}, {side} hand turned {degrees} degrees: fingertips {off:.1f} mm off at most")
    HOLDS.write_text(json.dumps(holds, indent=2) + "\n")


if __name__ == "__main__":
    main()
