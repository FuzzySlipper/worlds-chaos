#!/usr/bin/env python3
"""Serve the Chaos Buildings & Towns authoring API to Asset Studio.

Asset Studio runs this script as the `chaos-api` sidecar service (configured in `asset-studio.json`)
and proxies the Buildings & Towns plugin's requests to it, as well as serving `/plugin/buildings.mjs`.
"""

from __future__ import annotations

import argparse
import json
from http import HTTPStatus
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import parse_qs, unquote, urlsplit

from buildings import ApiError, BuildingStore, REPO

CMS_DIR = Path(__file__).resolve().parent
PLUGIN_DIST = CMS_DIR / "web" / "dist"
PLUGIN_MOUNT = "/plugin/"
SERVICE_NAME = "Chaos Buildings API"


class Handler(SimpleHTTPRequestHandler):
    store: BuildingStore

    def log_message(self, format: str, *args) -> None:
        pass

    def end_headers(self) -> None:
        self.send_header("Cache-Control", "no-cache")
        super().end_headers()

    def send_bytes(self, data: bytes, content_type: str, status: int = HTTPStatus.OK) -> None:
        self.send_response(status)
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def send_json(self, payload: dict, status: int = HTTPStatus.OK) -> None:
        self.send_bytes(json.dumps(payload).encode("utf-8"), "application/json; charset=utf-8", status)

    def read_json_body(self) -> dict:
        length = int(self.headers.get("Content-Length") or 0)
        if length <= 0:
            return {}
        raw = self.rfile.read(length)
        try:
            return json.loads(raw.decode("utf-8"))
        except (UnicodeDecodeError, json.JSONDecodeError) as err:
            raise ApiError(400, f"Invalid JSON body: {err}") from err

    def handle_error(self, err: Exception) -> None:
        # Changing a card or a layout cancels the previous preview mid-response.
        if isinstance(err, (BrokenPipeError, ConnectionResetError)):
            return
        if isinstance(err, ApiError):
            self.send_json({"error": err.message, "issues": err.issues}, status=err.status)
        else:
            self.send_json({"error": str(err)}, status=HTTPStatus.INTERNAL_SERVER_ERROR)

    def do_GET(self) -> None:
        parts = urlsplit(self.path)
        path = unquote(parts.path)
        query = {k: v[-1] for k, v in parse_qs(parts.query).items() if v}

        try:
            if path == "/health":
                self.send_json({"service": SERVICE_NAME, "ok": True})
                return

            if path.startswith(PLUGIN_MOUNT):
                rel = path.removeprefix(PLUGIN_MOUNT)
                target = (PLUGIN_DIST / rel).resolve()
                if not target.is_relative_to(PLUGIN_DIST.resolve()) or not target.is_file():
                    self.send_json({"error": f"Plugin asset not found: {rel}"}, HTTPStatus.NOT_FOUND)
                    return
                ctype = "text/javascript; charset=utf-8" if target.suffix in (".mjs", ".js") else "application/octet-stream"
                self.send_bytes(target.read_bytes(), ctype)
                return

            if path == "/api/styles":
                self.send_json(self.store.styles())
                return
            if path == "/api/styles/view":
                self.send_json(self.store.style_view(query.get("piece", ""), query.get("palette", ""), query.get("lod", "near")))
                return
            if path == "/api/cottages":
                self.send_json(self.store.cottage_rules())
                return

            if path == "/api/cottages/atlas":
                self.send_bytes((self.store.repo / "content/textures/cottage-room.png").read_bytes(), "image/png")
                return

            if path == "/api/buildings":
                self.send_json(self.store.list_overview())
                return

            if path == "/api/buildings/compare":
                self.send_json(self.store.compare_sizes(query.get("palette")))
                return

            if path.startswith("/api/buildings/"):
                tail = path.removeprefix("/api/buildings/").strip("/").split("/")
                key = tail[0]
                if len(tail) == 1:
                    self.send_json(
                        self.store.get_building(
                            key,
                            palette=query.get("palette"),
                            variant=query.get("variant"),
                            lod=query.get("lod", "near"),
                        )
                    )
                    return
                if len(tail) == 2 and tail[1] == "lod":
                    self.send_json(self.store.get_lods(key, query.get("palette"), query.get("variant")))
                    return

            self.send_json({"error": f"Unknown route GET {path}"}, HTTPStatus.NOT_FOUND)
        except Exception as err:
            self.handle_error(err)

    def do_POST(self) -> None:
        parts = urlsplit(self.path)
        path = unquote(parts.path)
        try:
            body = self.read_json_body()
            if path == "/api/styles/town":
                self.send_json(self.store.check_styles(body.get("rules"), town=body))
                return
            if path == "/api/styles/check":
                self.send_json(self.store.check_styles(body.get("rules")))
                return
            if path == "/api/cottages/preview":
                self.send_json(self.store.cottage_preview(
                    body.get("rules"), body.get("id", ""), body.get("lod", "near"), bool(body.get("model"))))
                return
            if path.startswith("/api/buildings/"):
                tail = path.removeprefix("/api/buildings/").strip("/").split("/")
                key = tail[0]
                if len(tail) == 2 and tail[1] == "check":
                    self.send_json(self.store.check_candidate(key, body.get("chaos") or {}))
                    return
                if len(tail) == 2 and tail[1] == "blast":
                    self.send_json(
                        self.store.simulate_blast(
                            key,
                            float(body.get("x", 3.5)),
                            float(body.get("y", 4.0)),
                            float(body.get("z", 5.0)),
                            float(body.get("radius", 2.0)),
                            body.get("palette"),
                            body.get("variant"),
                        )
                    )
                    return
            self.send_json({"error": f"Unknown route POST {path}"}, HTTPStatus.NOT_FOUND)
        except Exception as err:
            self.handle_error(err)

    def do_PUT(self) -> None:
        parts = urlsplit(self.path)
        path = unquote(parts.path)
        try:
            body = self.read_json_body()
            allow_main = bool(body.get("allowMain")) or self.headers.get("X-Studio-Allow-Main-Edit") == "true"
            if path == "/api/styles":
                self.send_json(self.store.save_styles(body.get("rules"), body.get("sha256"), allow_main))
                return
            if path == "/api/cottages":
                self.send_json(self.store.save_cottages(body.get("rules"), body.get("sha256"), allow_main))
                return
            if path.startswith("/api/buildings/"):
                tail = path.removeprefix("/api/buildings/").strip("/").split("/")
                if len(tail) == 1:
                    key = tail[0]
                    self.send_json(
                        self.store.save_candidate(
                            key,
                            body.get("chaos") or {},
                            body.get("sha256"),
                            allow_main=allow_main,
                        )
                    )
                    return
            self.send_json({"error": f"Unknown route PUT {path}"}, HTTPStatus.NOT_FOUND)
        except Exception as err:
            self.handle_error(err)


def main() -> None:
    parser = argparse.ArgumentParser(description="Chaos Buildings & Towns Asset Studio API")
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=8794)
    parser.add_argument("--repo", default=str(REPO))
    args = parser.parse_args()

    Handler.store = BuildingStore(Path(args.repo))
    server = ThreadingHTTPServer((args.host, args.port), Handler)
    print(f"Chaos Buildings API listening on http://{args.host}:{args.port}", flush=True)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()


if __name__ == "__main__":
    main()
