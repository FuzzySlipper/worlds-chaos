"""Publish the approved Studio builds as named morphs on the fitted cuts.

The face, scalp and eyes stay on the original neck seam. As in Wandering,
sample one smooth displacement field for all overlapping layers of a cut.
"""
import argparse
import json
import os
import shutil
import struct
import subprocess
import tempfile
from pathlib import Path

import numpy as np
from scipy.ndimage import gaussian_filter, map_coordinates
from scipy.spatial import cKDTree

ROOT = Path(__file__).resolve().parents[3]
VILLAGE = ROOT / "content/atelier/village"
FRAMES = {"m": "m_med_nrw", "f": "f_med_nrw"}
MARKER = "orchardBodyTargets"


def load(path):
    return json.loads(path.read_text())


class Model:
    def __init__(self, path):
        self.path = path
        raw = path.read_bytes()
        size = struct.unpack_from("<I", raw, 12)[0]
        self.doc = json.loads(raw[20:20 + size])
        self.data = bytearray(raw[28 + size:])
        self.views = self.doc["bufferViews"]
        self.access = self.doc["accessors"]

    def positions(self, part):
        item = self.access[part["attributes"]["POSITION"]]
        view = self.views[item["bufferView"]]
        offset = view.get("byteOffset", 0) + item.get("byteOffset", 0)
        # Our fitted cuts interleave skin weights, normals and UVs. The
        # Body Library reference uses tightly packed XYZ instead.
        return np.ndarray((item["count"], 3), "<f4", self.data, offset,
                          strides=(view.get("byteStride", 12), 4)).copy()

    def extent(self):
        return [len(self.data), len(self.views), len(self.access)]

    def fit(self, dest, fields, names, hair=False, braids=False):
        meshes = self.doc["meshes"]
        # The milliner's first target presses the crown under a stiff band.
        # Keep it independent of the lower locks that follow the bodice.
        seat = hair and all(mesh.get("extras", {}).get("targetNames", [])[:1] == ["hat-seat"]
                            for mesh in meshes)
        folded = all(mesh.get("extras", {}).get("targetNames", [])[:1] == ["fold-parasol"]
                     for mesh in meshes)
        keep = 1 if seat or folded else 0
        marker = self.doc.setdefault("extras", {}).get(MARKER)
        if marker:
            # Never truncate data appended by a different mesh edit.
            if marker["end"] != self.extent():
                raise ValueError(f"New data follows the body targets in {self.path}. Repack the neutral cut.")
            size, views, access = marker["start"]
            del self.data[size:]
            del self.views[views:]
            del self.access[access:]
        elif any(len(p.get("targets", [])) != keep for mesh in meshes for p in mesh["primitives"]):
            # A head or an unrelated expression target must survive an accidental fit.
            raise ValueError(f"Already has authored shape keys: {self.path}")

        start = self.extent()
        names = ["hat-seat", *names] if seat else names
        if folded:
            names = ["fold-parasol", *names]
        if braids:
            names = [*names, "jacket"]
        for mesh in meshes:
            mesh.setdefault("extras", {})["targetNames"] = names
            mesh["weights"] = [0] * len(names)
        for part in (p for mesh in meshes for p in mesh["primitives"]):
            part["targets"] = part.get("targets", [])[:keep]
            dial = part.get("extras", {}).get("rigidDial")
            held = part.get("extras", {}).get("held")
            for movement in fields.sample(self.positions(part), hair, braids):
                if held:
                    # The grip follows the hand joint. A body morph must
                    # never bend the shaft or move it out of the fingers.
                    movement[held["start"]:held["start"] + held["count"]] = 0
                if dial:
                    # The hand turns about Z in bind space. Move the entire
                    # instrument together along its axis, clear of the coat.
                    plate = movement[dial["start"]:dial["start"] + dial["count"]]
                    plate[:] = (0, 0, plate[:, 2].max())
                self.views.append(dict(buffer=0, byteOffset=len(self.data), byteLength=movement.nbytes,
                                       target=34962))
                self.data.extend(movement.tobytes())
                self.access.append(dict(bufferView=len(self.views) - 1, componentType=5126,
                                        count=len(movement), type="VEC3",
                                        min=movement.min(0).tolist(), max=movement.max(0).tolist()))
                part["targets"].append({"POSITION": len(self.access) - 1})
        self.doc["extras"][MARKER] = dict(start=start, end=self.extent())
        self.doc["buffers"][0]["byteLength"] = len(self.data)
        text = json.dumps(self.doc, separators=(",", ":")).encode()
        text += b" " * (-len(text) % 4)
        header = struct.pack("<4sIII4s", b"glTF", 2, 28 + len(text) + len(self.data), len(text), b"JSON")
        dest.write_bytes(header + text + struct.pack("<I4s", len(self.data), b"BIN\x00") + self.data)


class Fields:
    step = .015

    def __init__(self, reference, bodies, height):
        self.height = height
        self.origin = reference.min(0) - [.04, .01, .20]
        span = reference.max(0) + [.04, .01, .10] - self.origin
        shape = np.ceil(span / self.step).astype(int) + 1
        grid = np.indices(shape).reshape(3, -1).T * self.step + self.origin
        distance, neighbours = cKDTree(reference).query(grid, k=12, workers=3)
        weights = 1 / (distance ** 2 + .009 ** 2)
        weights /= weights.sum(axis=1, keepdims=True)
        x, y, z = grid.T
        neck = np.clip((y / height - .74) / .04, 0, 1) * np.clip((.145 - abs(x)) / .05, 0, 1)
        reach = np.clip((.26 - distance[:, 0]) / .18, 0, 1)
        # Leave the approved sole contact alone. Spread changes in arm
        # girth through the sleeves, and taper the displaced cuff into the hand.
        influence = (1 - neck) * reach * np.clip((y - .10) / .12, 0, 1)
        waist = int((.62 * height - self.origin[1]) / self.step)
        hang = np.clip((y / height - .355) / .115, 0, 1) * np.clip((z - .045) / .09, 0, 1)
        self.maps = []
        for body in bodies:
            movement = np.einsum("ij,ijk->ki", weights, (body - reference)[neighbours])
            field = (movement * influence).reshape(3, *shape).astype("<f4")
            field = gaussian_filter(field, (0, 1, 1, 1))
            # Let a loose smock hang from the belly without projecting the
            # chest down the whole front of a waistcoat.
            front = field[2, :, :waist]
            drape = np.maximum.accumulate(front[:, ::-1], axis=1)[:, ::-1]
            front += (drape - front) * hang.reshape(shape)[:, :waist]
            self.maps.append(field)

    def sample(self, vertices, hair, braids):
        points = (vertices - self.origin).T / self.step
        for field in self.maps:
            values = [map_coordinates(axis, points, order=1, mode="nearest") for axis in field]
            if hair:
                # Let long locks ride over the fitted bodice. Carry the
                # displacement at chest height down the free ends so they
                # cannot pass through the cloth as it curves in at the waist.
                x, y, z = vertices.T
                front = np.clip((z - .036) / .044, 0, 1)
                length = np.clip((.88 - y / self.height) / .113, 0, 1)
                drape = np.stack((x, np.maximum(y, .692 * self.height),
                                  np.clip(z, .105, .148)), axis=0)
                lift = map_coordinates(field[2], (drape - self.origin[:, None]) / self.step, order=1, mode="nearest")
                values[2] += front * (np.maximum(0, lift - values[2]) + .012)
                values = [v * length for v in values]
            yield np.stack(values, axis=1).round(4)
        if braids:
            # Paired braids come forward over the high stand and settle
            # on the padded breast. Keep the parting and the nape fixed.
            lift = np.zeros_like(vertices)
            _, y, z = vertices.T
            t = np.clip((1.394 - y) / .165, 0, 1)
            front = np.clip((z + .017) / .045, 0, 1)
            # Carry the plait over the shoulder before letting it fall
            # down the breast. A straight offset leaves a break at the turn.
            turn = np.clip(1 - ((y - 1.303) / .090) ** 2, 0, 1) ** 2
            lift[:, 1] = .023 * turn * front
            lift[:, 2] = (.038 * t * (2 - t) + .051 * turn) * front
            yield lift.round(4)


def publish(studio, scratch, trims=None):
    library = load(ROOT / "parahuman-bodies.json")
    roster = load(VILLAGE / "roster.json")
    refs = [key + "-original" for key in FRAMES.values()]
    project = dict(library, approved=list(dict.fromkeys(library["approved"] + refs)))
    (scratch / "parahuman-bodies.json").write_text(json.dumps(project))
    folder = scratch / "export"
    subprocess.run([studio, "parahuman", "bodies", "export", "--project",
                    scratch, "--out", folder, "--json"], check=True, stdout=subprocess.DEVNULL)
    rows = {entry["key"]: entry for entry in load(folder / "index.json")["bodies"]}

    def skin(entry):
        model = Model(folder / entry["mesh"])
        return model.positions(model.doc["meshes"][0]["primitives"][0])

    staged = scratch / "fits"
    staged.mkdir()
    # A change of body order or membership would reinterpret every
    # old garment's shape indices. In that case fit the whole library.
    if trims:
        index = VILLAGE / "bodies.json"
        old = load(index) if index.exists() else {}
        for sex, frame in FRAMES.items():
            wanted = [k for k in library["approved"] if rows[k]["frame"] == frame]
            if [b["key"] for b in old.get(sex, {}).get("builds", [])] != wanted:
                print("New body list, fitting the complete wardrobe.")
                trims = None
                break
    table = {}
    for sex, frame in FRAMES.items():
        ref = rows[frame + "-original"]
        builds = [rows[k] for k in library["approved"] if rows[k]["frame"] == frame]
        # A zero-target export would silently erase a frame's entire wardrobe.
        if not builds:
            raise ValueError(f"Keep at least one approved body on {frame} before publishing.")
        keys = [e["key"] for e in builds]
        print(frame, *keys, flush=True)
        fields = Fields(skin(ref), map(skin, builds), ref["statureM"])
        for cut, spec in roster["cuts"].items():
            if spec["frame"] == sex and (not trims or spec.get("trims") == trims):
                file = cut + ".glb"
                Model(VILLAGE / file).fit(staged / file, fields, keys)
        for head, face in roster["faces"].items():
            if not trims and face["frame"] == sex:
                for style in face["hair"]:
                    if style in ("loose", "one-braid", "two-braids"):
                        file = f"{head}-{style}.glb"
                        Model(VILLAGE / file).fit(staged / file, fields, keys, hair=True,
                                                  braids=style == "two-braids")
        table[sex] = dict(statureM=ref["statureM"], builds=[
            dict(key=e["key"], name=e["build"].split(" · ")[-1]) for e in builds])
    index = staged / "bodies.json"
    index.write_text(json.dumps(table, indent=2, ensure_ascii=False) + "\n")
    # Write only after both frames succeeded. The index goes last.
    for item in [*staged.glob("*.glb"), index]:
        path = VILLAGE / item.name
        if not path.exists() or path.read_bytes() != item.read_bytes():
            os.replace(item, path)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("studio", type=Path, nargs="?", default=os.getenv("ASSET_STUDIO_ROOT"))
    parser.add_argument("--trims", help="Refit one collection when only its clothes changed. Omit after editing bodies or hair.")
    args = parser.parse_args()
    work = ROOT / "local"
    work.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=work, prefix="cast-") as temp:
        # A Studio tool job can have a shorter PATH than the login shell.
        executable = (args.studio.resolve() / "bin/studio" if args.studio
                      else shutil.which("studio") or Path.home() / ".local/bin/studio")
        publish(executable, Path(temp), args.trims)
