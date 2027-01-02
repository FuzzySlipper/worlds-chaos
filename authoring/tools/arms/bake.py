#!/usr/bin/env python3
"""The first-person arms and their clips, as the recipe and the keys ask for them.

    bake.py bake                       Bakes every clip into content/atelier/held/arms.glb.
    bake.py bake --check               Fails when the shipped files were baked from other keys or models.
    bake.py arms                       Builds the arms again from authoring/specs/arms/arms.json, then bakes.
    bake.py save CLIP --spec JSON      Takes an edited clip (the Studio tab's Save), then bakes.
    bake.py ease [CLIP ...]            Turns the forearms where a wrist stays bent further than a person would keep it.
    bake.py wrists                     Says which wrists still do.

authoring/motion/arms holds each clip's keys as they are now, and its source folder the clips in full with the keys that
stood for them then. A bake moves a clip by what changed between the two, so untouched keys play it exactly. Never edit the
source folder.

`<clip>` places the weapon, or the right hand where it holds none. `<clip>.left` places the left hand where it acts alone.
The game's code times every action, so a clip keeps its length, and its marked keys their moments."""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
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
HELD = ROOT / "content/atelier/held"
ARMS = HELD / "arms.glb"
RECIPE = ROOT / "authoring/specs/arms/arms.json"
LOOK = "field-coat"
CAMERA = {"fovDeg": 55.1, "nearM": 0.02, "aspect": 16 / 9, "eyeAnchorM": [0, 0, 0], "fpsOffset": [0, 0, 0]}
# The bake plays any bend its keys ask for. Studio's wrist check says which of them hurt.
WRIST = {"flexion": 180, "extension": 180, "radial": 90, "ulnar": 90}
# Moments the code sets. A key that stands in one carries its name.
CUES = ("contact", "link", "fire", "release", "feed", "rammed", "capped", "eject", "seat", "catch", "gather")
STANDS_M, STANDS_DEG = 0.003, 0.5
FADES_DEG = 60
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


def unbroken(spec: dict) -> dict:
    """The same poses with angles that run on past 180 degrees. Studio blends the numbers, so from 171 to -179 it would turn the
    hand all the way round."""
    spec = json.loads(json.dumps(spec))
    for before, key in zip(keys_of(spec), keys_of(spec)[1:]):
        for angles in ("pos", "aim"):
            if isinstance(key.get(angles), list) and isinstance(before.get(angles), list):
                key[angles][0] -= 360 * round((key[angles][0] - before[angles][0]) / 360)
    return spec


def moved(pack: Path, names: list[str], now: dict, was: dict, out: Path, ease: dict[str, dict] | None = None) -> list[dict]:
    """Bakes the clips `names` of `pack` with their keys as they are in `now`. Answers what Studio says of each."""
    jobs = [{"clip": n.removesuffix(".left"), "sourceSpec": unbroken(was[n]), "spec": unbroken(now[n]), "weaponRig": str(KEYS / f"rigs/{now[n]['weapon']}.weapon-rig.json"), "camera": CAMERA, "wrist": WRIST, **({"ease": ease[n]} if ease else {})} for n in names]
    wanted = out.with_suffix(".jobs.json")
    wanted.write_text(json.dumps(jobs))
    done = subprocess.run([studio(), "motion", "rekey", "--clips-glb", pack, "--jobs", wanted, "--out", out, "--json"], capture_output=True, text=True)
    if done.returncode:
        raise SystemExit(done.stderr.strip() or done.stdout.strip())
    return json.loads(done.stdout)["clips"]


def text(spec: dict) -> str:
    """Indented, with each key on a line of its own."""
    def flat(match: re.Match) -> str:
        return json.dumps(json.loads(match.group(0)), separators=(", ", ": "))

    return re.sub(r"\{\s+\"(?:t|time)\": [^{}]*\}", flat, json.dumps(spec, indent=2, ensure_ascii=False)) + "\n"


def baked(now: dict[str, dict], arms: Path = ARMS) -> tuple[dict, bytearray]:
    """The arms playing what the keys `now` ask for."""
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
    g, data = arms_glb.put_clips(arms_glb.read_glb(arms), packs, order)
    g["asset"].setdefault("extras", {})["keys"] = made_from(now, was)
    return g, data


def sheets() -> dict[Path, bytes]:
    """The pictures inside each model, as files of their own: the game's shader takes them from there."""
    out = {}
    for path in sorted(HELD.glob("*.glb")):
        g, data = arms_glb.read_glb(path)
        for image, suffix in zip(g.get("images", []), ("", "-orm")):
            view = g["bufferViews"][image["bufferView"]]
            start = view.get("byteOffset", 0)
            out[path.with_name(f"{path.stem}{suffix}.png")] = bytes(data[start:start + view["byteLength"]])
    return out


def about(g: dict) -> str:
    """What the game reads beside the models: where each weapon lies on the weapon joint, and how long each clip is."""
    rigs = [json.loads(p.read_text()) for p in sorted((KEYS / "rigs").glob("*.json"))]
    lengths = {a["name"]: round(max(g["accessors"][s["input"]]["max"][0] for s in a["samplers"]), 5) for a in g["animations"]}
    return json.dumps({"weapons": {r["id"]: {"at": r["socket"]["position"], "turn": r["socket"]["quaternion"]} for r in rigs if r["handBone"] == "weapon_r"},
                       "clips": {name: {"length": length} for name, length in lengths.items()}}, indent=2) + "\n"


def ship(arms: tuple[dict, bytearray]) -> None:
    arms_glb.write_glb(ARMS, *arms)
    (HELD / "arms.json").write_text(about(arms[0]))
    for path, picture in sheets().items():
        path.write_bytes(picture)
    print(f"{ARMS.relative_to(ROOT)}: {len(arms[0]['animations'])} clips, {ARMS.stat().st_size / 1e6:.1f} MB")


def wrists(clips: list[str] | None = None) -> None:
    """Says which wrists stay bent further than a person would keep them. It warns, it does not stop a bake."""
    only = ["--clips", ",".join(sorted({c.removesuffix(".left") for c in clips}))] if clips else []
    said = subprocess.run([studio(), "motion", "wrist-check", ARMS, "--fov", str(CAMERA["fovDeg"]), *only], capture_output=True, text=True)
    print(said.stdout.strip() if said.returncode == 0 else f"wrists not checked: {(said.stderr.strip().splitlines() or ['no answer'])[0]}")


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
    return {**key, "pos": [*angles(at), round(float(np.linalg.norm(at)), 4)], "aim": angles(turn[:, 0]), "edgeDir": [round(float(c), 4) for c in turn[:, 1]], **arms_as(key, turn, was, now)}


def arms_as(key: dict, turn, was: dict, now: dict, share: float = 1.0) -> dict:
    """The forearms of `key`, turned as its still pose's were from `was` to `now`, both as seen from the hand. `turn` is how
    the weapon is turned now. Without it an elbow would whip between the still pose and the keys next to it."""
    import numpy as np
    from scipy.spatial.transform import Rotation as R

    (_, a), (_, b), (_, before) = stance(was), stance(now), stance(key)
    out = {}
    for arm in ("forearm", "offForearm"):
        if arm in key:
            way = before.T @ np.array(key[arm], float)
            if arm in was and arm in now:
                old, new = (t.T @ (np.array(k[arm], float) / np.linalg.norm(k[arm])) for t, k in ((a, was), (b, now)))
                axis, angle = np.cross(old, new), np.arccos(np.clip(old @ new, -1, 1))
                if angle > 1e-3:
                    way = R.from_rotvec(axis / np.linalg.norm(axis) * angle * share).apply(way)
            out[arm] = [round(float(c), 3) for c in turn @ way]
    return out


def near(key: dict, pose: dict) -> float:
    """1 where a key has the weapon turned as `pose` has it, down to 0 at `FADES_DEG` from it."""
    import numpy as np

    off = np.degrees(np.arccos(np.clip((np.trace(stance(pose)[1].T @ stance(key)[1]) - 1) / 2, -1, 1)))
    return max(0.0, 1 - float(off) / FADES_DEG)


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
                else:
                    keys[i] = {**key, **arms_as(key, stance(key)[1], a, b, near(key, a))}
            if keys != keys_of(before):
                went += [name, *follow(name, before, now)]
    return went


# ---- Wrists -----------------------------------------------------------------------------------------


def eased(now: dict[str, dict], only: list[str]) -> None:
    """Turns the forearms of `now`, in place, until no wrist stays strained, as far as an elbow can go. Still poses go
    first, and the clips that start and end on them keep those keys."""
    was = specs(SOURCE)
    source = arms_glb.read_glb(CLIPS)
    order = [a["name"] for a in source[0]["animations"]]
    todo = [n for n in now if not only or n in only]
    with tempfile.TemporaryDirectory() as td:
        before, after = Path(td) / "before.glb", Path(td) / "after.glb"
        for left in (False, True):
            # The left hand's own keys go on top of where the weapon took it.
            pack = source
            if left and (lead := [n for n in now if not n.endswith(".left") and asks(now[n]) != asks(was[n])]):
                moved(CLIPS, lead, now, was, after)
                pack = arms_glb.read_glb(after)
            arms_glb.write_glb(before, *arms_glb.put_clips(source, [source, pack], order))
            waiting = [n for n in todo if n.endswith(".left") == left]
            while waiting:
                ready = [n for n in waiting if now[n].get("hold", {}).get("clip") not in waiting]
                how = {}
                for n in ready:
                    hold = now[n].get("hold")
                    keep = [i for i, k in enumerate(keys_of(now[n])) if hold and stands(k, keys_of(now[hold["clip"]])[0])]
                    main = now[n]["layers"][0]["weaponIk"]
                    how[n] = {"keep": keep, "sides": [main] if left or f"{n}.left" in now else ["R", "L"]}
                old = {n: json.loads(json.dumps(now[n])) for n in ready}
                for n, said in zip(ready, moved(before, ready, now, was, after, how)):
                    for key, went in zip(keys_of(now[n]), keys_of(said["easedSpec"])):
                        key |= {arm: went[arm] for arm in ("forearm", "offForearm") if arm in key and went[arm] != key[arm]}
                    follow(n, old[n], now)
                waiting = [n for n in waiting if n not in ready]


# ---- Commands ---------------------------------------------------------------------------------------


def bake() -> None:
    ship(baked(specs()))
    wrists()


def check() -> None:
    g, _ = arms_glb.read_glb(ARMS)
    stale = [p for p, picture in sheets().items() if not p.exists() or p.read_bytes() != picture]
    if g["asset"].get("extras", {}).get("keys") != made_from(specs(), specs(SOURCE)):
        stale.append(ARMS)
    if (HELD / "arms.json").read_text() != about(g):
        stale.append(HELD / "arms.json")
    if stale:
        raise SystemExit(f"{', '.join(str(p.relative_to(ROOT)) for p in stale)}: out of date, run authoring/tools/arms/bake.py bake")
    print("the shipped arms and weapons are what their keys and models ask for")


def rebuild() -> None:
    """The arms from their recipe. The clips are made for this skeleton, so a recipe that changes the body needs new ones."""
    with tempfile.TemporaryDirectory() as td:
        done = subprocess.run([studio(), "motion", "arms", RECIPE, "--set", LOOK, "--out-dir", td], capture_output=True, text=True)
        if done.returncode:
            raise SystemExit(done.stderr.strip() or done.stdout.strip())
        built = Path(td) / f"{LOOK}.glb"
        at = lambda path: {n["name"]: n.get("translation") for n in arms_glb.read_glb(path)[0]["nodes"] if n.get("name", "").endswith(("_l", "_r"))}  # noqa: E731
        new, old = at(built), at(CLIPS)
        if moved_joints := [n for n in old if max(abs(a - b) for a, b in zip(new.get(n, [9, 9, 9]), old[n])) > 1e-4]:
            raise SystemExit(f"The recipe's body has another skeleton than the clips ({', '.join(moved_joints[:4])} …): the clips would not hold the weapons.")
        ship(baked(specs(), built))


def save(clip: str, edited: str) -> None:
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
        (KEYS / f"{name}.motion.json").write_text(text(now[name]))
    ship(arms)
    wrists([clip, *went])
    if went:
        print(f"Took along, as they belong to this pose: {', '.join(went)}")


def ease(only: list[str]) -> None:
    was, now = specs(), specs()
    if lost := set(only) - set(now):
        raise SystemExit(f"No keys for {', '.join(sorted(lost))}")
    eased(now, only)
    arms = baked(now)
    changed = [n for n in now if asks(now[n]) != asks(was[n])]
    for name in changed:
        (KEYS / f"{name}.motion.json").write_text(text(now[name]))
    ship(arms)
    print(f"Turned forearms in {len(changed)} clips")
    wrists(only or None)


def main(args: list[str] | None = None) -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    does = ap.add_subparsers(dest="does", required=True)
    does.add_parser("bake").add_argument("--check", action="store_true")
    does.add_parser("arms")
    one = does.add_parser("save")
    one.add_argument("clip")
    one.add_argument("--spec", required=True, help="the edited spec as JSON, or - to read it")
    does.add_parser("wrists")
    does.add_parser("ease").add_argument("clips", nargs="*", metavar="CLIP")
    got = ap.parse_args(args)
    if got.does == "save":
        save(got.clip, sys.stdin.read() if got.spec == "-" else got.spec)
    elif got.does == "ease":
        ease(got.clips)
    elif got.does == "arms":
        rebuild()
    elif got.does == "wrists":
        wrists()
    else:
        check() if got.check else bake()


if __name__ == "__main__":
    main()
