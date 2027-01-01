#!/usr/bin/env python3
"""The first-person clips as their keys ask for them.

    bake.py bake                       Bakes every clip into content/atelier/arms/arms.glb.
    bake.py bake --check               Fails when the shipped arms were baked from other keys.
    bake.py save CLIP --spec JSON      Takes an edited clip (the Studio tab's Save), then bakes.

authoring/motion/arms holds each clip's keys as they are now, and its source folder the recorded clips with the keys traced
from them. A bake moves a recorded clip by what changed between the two, so untouched keys play the recording exactly.
Never edit the source folder: clips.py writes it.

`<clip>` places the weapon, or the right hand where it holds none. `<clip>.left` places the left hand where it acts alone.
The game's code times every action, so a clip keeps its length, and its marked keys their moments."""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

import arms_glb

ROOT = Path(__file__).resolve().parents[3]
KEYS = ROOT / "authoring/motion/arms"
SOURCE = KEYS / "source"
CLIPS = SOURCE / "arms.clips.glb"
ARMS = ROOT / "content/atelier/arms/arms.glb"
CAMERA = {"fovDeg": 55.1, "nearM": 0.02, "aspect": 16 / 9, "eyeAnchorM": [0, 0, 0], "fpsOffset": [0, 0, 0]}
# How far the gloves' wrists go in the recorded clips, some of them further than a real one.
WRIST = {"flexion": 95, "extension": 95, "radial": 60, "ulnar": 60}
# Moments the code sets. A key that stands in one carries its name.
CUES = ("contact", "link", "fire", "release", "feed", "rammed", "capped", "eject", "seat", "catch", "gather")
STANDS_M, STANDS_DEG = 0.003, 0.5
POSE = ("pos", "aim", "edgeDir", "forearm", "offForearm")


def studio() -> str:
    for path in (os.environ.get("STUDIO"), ROOT.parent / "asset-studio/bin/studio", shutil.which("studio"), Path.home() / "dev/asset-studio/bin/studio"):
        if path and os.access(path, os.X_OK):
            return str(path)
    raise SystemExit("No studio command: build asset-studio beside this repository, or set STUDIO to it.")


def specs(folder: Path = KEYS) -> dict[str, dict]:
    return {p.name.removesuffix(".motion.json"): json.loads(p.read_text()) for p in sorted(folder.glob("*.motion.json"))}


def keys_of(spec: dict) -> list[dict]:
    return spec["layers"][0]["keys"]


def asks(spec: dict) -> str:
    return json.dumps([spec["duration"], spec["layers"]], sort_keys=True)


def made_from(now: dict[str, dict], was: dict[str, dict]) -> str:
    """A name for everything the clips come from."""
    parts = [CLIPS.read_bytes(), *(p.read_bytes() for p in sorted((KEYS / "rigs").glob("*.json"))), *(f"{n} {asks(s)}".encode() for d in (now, was) for n, s in sorted(d.items()))]
    return hashlib.sha256(b"\n".join(parts)).hexdigest()[:16]


def moved(pack: Path, names: list[str], now: dict, was: dict, out: Path) -> None:
    jobs = [{"clip": n.removesuffix(".left"), "sourceSpec": was[n], "spec": now[n], "weaponRig": str(KEYS / f"rigs/{now[n]['weapon']}.weapon-rig.json"), "camera": CAMERA, "wrist": WRIST} for n in names]
    wanted = out.with_suffix(".jobs.json")
    wanted.write_text(json.dumps(jobs))
    done = subprocess.run([studio(), "motion", "rekey", "--clips-glb", pack, "--jobs", wanted, "--out", out], capture_output=True, text=True)
    if done.returncode:
        raise SystemExit(done.stderr.strip() or done.stdout.strip())
    print(done.stdout.rstrip().rpartition("\n")[0])


def baked(now: dict[str, dict]) -> tuple[dict, bytearray]:
    """The gloves playing what the keys `now` ask for."""
    was = specs(SOURCE)
    if lost := set(now) ^ set(was):
        raise SystemExit(f"These clips have keys in only one of {KEYS.name}/ and {SOURCE.name}/: {', '.join(sorted(lost))}")
    source = arms_glb.read_glb(CLIPS)
    order, packs = [a["name"] for a in source[0]["animations"]], [source]
    changed = [n for n in now if asks(now[n]) != asks(was[n])]
    with tempfile.TemporaryDirectory() as td:
        # The left hand's own changes go on top of where the weapon took it.
        for side, names in (("lead", [n for n in changed if not n.endswith(".left")]), ("left", [n for n in changed if n.endswith(".left")])):
            if names:
                before, after = Path(td) / f"before-{side}.glb", Path(td) / f"{side}.glb"
                arms_glb.write_glb(before, *arms_glb.put_clips(source, packs, order))
                moved(before, names, now, was, after)
                packs.append(arms_glb.read_glb(after))
    g, data = arms_glb.put_clips(arms_glb.read_glb(ARMS), packs, order)
    g["asset"].setdefault("extras", {})["keys"] = made_from(now, was)
    return g, data


def ship(arms: tuple[dict, bytearray]) -> None:
    arms_glb.write_glb(ARMS, *arms)
    print(f"{ARMS.relative_to(ROOT)}: {len(arms[0]['animations'])} clips, {ARMS.stat().st_size / 1e6:.1f} MB")


# ---- Still poses ------------------------------------------------------------------------------------


def stance(key: dict):
    """Where a key has the grip, and how the weapon is turned: its length, its edge and across both. Right, up and ahead."""
    import numpy as np

    way = lambda yaw, pitch: np.array([np.sin(yaw) * np.cos(pitch), np.sin(pitch), np.cos(yaw) * np.cos(pitch)])  # noqa: E731
    aim = way(*np.radians(key["aim"][:2]))
    edge = np.array(key["edgeDir"], float)
    edge -= aim * (edge @ aim)
    edge /= np.linalg.norm(edge)
    return way(*np.radians(key["pos"][:2])) * key["pos"][2], np.column_stack([aim, edge, np.cross(aim, edge)])


def stands(key: dict, hold: dict) -> bool:
    import numpy as np

    (a, turn_a), (b, turn_b) = stance(key), stance(hold)
    return bool(np.linalg.norm(a - b) <= STANDS_M and np.degrees(np.arccos(np.clip((np.trace(turn_a.T @ turn_b) - 1) / 2, -1, 1))) <= STANDS_DEG)


def carried(key: dict, was: dict, now: dict) -> dict:
    """`key` moved as its still pose moved from `was` to `now`."""
    import numpy as np

    def angles(v):
        v = v / np.linalg.norm(v)
        return [round(float(np.degrees(np.arctan2(v[0], v[2]))), 2), round(float(np.degrees(np.arcsin(np.clip(v[1], -1, 1)))), 2)]

    (from_at, from_turn), (to_at, to_turn), (at, turn) = stance(was), stance(now), stance(key)
    move = to_turn @ from_turn.T
    at, turn = move @ (at - from_at) + to_at, move @ turn
    out = {**key, "pos": [*angles(at), round(float(np.linalg.norm(at)), 4)], "aim": angles(turn[:, 0]), "edgeDir": [round(float(c), 4) for c in turn[:, 1]]}
    for arm in ("forearm", "offForearm"):
        if arm in key:
            out[arm] = [round(float(c), 3) for c in move @ np.array(key[arm], float)]
    return out


def follow(hold: str, was: dict, now: dict[str, dict]) -> list[str]:
    """Takes the clips that belong to a still pose along with it, in place. Names those it moved."""
    a, b = keys_of(was)[0], keys_of(now[hold])[0]
    if all(a.get(k) == b.get(k) for k in POSE):
        return []
    went = []
    for name, spec in now.items():
        if (belongs := spec.get("hold")) and belongs["clip"] == hold:
            keys, before = keys_of(spec), json.loads(json.dumps(spec))
            for i, key in enumerate(keys):
                if stands(key, a):
                    keys[i] = {**key, **{k: b[k] for k in POSE if k in key and k in b}}
                elif belongs["keys"] == "all":
                    keys[i] = carried(key, a, b)
            if keys != keys_of(before):
                went += [name, *follow(name, before, now)]
    return went


# ---- Commands ---------------------------------------------------------------------------------------


def bake() -> None:
    ship(baked(specs()))


def check() -> None:
    if arms_glb.read_glb(ARMS)[0]["asset"].get("extras", {}).get("keys") != made_from(specs(), specs(SOURCE)):
        raise SystemExit(f"{ARMS.relative_to(ROOT)} was not baked from these keys: run authoring/tools/arms/bake.py bake")
    print("the shipped arms play what their keys ask for")


def save(clip: str, edited: str) -> None:
    import trace

    now = specs()
    if clip not in now:
        raise SystemExit(f"{clip} has no keys")
    was, spec = now[clip], json.loads(edited)
    if spec.get("name") != clip or not keys_of(spec):
        raise SystemExit(f"That is not {clip} with its keys")
    if abs(spec["duration"] - was["duration"]) > 1e-4:
        raise SystemExit(f"The game's code times {clip}: it stays {was['duration']} s long. Move keys within it instead.")
    for key in keys_of(was):
        for cue in (c for c in CUES if key.get(c)):
            if not any(k.get(cue) and abs(k["t"] - key["t"]) < 0.001 for k in keys_of(spec)):
                raise SystemExit(f"The game's code sets the \"{cue}\" moment of {clip}: its key stays at {key['t']} s. Change its pose, or the keys around it.")
    now[clip] = {**was, "layers": spec["layers"]}
    went = follow(clip, was, now)
    # Nothing is written unless everything bakes.
    arms = baked(now)
    for name in [clip, *went]:
        (KEYS / f"{name}.motion.json").write_text(trace.text(now[name]))
    ship(arms)
    if went:
        print(f"Took along, as they belong to this pose: {', '.join(went)}")


def main(args: list[str] | None = None) -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    does = ap.add_subparsers(dest="does", required=True)
    does.add_parser("bake").add_argument("--check", action="store_true")
    one = does.add_parser("save")
    one.add_argument("clip")
    one.add_argument("--spec", required=True, help="the edited spec as JSON, or - to read it")
    got = ap.parse_args(args)
    if got.does == "save":
        save(got.clip, sys.stdin.read() if got.spec == "-" else got.spec)
    else:
        check() if got.check else bake()


if __name__ == "__main__":
    main()
