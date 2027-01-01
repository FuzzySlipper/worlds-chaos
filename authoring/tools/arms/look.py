#!/usr/bin/env python3
"""Draws recorded motion above the same moments of its clips, as the player sees them.

    python3 authoring/tools/arms/look.py <takes folder> <picture> <clip>@<seconds> ...

It is flat shading in the paint's own colours, for judging shapes, not finish."""

from __future__ import annotations

import json
import sys
from pathlib import Path

import numba
import numpy as np
from PIL import Image, ImageDraw
from scipy.spatial.transform import Rotation as R, Slerp

import arms_glb
import clips
from rig import FLIP, Skeleton

ATELIER = clips.ROOT / "content/atelier"
WIDE, HIGH = 560, 315
LENS = 1 / np.tan(np.radians(55.1) / 2)


@numba.njit(cache=True)
def fill(image, depth, points, colours):
    high, wide = depth.shape
    for n in range(len(points)):
        (ax, ay, az), (bx, by, bz), (cx, cy, cz) = points[n]
        area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax)
        if area == 0:
            continue
        for y in range(max(0, int(min(ay, by, cy))), min(high - 1, int(max(ay, by, cy)) + 1) + 1):
            for x in range(max(0, int(min(ax, bx, cx))), min(wide - 1, int(max(ax, bx, cx)) + 1) + 1):
                u = ((bx - x) * (cy - y) - (by - y) * (cx - x)) / area
                v = ((cx - x) * (ay - y) - (cy - y) * (ax - x)) / area
                w = 1 - u - v
                if u < 0 or v < 0 or w < 0:
                    continue
                z = u * az + v * bz + w * cz
                if z > depth[y, x]:
                    depth[y, x] = z
                    image[y, x] = colours[n]


class Model:
    def __init__(self, path: Path):
        g, data = arms_glb.read_glb(path)

        def array(i):
            a, kind = g["accessors"][i], {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
            view, t = g["bufferViews"][a["bufferView"]], kind[g["accessors"][i]["componentType"]]
            width, size = arms_glb.WIDTH[a["type"]], np.dtype(t).itemsize
            stride = view.get("byteStride", 0) or width * size
            raw = np.frombuffer(data, t, (stride * (a["count"] - 1)) // size + width, view.get("byteOffset", 0) + a.get("byteOffset", 0))
            return np.lib.stride_tricks.as_strided(raw, (a["count"], width), (stride, size)).copy()

        parts, base = [[] for _ in range(5)], 0
        for p in g["meshes"][0]["primitives"]:
            a = p["attributes"]
            for k, n in enumerate(("POSITION", "COLOR_0", "JOINTS_0", "WEIGHTS_0")):
                parts[k].append(array(a[n])[:, :3] if n == "COLOR_0" else array(a[n]))
            parts[4].append(array(p["indices"])[:, 0].astype(int).reshape(-1, 3) + base)
            base += len(parts[0][-1])
        self.points, self.colours, self.joints, self.weights, self.faces = (np.concatenate(p) for p in parts)
        skin = g["skins"][0]
        self.names = [g["nodes"][i]["name"] for i in skin["joints"]]
        self.binds = array(skin["inverseBindMatrices"]).astype(float).reshape(-1, 4, 4).transpose(0, 2, 1)
        self.clips = {a["name"]: {(g["nodes"][c["target"]["node"]]["name"], c["target"]["path"]): (array(a["samplers"][c["sampler"]]["input"])[:, 0], array(a["samplers"][c["sampler"]]["output"]).astype(float))
                                  for c in a["channels"]} for a in g.get("animations", [])}
        self.nodes = {n["name"]: n for n in g["nodes"]}
        self.parents = {g["nodes"][c]["name"]: n["name"] for n in g["nodes"] for c in n.get("children", [])}

    def skinned(self, pose: np.ndarray) -> np.ndarray:
        m = pose @ self.binds
        v = np.concatenate([self.points, np.ones((len(self.points), 1))], 1)
        return np.einsum("vk,vkij,vj->vi", self.weights, m[self.joints][:, :, :3], v)

    def clip(self, name: str, t: float) -> dict[str, np.ndarray]:
        out = {}
        for n in Skeleton().joints if not hasattr(self, "order") else self.order:
            node, tracks, m = self.nodes[n], self.clips[name], np.eye(4)
            q = tracks.get((n, "rotation"))
            m[:3, :3] = Slerp(q[0], R.from_quat(q[1]))(np.clip(t, q[0][0], q[0][-1])).as_matrix() if q else R.from_quat(node["rotation"]).as_matrix()
            p = tracks.get((n, "translation"))
            m[:3, 3] = [np.interp(t, p[0], p[1][:, k]) for k in range(3)] if p else node["translation"]
            out[n] = out[self.parents[n]] @ m if n in self.parents and self.parents[n] in out else m
        return out


def draw(parts: list[tuple[np.ndarray, Model]], wide=WIDE, high=HIGH) -> Image.Image:
    scale = 2
    image = np.full((high * scale, wide * scale, 3), 0.42, np.float64)
    image[:] = np.linspace(0.55, 0.36, high * scale)[:, None, None] * np.array([0.95, 1, 1.05])
    depth = np.zeros((high * scale, wide * scale))
    for v, model in parts:
        tri = v[model.faces]
        tri = tri[(tri[..., 2] < -0.02).all(1)]
        faces = model.faces[(v[model.faces][..., 2] < -0.02).all(1)]
        n = np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0])
        n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-12
        n *= -np.sign((n * tri.mean(1)).sum(1, keepdims=True))
        light = 0.45 + 0.75 * np.clip(n @ np.array([-0.35, 0.8, 0.48]), 0, 1)
        colour = np.clip(model.colours[faces].mean(1) * light[:, None], 0, 1) ** (1 / 2.2)
        z = -tri[..., 2]
        s = np.stack([(tri[..., 0] / z * LENS * high / wide * 0.5 + 0.5) * wide * scale, (0.5 - tri[..., 1] / z * LENS * 0.5) * high * scale, 1 / z], -1)
        fill(image, depth, s, colour)
    out = Image.fromarray((np.clip(image, 0, 1) * 255).astype(np.uint8))
    return out.resize((wide, high), Image.LANCZOS)


class Scene:
    def __init__(self, folder: Path):
        self.takes = clips.Takes(folder)
        self.by = {t["name"]: t for t in self.takes.index["takes"]}
        self.models: dict[str, Model] = {}
        self.arms = Model(ATELIER / "arms/arms.glb")
        self.arms.order = Skeleton().joints
        self.about = json.loads((ATELIER / "arms/arms.json").read_text())
        self.read = {}

    def model(self, name: str) -> Model:
        if name not in self.models:
            self.models[name] = Model(ATELIER / f"{name}.glb")
        return self.models[name]

    def take(self, name: str):
        if name not in self.read:
            self.read[name] = self.takes.read(self.by[name])
        return self.read[name]

    def was(self, name: str, t: float, bare=False):
        parts = []
        for n in (name, {"revolver_reload": "revolver_reload_left"}.get(name, "fists_offguard")) if name in ("revolver_reload", "revolver_guard", "flintpistol_guard") else (name,):
            times, place, turn, scale, names = self.take(n)
            i = int(np.argmin(abs(times - t)))
            pose = np.zeros((len(names), 4, 4))
            pose[:, :3, :3] = turn[i, 1:] * scale[i][:, None, None]
            pose[:, :3, 3], pose[:, 3, 3] = place[i, 1:], 1
            path = self.by[n]["model"]
            if bare and not (ATELIER / "bare" / f"{path}.glb").exists():
                continue
            model = self.model(("bare/" if bare else "") + path)
            parts.append((model.skinned(pose), model))
        return parts

    def now(self, name: str, t: float):
        world = self.arms.clip(name, t)
        flip = np.eye(4)
        flip[:3, :3] = FLIP
        parts = [(self.arms.skinned(np.array([flip @ world[n] for n in self.arms.names])), self.arms)]
        # The weapon's own moving parts are still the recording's, seated on the clip's weapon joint.
        seat = self.about["weapons"].get(self.by[name]["model"])
        for v, model in self.was(name, t, bare=True):
            if seat:
                times, place, turn, *_ = self.take(name)
                i = int(np.argmin(abs(times - t)))
                m = np.eye(4)
                m[:3, :3], m[:3, 3] = R.from_quat(seat["turn"]).as_matrix(), seat["at"]
                m = flip @ world["weapon_r"] @ m
                v = (v - place[i, 0]) @ turn[i, 0] @ m[:3, :3].T + m[:3, 3]
            parts.append((v, model))
        return parts


def main() -> None:
    scene = Scene(Path(sys.argv[1]))
    asked = [a.split("@") for a in sys.argv[3:]]
    rows = []
    for name, t in asked:
        pair = [draw(scene.was(name, float(t))), draw(scene.now(name, float(t)))]
        ImageDraw.Draw(pair[0]).text((6, 4), f"{name} {float(t):.2f} s", fill=(20, 20, 20))
        rows.append(pair)
    across = min(4, len(rows))
    down = -(-len(rows) // across)
    sheet = Image.new("RGB", (across * WIDE, down * HIGH * 2))
    for i, pair in enumerate(rows):
        for k in range(2):
            sheet.paste(pair[k], (i % across * WIDE, (i // across * 2 + k) * HIGH))
    sheet.save(sys.argv[2])


if __name__ == "__main__":
    main()
