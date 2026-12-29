#!/usr/bin/env python3
"""Smoke & contract tests for the Chaos Buildings & Towns Asset Studio sidecar API."""

from __future__ import annotations

import json
import shutil
import tempfile
import threading
import unittest
from pathlib import Path
from http.server import ThreadingHTTPServer
from urllib.error import HTTPError
from urllib.request import Request, urlopen

from buildings import BuildingStore
from server import Handler, REPO


class ChaosBuildingsApiTests(unittest.TestCase):
    server: ThreadingHTTPServer
    thread: threading.Thread
    base: str

    @classmethod
    def setUpClass(cls) -> None:
        Handler.store = BuildingStore(REPO)
        cls.server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        port = cls.server.server_address[1]
        cls.base = f"http://127.0.0.1:{port}"
        cls.thread = threading.Thread(target=cls.server.serve_forever, daemon=True)
        cls.thread.start()

    @classmethod
    def tearDownClass(cls) -> None:
        cls.server.shutdown()
        cls.server.server_close()

    def get_json(self, path: str) -> dict:
        with urlopen(self.base + path, timeout=30) as resp:
            self.assertEqual(resp.status, 200)
            return json.loads(resp.read().decode("utf-8"))

    def post_json(self, path: str, body: dict, method: str = "POST") -> tuple[int, dict]:
        req = Request(
            self.base + path,
            data=json.dumps(body).encode("utf-8"),
            headers={"Content-Type": "application/json"},
            method=method,
        )
        try:
            with urlopen(req, timeout=30) as resp:
                return resp.status, json.loads(resp.read().decode("utf-8"))
        except HTTPError as err:
            with err:
                return err.code, json.loads(err.read().decode("utf-8"))

    def test_health_and_plugin_bundle_served(self) -> None:
        health = self.get_json("/health")
        self.assertTrue(health["ok"])
        with urlopen(self.base + "/plugin/buildings.mjs", timeout=10) as resp:
            self.assertEqual(resp.status, 200)
            body = resp.read().decode("utf-8")
            self.assertIn("mount", body)

    def test_overview_lists_granary_and_both_townhouses(self) -> None:
        data = self.get_json("/api/buildings")
        ids = {b["id"] for b in data["buildings"]}
        self.assertTrue({"redgate_granary", "townhouse_125", "townhouse_0625"}.issubset(ids))
        self.assertIn("redgate", data["palettes"])
        self.assertIn("poor_quarter", data["palettes"])
        self.assertIn("rich_quarter", data["palettes"])
        self.assertEqual(data["blockMetresDefault"], 16.0)

    def test_inspect_lod_blast_and_compare(self) -> None:
        detail = self.get_json("/api/buildings/townhouse_125?palette=rich_quarter&variant=tall&lod=near")
        self.assertEqual(detail["palette"], "rich_quarter")
        self.assertGreater(len(detail["boxes"]), 20)

        lods = self.get_json("/api/buildings/townhouse_125/lod?palette=redgate")
        self.assertEqual([r["ring"] for r in lods["rings"]], ["Near", "Mid", "Far"])

        status, blast = self.post_json("/api/buildings/townhouse_125/blast", {"x": 3.75, "y": 4.5, "z": 5.75, "radius": 2.0})
        self.assertEqual(status, 200)
        self.assertGreater(blast["removedByBlast"], 200)

        cmp = self.get_json("/api/buildings/compare?palette=redgate")
        self.assertGreater(cmp["cubeRatio"], 6.0)
        self.assertLess(cmp["cubeRatio"], 10.0)

    def test_style_sets_compare_geometry_at_matching_resolutions_and_furnished_interiors(self) -> None:
        doc = self.get_json("/api/styles")
        self.assertTrue(doc["ok"])
        self.assertIn("model/townhouse_0625/tall", doc["inventory"]["buildings"])
        self.assertIn("room/townhouse_0625/parlour", doc["inventory"]["interiors"])
        self.assertEqual(len(doc["layouts"]["mill_lane"]), 3)
        view = "/api/styles/view?piece="
        room = self.get_json(view + "room/townhouse_0625/parlour")
        self.assertGreater(room["room"]["max"][1], room["room"]["min"][1])
        desk = self.get_json(view + "household/surveyor")
        self.assertTrue(desk["fittings"]["uv"])
        self.assertTrue(desk["fittings"]["boxes"])
        near = self.get_json(view + "home/mapmaker")
        far = self.get_json(view + "home/mapmaker&lod=far")
        self.assertLess(len(far["boxes"]), len(near["boxes"]))
        self.assertEqual(far["widthMetres"], near["widthMetres"])
        self.assertEqual(far["front"], "north")
        model = self.get_json("/api/buildings/townhouse_0625")
        model["chaosEditable"]["rooms"][0]["id"] = "sitting_room"
        status, result = self.post_json("/api/buildings/townhouse_0625/check", {"chaos": model["chaosEditable"]})
        self.assertEqual(status, 200)
        self.assertTrue(any(p["where"] == "sets.colonial.interiors" for p in result["problems"]))

    def test_machinery_uses_the_same_native_pose_in_styles_and_house_preview(self) -> None:
        view = "/api/styles/view?piece=home/pump"
        near = self.get_json(view)
        pose = [b for b in near["boxes"] if b.get("rotation")]
        self.assertTrue(pose)
        self.assertTrue(all(abs(sum(v*v for v in b["rotation"]) - 1) < .0001 for b in pose))
        doc = self.get_json("/api/cottages")
        status, data = self.post_json("/api/cottages/preview", {**doc, "id": "pump"})
        self.assertEqual(status, 200)
        self.assertEqual(pose, [b for b in data["homes"][0]["boxes"] if b.get("rotation")])
        self.assertFalse(any(b.get("rotation") for b in self.get_json(view + "&lod=mid")["boxes"]))

    def test_court_preview_includes_the_brass_rings_above_the_sculptable_roof(self) -> None:
        doc = self.get_json("/api/cottages")
        self.assertTrue(doc["rules"]["households"]["astronomer"]["mosaic"])
        status, report = self.post_json("/api/cottages/preview", {**doc, "id": "astrolabe"})
        self.assertEqual(status, 200)
        home = report["homes"][0]
        high = max(b["max"][1] for b in home["boxes"])
        self.assertGreater(high, home["metrics"]["heightMetres"])
        self.assertLessEqual(high, 16)
        view = self.get_json("/api/styles/view?piece=home/astrolabe")
        self.assertEqual(high, max(b["max"][1] for b in view["boxes"]))

    def test_reedbank_links_shops_to_their_trade_and_shows_the_turned_teapot(self) -> None:
        styles = self.get_json("/api/styles")
        family = styles["rules"]["sets"]["still_current"]
        self.assertEqual(len(styles["layouts"]["reedbank"]), 4)
        self.assertEqual(family["interiors"],
                         [styles["inventory"]["buildings"][key]["interior"] for key in family["buildings"]])
        view = "/api/styles/view?piece="
        tea = self.get_json(view + "home/teahouse")
        self.assertTrue(any(b.get("rotation") for b in tea["boxes"]))
        post = self.get_json(view + "household/postmaster")
        self.assertTrue(post["fittings"]["uv"])
        self.assertTrue(post["fittings"]["boxes"])

    def test_winter_porte_includes_the_watchtower_and_furnished_trades(self) -> None:
        styles = self.get_json("/api/styles")
        family = styles["rules"]["sets"]["winter_porte"]
        self.assertEqual(len(styles["layouts"]["winter_quay"]), 4)
        self.assertEqual(family["interiors"],
                         [styles["inventory"]["buildings"][key]["interior"] for key in family["buildings"]])
        view = "/api/styles/view?piece="
        tower = self.get_json(view + "home/customs")
        self.assertGreater(tower["heightMetres"], 15)
        self.assertTrue(any(b.get("rotation") for b in tower["boxes"]))
        office = self.get_json(view + "household/inspector")
        self.assertTrue(office["fittings"]["boxes"])
        self.assertTrue(office["fittings"]["uv"])

    def test_caravan_trades_show_the_round_room_and_the_sails_on_their_mast(self) -> None:
        styles = self.get_json("/api/styles")
        family = styles["rules"]["sets"]["long_caravan"]
        self.assertEqual(len(styles["layouts"]["wind_road"]), 4)
        self.assertEqual(family["interiors"],
                         [styles["inventory"]["buildings"][key]["interior"] for key in family["buildings"]])
        view = "/api/styles/view?piece="
        mill = self.get_json(view + "home/sailmill")
        self.assertTrue(any(b.get("rotation") for b in mill["boxes"]))
        guide = self.get_json(view + "household/guide")
        # The chart comes from the original half of the atlas and the
        # wagon hanging from the weaver's half. Studio needs both.
        across = guide["fittings"]["uv"][::2]
        self.assertLess(min(across), 0.5)
        self.assertGreater(max(across), 0.5)
        self.assertEqual(guide["widthMetres"], self.get_json(view + "home/council")["widthMetres"])

    def test_market_preview_obeys_the_draft_zones_and_leaves_gaps(self) -> None:
        rules = self.get_json("/api/styles")["rules"]
        request = dict(rules=rules, set="winter_porte", seed=30, quarter="steps", tiers=True)
        status, result = self.post_json("/api/styles/town", request)
        self.assertEqual(status, 200)
        self.assertTrue(result["ok"], result["problems"])
        plan = result["preview"]
        self.assertEqual(plan["quarter"], "steps")
        self.assertEqual((plan["columns"], plan["rows"]), (4, 4))
        self.assertEqual(len(plan["cells"]), 9)
        self.assertTrue(plan["steps"])
        mask = rules["town"]["quarters"]["steps"]["rows"]
        for cell in plan["cells"]:
            mark = mask[cell["z"]][cell["x"]]
            zone = rules["town"]["blocks"][cell["id"]]["zone"]
            self.assertEqual(zone, {"M": "market", "+": "centre", "o": "edge"}[mark])
        rules["town"]["quarters"]["steps"]["rows"][0] = "...."
        _, result = self.post_json("/api/styles/town", request)
        self.assertFalse(result["ok"])
        self.assertEqual(result["problems"][0]["where"], "town.quarters.steps")

    def test_districts_keep_their_playable_plots_and_reject_unfurnished_houses(self) -> None:
        rules = self.get_json("/api/styles")["rules"]
        for key in ("heights", "long_caravan", "still_current"):
            status, result = self.post_json("/api/styles/town",
                dict(rules=rules, set=key, seed=7, quarter=key, tiers=key == "heights"))
            self.assertEqual(status, 200)
            self.assertTrue(result["ok"], result["problems"])
            blocks = [rules["town"]["blocks"][cell["id"]] for cell in result["preview"]["cells"]]
            playable = [p for b in blocks for p in b["plots"] if p.get("enterable")]
            self.assertGreaterEqual(len(playable), 2)
        lot = rules["town"]["blocks"]["red_gate"]["plots"][0]
        lot["building"] = "model/townhouse_0625/standard"
        _, result = self.post_json("/api/styles/check", dict(rules=rules))
        self.assertTrue(any("hinged front door" in p["message"] for p in result["problems"]))

    def test_ferry_preview_preserves_the_harbour_and_rejects_a_missing_drawing(self) -> None:
        rules = self.get_json("/api/styles")["rules"]
        body = dict(rules=rules, set="winter_porte", seed=7, quarter="ferry", tiers=True)
        status, result = self.post_json("/api/styles/town", body)
        self.assertEqual(status, 200)
        self.assertTrue(result["ok"], result["problems"])
        plan = result["preview"]
        self.assertEqual([c["id"] for c in plan["cells"][:3]], ["bale_wharf", "packet_steps", "bath_wharf"])
        self.assertEqual(len(plan["houses"]), 20)
        self.assertEqual([s["rise"] for s in plan["steps"]], [1.5, 1.5])
        del rules["town"]["blocks"]["packet_steps"]
        _, result = self.post_json("/api/styles/check", body)
        self.assertFalse(result["ok"])
        self.assertIn("town.quarters.ferry.Q", [p["where"] for p in result["problems"]])

    def test_town_current_draft_preview_mirroring_and_save(self) -> None:
        with tempfile.TemporaryDirectory() as d:
            store = Handler.store
            original = store.buildings_dir
            try:
                store.buildings_dir = shutil.copytree(original, Path(d) / "buildings")
                doc = self.get_json("/api/styles")
                doc["allowMain"] = True
                rules = doc["rules"]
                block = rules["town"]["blocks"]["market_square"]
                block["props"][0]["name"] = "market_well"
                request = dict(rules=rules, set="winter_porte", seed=7, pin="market_square", turn=5, tiers=True)
                status, result = self.post_json("/api/styles/town", request)
                self.assertEqual(status, 200)
                self.assertTrue(result["ok"], result["problems"])
                preview = result["preview"]
                self.assertEqual(len(preview["cells"]), 9)
                self.assertTrue(preview["steps"])
                cell = preview["cells"][4]
                self.assertEqual((cell["id"], cell["turn"]), ("market_square", 5))
                self.assertEqual(cell["objects"][0]["name"], "market_well")
                path = store.buildings_dir / "rules" / "style-sets.json"
                self.assertNotIn("market_well", path.read_text())
                block["props"][0]["x"] = 9
                status, failure = self.post_json("/api/styles", doc, method="PUT")
                self.assertEqual(status, 400)
                self.assertIn("market_well", str(failure))
                self.assertNotIn("market_well", path.read_text())
                block["props"][0]["x"] = 14
                status, saved = self.post_json("/api/styles", doc, method="PUT")
                self.assertEqual(status, 200)
                self.assertEqual(saved["rules"]["town"], rules["town"])
                self.assertEqual(saved["rules"]["blocks"], rules["blocks"])
                status, _ = self.post_json("/api/styles", doc, method="PUT")
                self.assertEqual(status, 409)
            finally:
                store.buildings_dir = original

    def test_style_draft_shared_membership_block_fit_and_stale_saves(self) -> None:
        with tempfile.TemporaryDirectory() as d:
            store = Handler.store
            original = store.buildings_dir
            try:
                store.buildings_dir = shutil.copytree(original, Path(d) / "buildings")
                doc = self.get_json("/api/styles")
                rules = doc["rules"]
                rules["sets"]["port"] = dict(rules["sets"]["colonial"], name="Harbour")
                pieces = rules["sets"]["port"]
                pieces["interiors"] = ["household/surveyor"]
                pieces["buildings"] = ["home/kiln"]
                pieces["blocks"] = ["new_row"]
                rules["blocks"]["new_row"] = {"name": "Harbour", "frontage": ["home/mapmaker"] * 4}
                status, checked = self.post_json("/api/styles/check", {"rules": rules})
                self.assertEqual(status, 200)
                self.assertFalse(checked["ok"])
                self.assertNotIn("new_row", checked["layouts"])
                self.assertIn("mill_lane", checked["layouts"])
                doc["allowMain"] = True
                status, _ = self.post_json("/api/styles", doc, method="PUT")
                self.assertEqual(status, 400)
                rules["blocks"]["new_row"]["frontage"] = ["home/kiln"]
                status, saved = self.post_json("/api/styles", doc, method="PUT")
                self.assertEqual(status, 200)
                self.assertEqual(saved["rules"], rules)
                self.assertEqual(self.get_json("/api/styles")["rules"], rules)
                status, _ = self.post_json("/api/styles", doc, method="PUT")
                self.assertEqual(status, 409)
            finally:
                store.buildings_dir = original

    def test_cottage_preview_reuses_furnishings_and_exports_a_full_height_model(self) -> None:
        doc = self.get_json("/api/cottages")
        plan = doc["rules"]["homes"]["mapmaker"]
        self.assertEqual(doc["rules"]["reference"], "mapmaker")
        plan["eastBays"] = 2
        plan["household"] = "herbalist"
        status, report = self.post_json("/api/cottages/preview", {**doc, "id": "mapmaker"})
        self.assertEqual(status, 200)
        home = report["homes"][0]
        self.assertEqual(home["metrics"]["size"], [174, 121, 158])
        self.assertEqual(home["household"]["trade"], "herbalist")
        self.assertEqual(len(home["meta"]["spots"]), 4)
        self.assertGreater(len(home["fittings"]["positions"]), 12)
        self.assertTrue(home["fittings"]["boxes"])
        status, model = self.post_json("/api/cottages/preview", {**doc, "id": "mapmaker", "model": True})
        self.assertEqual(status, 200)
        self.assertEqual(model["type"], "voxel_model")
        self.assertEqual(sum(row["times"] for row in model["layers"]), 158)
        self.assertEqual(doc["sha256"], self.get_json("/api/cottages")["sha256"])

    def test_cottage_save_checks_other_homes_and_detects_an_older_draft(self) -> None:
        with tempfile.TemporaryDirectory() as d:
            store = Handler.store
            original = store.buildings_dir
            try:
                store.buildings_dir = Path(d)
                (Path(d) / "rules").mkdir()
                path = Path(d) / "rules" / "cottages.json"
                path.write_bytes((original / "rules" / "cottages.json").read_bytes())
                doc = self.get_json("/api/cottages")
                doc["allowMain"] = True
                other = doc["rules"]["homes"]["bindery"]
                other["eastBays"] = 7
                status, _ = self.post_json("/api/cottages", doc, method="PUT")
                self.assertEqual(status, 400)
                other["eastBays"] = 1
                status, result = self.post_json("/api/cottages", doc, method="PUT")
                self.assertEqual(status, 200)
                self.assertEqual(result["checked"], len(doc["rules"]["homes"]))
                self.assertEqual(self.get_json("/api/cottages")["rules"], doc["rules"])
                status, _ = self.post_json("/api/cottages", doc, method="PUT")
                self.assertEqual(status, 409)
            finally:
                store.buildings_dir = original

    def test_check_and_safe_save_rejects_invalid_and_stale_sha(self) -> None:
        detail = self.get_json("/api/buildings/townhouse_125")
        bad_chaos = json.loads(json.dumps(detail["chaosEditable"]))
        bad_chaos["doors"][0]["width"] = 2  # 0.25 m < 0.75 m -> must fail BuildingCheck

        status, checked = self.post_json("/api/buildings/townhouse_125/check", {"chaos": bad_chaos})
        self.assertEqual(status, 200)
        self.assertFalse(checked["ok"])

        # PUT with stale sha256 must return 409 Conflict
        status_409, _ = self.post_json(
            "/api/buildings/townhouse_125",
            {"chaos": detail["chaosEditable"], "sha256": "0000000000", "allowMain": True},
            method="PUT",
        )
        self.assertEqual(status_409, 409)

        # PUT with invalid chaos must return 400 and refuse write
        status_400, body_400 = self.post_json(
            "/api/buildings/townhouse_125",
            {"chaos": bad_chaos, "sha256": detail["sha256"], "allowMain": True},
            method="PUT",
        )
        self.assertEqual(status_400, 400)
        self.assertTrue(len(body_400["issues"]) > 0)


if __name__ == "__main__":
    unittest.main()
