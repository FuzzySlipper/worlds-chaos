"""Reads and writes the first-person arms GLB: one skinned model and the clips it plays."""

from __future__ import annotations

import json
import struct
from pathlib import Path

try:
    import numpy as np
except ImportError:  # `fps_clips.py bake --check` runs on machines without it.
    np = None

WIDTH = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}
BYTES = {5120: 1, 5121: 1, 5122: 2, 5123: 2, 5125: 4, 5126: 4}


def read_glb(path: Path) -> tuple[dict, bytearray]:
    raw = Path(path).read_bytes()
    size = struct.unpack("<I", raw[12:16])[0]
    start = 28 + size
    return json.loads(raw[20:20 + size]), bytearray(raw[start:start + struct.unpack("<I", raw[20 + size:24 + size])[0]])


def write_glb(path: Path, g: dict, data: bytearray) -> None:
    data = data + bytes(-len(data) % 4)
    g["buffers"][0]["byteLength"] = len(data)
    text = json.dumps(g, separators=(",", ":")).encode()
    text += b" " * (-len(text) % 4)
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    partial = path.with_name(path.name + ".partial")
    partial.write_bytes(b"glTF" + struct.pack("<II", 2, 28 + len(text) + len(data)) + struct.pack("<I", len(text)) + b"JSON" + text
                        + struct.pack("<I", len(data)) + b"BIN\0" + data)
    partial.replace(path)


def floats(g: dict, data: bytes, index: int) -> np.ndarray:
    acc = g["accessors"][index]
    start = g["bufferViews"][acc["bufferView"]].get("byteOffset", 0) + acc.get("byteOffset", 0)
    width = WIDTH[acc["type"]]
    return np.frombuffer(data, np.float32, acc["count"] * width, start).reshape(-1, width)


def without_clips(g: dict, data: bytes) -> tuple[dict, bytearray]:
    """The model alone: what its mesh, skin and pictures use, in a fresh buffer."""
    accessors = sorted({i for m in g.get("meshes", []) for p in m["primitives"] for i in [*p["attributes"].values(), *([p["indices"]] if "indices" in p else [])]}
                       | {s["inverseBindMatrices"] for s in g.get("skins", []) if "inverseBindMatrices" in s})
    views = sorted({g["accessors"][i]["bufferView"] for i in accessors} | {i["bufferView"] for i in g.get("images", []) if "bufferView" in i})
    out, kept = json.loads(json.dumps({k: v for k, v in g.items() if k != "animations"})), bytearray()
    out["bufferViews"] = []
    for i in views:
        view = dict(g["bufferViews"][i])
        start = view.get("byteOffset", 0)
        kept += bytes(-len(kept) % 4)
        view["byteOffset"] = len(kept)
        kept += data[start:start + view["byteLength"]]
        out["bufferViews"].append(view)
    at_view, at = {v: i for i, v in enumerate(views)}, {a: i for i, a in enumerate(accessors)}
    out["accessors"] = [{**g["accessors"][i], "bufferView": at_view[g["accessors"][i]["bufferView"]]} for i in accessors]
    for mesh in out.get("meshes", []):
        for p in mesh["primitives"]:
            p["attributes"] = {k: at[v] for k, v in p["attributes"].items()}
            if "indices" in p:
                p["indices"] = at[p["indices"]]
    for skin in out.get("skins", []):
        if "inverseBindMatrices" in skin:
            skin["inverseBindMatrices"] = at[skin["inverseBindMatrices"]]
    for image in out.get("images", []):
        if "bufferView" in image:
            image["bufferView"] = at_view[image["bufferView"]]
    return out, kept


def put_clips(model: tuple[dict, bytes], packs: list[tuple[dict, bytes]], order: list[str] | None = None) -> tuple[dict, bytearray]:
    """`model` playing the packs' clips and no others, joints matched by name. A later pack's clip replaces an earlier one's.

    Equal tracks are stored once: most joints of most clips stand still, and a weapon's copy shares its family's legs."""
    g, data = without_clips(*model)
    node = {n["name"]: i for i, n in enumerate(g["nodes"]) if "name" in n}
    found = {a["name"]: (a, *pack) for pack in packs for a in pack[0].get("animations", [])}
    data += bytes(-len(data) % 4)
    view, start, stored = len(g["bufferViews"]), len(data), {}
    block = bytearray()

    def store(values: np.ndarray, kind: str, timed: bool) -> int:
        raw = values.astype(np.float32).tobytes()
        if (kind, timed, raw) not in stored:
            acc = {"bufferView": view, "byteOffset": len(block), "componentType": 5126, "count": len(values), "type": kind}
            if timed:
                acc |= {"min": [float(values.min())], "max": [float(values.max())]}
            block.extend(raw)
            g["accessors"].append(acc)
            stored[kind, timed, raw] = len(g["accessors"]) - 1
        return stored[kind, timed, raw]

    g["animations"] = []
    for name in order or list(found):
        clip, from_g, from_data = found[name]
        samplers, channels = [], []
        for channel in clip["channels"]:
            target, s = channel["target"], clip["samplers"][channel["sampler"]]
            joint = from_g["nodes"][target["node"]].get("name")
            if joint not in node:
                raise ValueError(f"{name} moves {joint}, which the arms do not have")
            times, values = (floats(from_g, from_data, s[k]) for k in ("input", "output"))
            samplers.append({"input": store(times, "SCALAR", True), "output": store(values, from_g["accessors"][s["output"]]["type"], False)})
            channels.append({"sampler": len(samplers) - 1, "target": {"node": node[joint], "path": target["path"]}})
        g["animations"].append({"name": name, "samplers": samplers, "channels": channels})
    g["bufferViews"].append({"buffer": 0, "byteOffset": start, "byteLength": len(block)})
    return g, data + block
