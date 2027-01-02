#!/usr/bin/env python3
"""Draws the arms and a weapon at a moment of a clip, as the player sees them or from a side, without the game.

    python3 authoring/tools/arms/view.py <picture> <clip>@<seconds>[:side] ... [--arms GLB]

Sides: eye (the default), left, right, top, palm_r, back_r, palm_l, back_l. It is for judging shapes, grips and paint. The
game's light and lens effects are not in it."""

from __future__ import annotations

import argparse
import io
import json
from pathlib import Path

import numba
import numpy as np
from PIL import Image, ImageDraw
from scipy.spatial.transform import Rotation as R, Slerp

import arms_glb

ROOT = Path(__file__).resolve().parents[3]
HELD = ROOT / "content/atelier/held"
WIDE, HIGH = 960, 540
LENS = 1 / np.tan(np.radians(55.1) / 2)
KIND = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
FAMILY = {"carbine": "carbine", "flintrifle": "flint-rifle", "revolver": "pistol", "flintpistol": "flint-pistol", "sabre": "sword", "pickaxe": "pickaxe", "sledge": "sledgehammer"}

CREAM = (1.0, 0.93, 0.78)


@numba.njit(cache=True)
def fill(image, depth, points, normals, uvs, texture, light):
    """Nearest-texel triangles, `points` in pixels with 1/depth, lit from above the left shoulder."""
    high, wide = depth.shape
    th, tw = texture.shape[:2]
    for n in range(len(points)):
        (ax, ay, az), (bx, by, bz), (cx, cy, cz) = points[n]
        area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax)
        if area == 0 or min(az, bz, cz) <= 0:
            continue
        for y in range(max(0, int(min(ay, by, cy))), min(high - 1, int(max(ay, by, cy)) + 1) + 1):
            for x in range(max(0, int(min(ax, bx, cx))), min(wide - 1, int(max(ax, bx, cx)) + 1) + 1):
                u = ((bx - x) * (cy - y) - (by - y) * (cx - x)) / area
                v = ((cx - x) * (ay - y) - (cy - y) * (ax - x)) / area
                w = 1 - u - v
                if u < 0 or v < 0 or w < 0:
                    continue
                z = u * az + v * bz + w * cz
                if z <= depth[y, x]:
                    continue
                depth[y, x] = z
                u, v, w = u * az / z, v * bz / z, w * cz / z
                nx = u * normals[n, 0, 0] + v * normals[n, 1, 0] + w * normals[n, 2, 0]
                ny = u * normals[n, 0, 1] + v * normals[n, 1, 1] + w * normals[n, 2, 1]
                nz = u * normals[n, 0, 2] + v * normals[n, 1, 2] + w * normals[n, 2, 2]
                size = max(1e-9, (nx * nx + ny * ny + nz * nz) ** 0.5)
                key = (nx * light[0] + ny * light[1] + nz * light[2]) / size
                # As held.wgsl lights them: whole steps, multiplied below the paint and drawn to cream above it.
                steps = np.round(-1.62 + 1.34 * ny / size + 3.42 * max(0.0, key) + 0.68 * min(0.0, key))
                tx = int(np.floor((u * uvs[n, 0, 0] + v * uvs[n, 1, 0] + w * uvs[n, 2, 0]) * tw)) % tw
                ty = int(np.floor((u * uvs[n, 0, 1] + v * uvs[n, 1, 1] + w * uvs[n, 2, 1]) * th)) % th
                for k in range(3):
                    shown = texture[ty, tx, k] ** (1 / 2.2)
                    shown = shown * 1.24**steps if steps < 0 else shown + (CREAM[k] - shown) * (1 - 0.82**steps)
                    image[y, x, k] = shown**2.2


class Model:
    """A skinned or plain GLB: its triangles by material, its joints and its clips."""

    def __init__(self, path: Path):
        g, data = arms_glb.read_glb(path)
        self.g, self.data = g, bytes(data)
        self.nodes, self.names = g["nodes"], [n.get("name", "") for n in g["nodes"]]
        self.parent = {c: i for i, n in enumerate(g["nodes"]) for c in n.get("children", [])}
        self.parts = []
        for i, node in enumerate(g["nodes"]):
            for p in g["meshes"][node["mesh"]]["primitives"] if "mesh" in node else []:
                a = p["attributes"]
                points = self.array(a["POSITION"]).astype(float)
                part = {"at": points, "normal": self.array(a["NORMAL"]).astype(float), "uv": self.array(a["TEXCOORD_0"]).astype(float) if "TEXCOORD_0" in a else np.zeros((len(points), 2)),
                        "faces": self.array(p["indices"])[:, 0].astype(int).reshape(-1, 3), "node": i, "paint": self.paint(g["materials"][p["material"]]) if "material" in p else np.full((1, 1, 3), 0.3)}
                if "skin" in node:
                    skin = g["skins"][node["skin"]]
                    part |= {"joints": np.array(skin["joints"])[self.array(a["JOINTS_0"]).astype(int)], "weights": self.array(a["WEIGHTS_0"]).astype(float)}
                    binds = np.tile(np.eye(4), (len(g["nodes"]), 1, 1))
                    binds[skin["joints"]] = self.array(skin["inverseBindMatrices"]).astype(float).reshape(-1, 4, 4).transpose(0, 2, 1)
                    part["binds"] = binds
                self.parts.append(part)
        self.clips = {}
        for a in g.get("animations", []):
            self.clips[a["name"]] = {(c["target"]["node"], c["target"]["path"]): (self.array(a["samplers"][c["sampler"]]["input"])[:, 0].astype(float), self.array(a["samplers"][c["sampler"]]["output"]).astype(float)) for c in a["channels"]}

    def array(self, i: int) -> np.ndarray:
        a = self.g["accessors"][i]
        view, kind, width = self.g["bufferViews"][a["bufferView"]], KIND[a["componentType"]], arms_glb.WIDTH[a["type"]]
        size = np.dtype(kind).itemsize
        stride = view.get("byteStride", 0) or width * size
        raw = np.frombuffer(self.data, kind, (stride * (a["count"] - 1)) // size + width, view.get("byteOffset", 0) + a.get("byteOffset", 0))
        out = np.lib.stride_tricks.as_strided(raw, (a["count"], width), (stride, size)).copy()
        return out / np.iinfo(kind).max if a.get("normalized") else out

    def paint(self, material: dict) -> np.ndarray:
        """The material's picture in linear light, or its one colour."""
        pbr = material.get("pbrMetallicRoughness", {})
        factor = np.array(pbr.get("baseColorFactor", [1, 1, 1, 1])[:3])
        if "baseColorTexture" not in pbr:
            return np.tile(factor, (1, 1, 1)).astype(float)
        view = self.g["bufferViews"][self.g["images"][self.g["textures"][pbr["baseColorTexture"]["index"]]["source"]]["bufferView"]]
        start = view.get("byteOffset", 0)
        picture = np.asarray(Image.open(io.BytesIO(self.data[start:start + view["byteLength"]])).convert("RGB"), float) / 255
        return picture ** 2.2 * factor

    def length(self, clip: str) -> float:
        return max(t[-1] for t, _ in self.clips[clip].values())

    def world(self, clip: str | None = None, times=0.0, moved: dict[str, np.ndarray] | None = None) -> dict[str, np.ndarray]:
        """Every node's place at one moment, or at each of several. `moved` gives some nodes' own turn over their rest."""
        ts, tracks, found = np.atleast_1d(np.asarray(times, float)), self.clips[clip] if clip else {}, {}

        def local(i):
            n, m = self.nodes[i], np.tile(np.eye(4), (len(ts), 1, 1))
            m[:, :3, 3] = n.get("translation", [0, 0, 0])
            m[:, :3, :3] = R.from_quat(n.get("rotation", [0, 0, 0, 1])).as_matrix()
            if (i, "translation") in tracks:
                t, v = tracks[i, "translation"]
                m[:, :3, 3] = np.stack([np.interp(ts, t, v[:, c]) for c in range(3)], 1)
            if (i, "rotation") in tracks:
                t, v = tracks[i, "rotation"]
                t, once = np.unique(t, return_index=True)
                v = v[once]
                m[:, :3, :3] = R.from_quat(v[0]).as_matrix() if len(t) == 1 else Slerp(t, R.from_quat(v))(np.clip(ts, t[0], t[-1])).as_matrix()
            m[:, :3, :3] *= np.array(n.get("scale", [1, 1, 1]))
            return m @ moved[self.names[i]] if moved and self.names[i] in moved else m

        def place(i):
            if i not in found:
                found[i] = place(self.parent[i]) @ local(i) if i in self.parent else local(i)
            return found[i]

        out = {self.names[i]: place(i) for i in range(len(self.nodes))}
        return out if np.ndim(times) else {k: v[0] for k, v in out.items()}

    def drawn(self, world: dict[str, np.ndarray]):
        """Each part's corners, normals, picture places and paint, in the model's space."""
        places = np.array([world[n] for n in self.names])
        for p in self.parts:
            if "joints" in p:
                m = np.einsum("vk,vkij->vij", p["weights"], (places @ p["binds"])[p["joints"]])
            else:
                m = np.repeat(places[p["node"]][None], len(p["at"]), 0)
            at, normal = np.einsum("vij,vj->vi", m[:, :3, :3], p["at"]) + m[:, :3, 3], np.einsum("vij,vj->vi", m[:, :3, :3], p["normal"])
            f = p["faces"]
            yield at[f], normal[f], p["uv"][f], p["paint"]


def looking(towards, up, at, far) -> np.ndarray:
    """A camera (right, up, back; then its place) that looks along `towards` at `at` from `far` metres."""
    z = -np.asarray(towards, float) / np.linalg.norm(towards)
    x = np.cross(up, z)
    x /= np.linalg.norm(x)
    m = np.eye(4)
    m[:3, :3] = np.column_stack([x, np.cross(z, x), z])
    m[:3, 3] = np.asarray(at) + z * far
    return m


def camera(side: str, pose: dict[str, np.ndarray]) -> np.ndarray:
    ahead, up = np.array([0, 0, 1.0]), np.array([0, 1.0, 0])
    if side == "eye":
        return looking(ahead, up, [0, 0, 0], 0)
    if "_" in side:
        k = side[-1]
        at = lambda n: pose[f"{n}_{k}"][:3, 3]  # noqa: E731
        along, across = at("middle_01") - at("hand"), at("index_01") - at("pinky_01")
        back = np.cross(along, across) * (1 if k == "r" else -1)
        return looking(back if side.startswith("palm") else -back, across, at("middle_01"), 0.34)
    near = (pose["middle_01_r"][:3, 3] + pose["weapon_r"][:3, 3]) / 2
    return looking({"left": [-1, 0, 0.0], "right": [1, 0, 0.0], "top": [0, -1, 0.0]}[side], ahead if side == "top" else up, near, 0.75)


def draw(models: list[tuple], eye: np.ndarray, size=(WIDE, HIGH)) -> Image.Image:
    """`models` are (Model, its nodes' places, where the whole of it goes)."""
    wide, high = size
    image, depth = np.full((high, wide, 3), 0.42), np.zeros((high, wide))
    back = np.linalg.inv(eye)
    light = np.array([0.67, 0.80, 0.28]) / np.linalg.norm([0.67, 0.80, 0.28])
    for model, world, where in models:
        for at, normal, uv, paint in model.drawn(world):
            m = back @ where
            seen = at @ m[:3, :3].T + m[:3, 3]
            deep = -seen[..., 2]
            whole = (deep > 0.02).all(1)
            deep = deep[whole]
            points = np.stack([wide / 2 + seen[whole, :, 0] / deep * LENS * high / 2, high / 2 - seen[whole, :, 1] / deep * LENS * high / 2, 1 / deep], -1)
            fill(image, depth, points, normal[whole] @ where[:3, :3].T, uv[whole], paint.astype(float), light)
    return Image.fromarray((np.clip(image, 0, 1) ** (1 / 2.2) * 255).astype(np.uint8))


def seat(weapon: str) -> np.ndarray:
    """Where a weapon lies on the rig's weapon joint."""
    kept = json.loads((HELD / "arms.json").read_text())["weapons"][weapon]
    m = np.eye(4)
    m[:3, :3], m[:3, 3] = R.from_quat(kept["turn"]).as_matrix(), kept["at"]
    return m


def sheet(shots: list[tuple[str, Image.Image]], across=3) -> Image.Image:
    wide, high = shots[0][1].size
    out = Image.new("RGB", (wide * min(across, len(shots)), high * -(-len(shots) // across)))
    for i, (said, image) in enumerate(shots):
        ImageDraw.Draw(image).text((8, 6), said, fill=(255, 255, 255))
        out.paste(image, (i % across * wide, i // across * high))
    return out


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("picture", type=Path)
    ap.add_argument("shots", nargs="+", metavar="CLIP@SECONDS[:SIDE]")
    ap.add_argument("--arms", type=Path, default=HELD / "arms.glb")
    got = ap.parse_args()
    arms, weapons, shots = Model(got.arms), {}, []
    for shot in got.shots:
        clip, _, rest = shot.partition("@")
        time, _, side = rest.partition(":")
        pose = arms.world(clip, float(time or 0))
        models = [(arms, pose, np.eye(4))]
        if weapon := FAMILY.get(clip.partition("_")[0]):
            model = weapons.setdefault(weapon, Model(HELD / f"{weapon}.glb"))
            models.append((model, model.world(), pose["weapon_r"] @ seat(weapon)))
        shots.append((shot, draw(models, camera(side or "eye", pose))))
    sheet(shots).save(got.picture)


if __name__ == "__main__":
    main()
