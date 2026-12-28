"""Chaos Buildings backend store for Asset Studio's Buildings & Towns plugin.

Every check, variant, LOD, blast simulation, and save delegates to Chaos's own C# `BuildingCheck`
CLI (`authoring/tools/buildings/BuildingCheck`) so the Studio never duplicates game rules.
"""

from __future__ import annotations

import hashlib
import json
import os
import re
import subprocess
import tempfile
import threading
from pathlib import Path

REPO = Path(__file__).resolve().parents[3]
BUILDINGS_DIR = REPO / "content" / "buildings"
CHECK_PROJECT = REPO / "authoring" / "tools" / "buildings" / "BuildingCheck"
CHECK_DLL = CHECK_PROJECT / "bin" / "Release" / "net10.0" / "BuildingCheck.dll"
GAME_SOURCES = (
    REPO / "src" / "Chaos" / "Buildings",
    REPO / "src" / "Chaos" / "Voxels",
    REPO / "src" / "Chaos" / "Land" / "ChaosLandColumns.cs",
    REPO / "src" / "Chaos" / "Land" / "ChaosStructures.cs",
    REPO / "Directory.Build.props",
)
KEY_RE = re.compile(r"^[a-z0-9][a-z0-9_-]{0,63}$")


class ApiError(Exception):
    def __init__(self, status: int, message: str, issues: list[dict] | None = None):
        super().__init__(message)
        self.status = status
        self.message = message
        self.issues = issues or []


class BuildingStore:
    def __init__(self, repo: Path = REPO):
        self.repo = repo
        self.buildings_dir = repo / "content" / "buildings"
        self.build_lock = threading.Lock()
        self.rules_write_lock = threading.Lock()

    def _newest_mtime(self, path: Path) -> float:
        if not path.exists():
            return 0.0
        if path.is_file():
            return path.stat().st_mtime
        newest = 0.0
        for child in path.rglob("*"):
            if child.is_file() and "bin" not in child.parts and "obj" not in child.parts:
                mt = child.stat().st_mtime
                if mt > newest:
                    newest = mt
        return newest

    def ensure_check_built(self) -> Path:
        dll = self.repo / CHECK_DLL.relative_to(REPO)
        with self.build_lock:
            # A change to a builder's implementation can update just Chaos.dll.
            # Comparing it to the CLI's timestamp rebuilds for every thumbnail.
            game = dll.with_name("Chaos.dll")
            if (not dll.is_file() or not game.is_file()
                    or self._newest_mtime(CHECK_PROJECT) > dll.stat().st_mtime
                    or max(self._newest_mtime(p) for p in GAME_SOURCES) > game.stat().st_mtime):
                proc = subprocess.run(
                    ["dotnet", "build", "-c", "Release", str(CHECK_PROJECT), "--nologo"],
                    cwd=self.repo,
                    capture_output=True,
                    text=True,
                    timeout=120,
                )
                if proc.returncode != 0:
                    raise ApiError(500, f"BuildingCheck build failed: {proc.stderr or proc.stdout}")
        return dll

    def run_check(self, *args: str) -> dict:
        dll = self.ensure_check_built()
        proc = subprocess.run(
            ["dotnet", str(dll), *args],
            cwd=self.repo,
            capture_output=True,
            text=True,
            timeout=60,
        )
        if proc.returncode not in (0, 1):
            raise ApiError(500, f"BuildingCheck error ({proc.returncode}): {proc.stderr.strip()}")
        if not proc.stdout.strip():
            raise ApiError(500, f"BuildingCheck returned empty output: {proc.stderr.strip()}")
        return json.loads(proc.stdout)

    def editing_status(self) -> dict:
        def git(*args: str) -> str | None:
            try:
                p = subprocess.run(["git", *args], cwd=self.repo, capture_output=True, text=True, timeout=5)
                return p.stdout.strip() if p.returncode == 0 else None
            except (OSError, subprocess.SubprocessError):
                return None

        git_dir = git("rev-parse", "--absolute-git-dir")
        common = git("rev-parse", "--path-format=absolute", "--git-common-dir")
        branch = git("rev-parse", "--abbrev-ref", "HEAD") or "unknown"
        is_worktree = bool(git_dir and common and Path(git_dir) != Path(common))
        return {
            "worktree": is_worktree,
            "branch": branch,
            "mainCheckoutGuard": not is_worktree and branch == "main",
        }

    def _building_path(self, key: str) -> Path:
        if not KEY_RE.match(key):
            raise ApiError(400, f"Invalid building id '{key}'.")
        path = (self.buildings_dir / f"{key}.json").resolve()
        if not path.is_relative_to(self.buildings_dir.resolve()):
            raise ApiError(400, "Path escapes content/buildings.")
        return path

    def list_overview(self) -> dict:
        pal_path = self.buildings_dir / "palettes.json"
        pal_data = json.loads(pal_path.read_text(encoding="utf-8")) if pal_path.is_file() else {"default": "redgate", "palettes": {}}
        check_all = self.run_check("check", str(self.buildings_dir))
        metrics_map = check_all.get("metrics", {})
        problems_by_id: dict[str, list[dict]] = {}
        for prob in check_all.get("problems", []):
            problems_by_id.setdefault(prob.get("id", ""), []).append(prob)

        items = []
        for path in sorted(self.buildings_dir.glob("*.json")):
            if path.name in ("palettes.json", "surfaces.json"):
                continue
            raw = path.read_text(encoding="utf-8")
            doc = json.loads(raw)
            bid = doc.get("id", path.stem)
            chaos = doc.get("chaos") or {}
            variants = list(((chaos.get("parametric") or {}).get("variants") or {}).keys())
            items.append({
                "id": bid,
                "name": doc.get("name", bid),
                "file": str(path.relative_to(self.repo)),
                "sha256": hashlib.sha256(raw.encode("utf-8")).hexdigest(),
                "cube": doc.get("cube", 0.125),
                "size": doc.get("size", [0, 0, 0]),
                "kind": chaos.get("kind", "structure"),
                "front": chaos.get("front", "south"),
                "palette": chaos.get("palette", pal_data.get("default", "redgate")),
                "blockMetres": chaos.get("blockMetres", 16.0),
                "doorsCount": len(chaos.get("doors") or []),
                "spotsCount": len(chaos.get("spots") or []),
                "storeysCount": len(chaos.get("storeys") or []),
                "variants": variants,
                "metrics": metrics_map.get(bid),
                "problems": problems_by_id.get(bid, []),
            })

        return {
            "buildings": items,
            "palettes": pal_data.get("palettes", {}),
            "defaultPalette": pal_data.get("default", "redgate"),
            "editing": self.editing_status(),
            "blockMetresDefault": 16.0,
        }

    def get_building(self, key: str, palette: str | None = None, variant: str | None = None, lod: str = "near") -> dict:
        path = self._building_path(key)
        if not path.is_file():
            raise ApiError(404, f"Building '{key}' not found.")
        raw = path.read_text(encoding="utf-8")
        doc = json.loads(raw)
        cmd = ["inspect", str(self.buildings_dir), key, "--boxes"]
        if palette:
            cmd += ["--palette", palette]
        if variant and variant != "base":
            cmd += ["--variant", variant]
        if lod in ("near", "mid", "far"):
            cmd += ["--lod", lod]
        inspected = self.run_check(*cmd)
        return {
            **inspected,
            "file": str(path.relative_to(self.repo)),
            "sha256": hashlib.sha256(raw.encode("utf-8")).hexdigest(),
            "chaosEditable": doc.get("chaos") or {},
            "editing": self.editing_status(),
        }

    def check_candidate(self, key: str, chaos_patch: dict) -> dict:
        path = self._building_path(key)
        if not path.is_file():
            raise ApiError(404, f"Building '{key}' not found.")
        doc = json.loads(path.read_text(encoding="utf-8"))
        doc["chaos"] = chaos_patch
        return self._run_candidate_check(key, doc)

    def save_candidate(self, key: str, chaos_patch: dict, expected_sha: str | None, allow_main: bool) -> dict:
        editing = self.editing_status()
        if editing["mainCheckoutGuard"] and not allow_main:
            raise ApiError(403, "Saving into the shared main checkout is locked. Switch to a worktree or unlock main first.")

        path = self._building_path(key)
        if not path.is_file():
            raise ApiError(404, f"Building '{key}' not found.")

        raw = path.read_text(encoding="utf-8")
        current_sha = hashlib.sha256(raw.encode("utf-8")).hexdigest()
        if expected_sha and current_sha != expected_sha:
            raise ApiError(409, f"{path.name} changed on disk since it was opened. Reload before saving.")

        doc = json.loads(raw)
        doc["chaos"] = chaos_patch
        report = self._run_candidate_check(key, doc)
        errors = [p for p in report.get("problems", []) if p.get("severity") == "error"]
        if errors:
            raise ApiError(400, f"Refused by BuildingCheck ({len(errors)} error(s)).", issues=errors)

        formatted = json.dumps(doc, indent=2) + "\n"
        tmp = path.with_suffix(".json.tmp")
        tmp.write_text(formatted, encoding="utf-8")
        os.replace(tmp, path)
        new_sha = hashlib.sha256(formatted.encode("utf-8")).hexdigest()
        return {
            "saved": True,
            "file": str(path.relative_to(self.repo)),
            "sha256": new_sha,
            "problems": report.get("problems", []),
            "metrics": (report.get("metrics") or {}).get(key),
        }

    def simulate_blast(self, key: str, x: float, y: float, z: float, radius: float, palette: str | None, variant: str | None) -> dict:
        self._building_path(key)
        cmd = ["blast", str(self.buildings_dir), key, f"{x:.3f}", f"{y:.3f}", f"{z:.3f}", f"{radius:.3f}", "--boxes"]
        if palette:
            cmd += ["--palette", palette]
        if variant and variant != "base":
            cmd += ["--variant", variant]
        return self.run_check(*cmd)

    def get_lods(self, key: str, palette: str | None, variant: str | None) -> dict:
        self._building_path(key)
        cmd = ["lod", str(self.buildings_dir), key, "--boxes"]
        if palette:
            cmd += ["--palette", palette]
        if variant and variant != "base":
            cmd += ["--variant", variant]
        return self.run_check(*cmd)

    def compare_sizes(self, palette: str | None) -> dict:
        cmd = ["compare", str(self.buildings_dir)]
        if palette:
            cmd += ["--palette", palette]
        return self.run_check(*cmd)

    def _rules(self, name: str) -> dict:
        path = self.buildings_dir / "rules" / name
        text = path.read_text(encoding="utf-8")
        # As with building metadata, don't overwrite another author's edits
        # in a shared household while this tab has a draft open.
        return {"rules": json.loads(text), "sha256": hashlib.sha256(text.encode()).hexdigest()}

    def cottage_rules(self) -> dict:
        return self._rules("cottages.json")

    def styles(self) -> dict:
        doc = self._rules("style-sets.json")
        return {**self.check_styles(doc["rules"]), **doc}

    def check_styles(self, draft: dict, cottages: dict | None = None, town: dict | None = None) -> dict:
        with tempfile.TemporaryDirectory(prefix="building-styles-") as folder:
            path = Path(folder) / "style-sets.json"
            path.write_text(json.dumps(draft), encoding="utf-8")
            args = ["styles", str(self.buildings_dir), "--rules", str(path), "--strict"]
            if town is not None:
                args[0] = "town"
                for field in ("set", "rows", "seed", "pin", "turn", "quarter"):
                    if field in town and town[field] != "":
                        args.extend(["--" + field, str(town[field])])
                if town.get("tiers"):
                    args.append("--tiers")
            if cottages is not None:
                other = Path(folder) / "cottages.json"
                other.write_text(json.dumps(cottages), encoding="utf-8")
                args.extend(["--cottages", str(other)])
            report = self.run_check(*args)
        if "inventory" not in report:
            raise ApiError(400, "Could not read the style sets.", issues=report.get("problems"))
        return report

    def style_view(self, key: str, palette: str, lod: str) -> dict:
        report = self.run_check("style-view", str(self.buildings_dir), key, "--palette", palette, "--lod", lod)
        if "boxes" not in report:
            raise ApiError(400, report.get("error") or f"Cannot preview {key}.", issues=report.get("problems"))
        return report

    def save_styles(self, draft: dict, expected_sha: str, allow_main: bool) -> dict:
        if self.editing_status()["mainCheckoutGuard"] and not allow_main:
            raise ApiError(403, "Unlock main or save in a worktree.")
        # Membership spans all sets and blocks. A second save from an old tab
        # would silently undo the first author's assignments.
        with self.rules_write_lock:
            name = "style-sets.json"
            # A frontage-only tab left open across the upgrade has no copy of
            # the new drawings. Don't let it erase them on its next save.
            if self._rules(name)["rules"].get("town") and not draft.get("town"):
                raise ApiError(409, "This draft omits the town blocks. Reload before saving.")
            report = self.check_styles(draft)
            if not report["ok"]:
                raise ApiError(400, "Check the set members and plot sizes.", issues=report["problems"])
            if self._rules(name)["sha256"] != expected_sha:
                raise ApiError(409, "Style sets changed on disk. Reload before saving.")
            path = self.buildings_dir / "rules" / name
            tmp = path.with_suffix(".json.tmp")
            tmp.write_text(json.dumps(draft, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
            os.replace(tmp, path)
            return {**report, **self._rules(name)}

    def cottage_preview(self, draft: dict, key: str = "", lod: str = "near", model: bool = False) -> dict:
        with tempfile.TemporaryDirectory(prefix="cottage-") as folder:
            path = Path(folder) / "cottages.json"
            path.write_text(json.dumps(draft), encoding="utf-8")
            args = ["cottage", str(self.buildings_dir), "--rules", str(path), "--strict"]
            if key:
                args.extend(["--id", key, "--model" if model else "--boxes", "--lod", lod])
            else:
                args.append("--all")
            result = self.run_check(*args)
        if result.get("problems"):
            raise ApiError(400, result["problems"][0]["message"], issues=result["problems"])
        return result

    def save_cottages(self, draft: dict, expected_sha: str, allow_main: bool) -> dict:
        if self.editing_status()["mainCheckoutGuard"] and not allow_main:
            raise ApiError(403, "Unlock main or save in a worktree.")
        # Editing one household changes every house that uses it.
        check = self.cottage_preview(draft)
        if not check["ok"]:
            problems = [dict(p, id=h["id"]) for h in check["homes"] for p in h["problems"]]
            raise ApiError(400, "Fix the cottage errors before saving.", issues=problems)
        with self.rules_write_lock:
            # A new bay can put the cottage through its neighbour's eaves.
            if (self.buildings_dir / "rules" / "style-sets.json").is_file():
                layout = self.check_styles(self._rules("style-sets.json")["rules"], cottages=draft)
                if not layout["ok"]:
                    raise ApiError(400, "Check the cottage against the style sets.", issues=layout["problems"])
            if self.cottage_rules()["sha256"] != expected_sha:
                raise ApiError(409, "Cottage rules changed on disk. Reload before saving.")
            path = self.buildings_dir / "rules" / "cottages.json"
            tmp = path.with_suffix(".json.tmp")
            tmp.write_text(json.dumps(draft, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
            os.replace(tmp, path)
            return {**self.cottage_rules(), "checked": len(check["homes"])}

    def _run_candidate_check(self, key: str, doc: dict) -> dict:
        text = json.dumps(doc, indent=2) + "\n"
        with tempfile.NamedTemporaryFile("w", suffix=".json", delete=False, encoding="utf-8") as tmp:
            tmp.write(text)
            tmp_path = Path(tmp.name)
        try:
            return self.run_check("check", str(self.buildings_dir), key, str(tmp_path))
        finally:
            tmp_path.unlink(missing_ok=True)
