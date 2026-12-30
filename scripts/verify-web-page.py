#!/usr/bin/env python3
"""Verify that a built Chaos and Opportunity browser page starts cleanly in Chromium and stands the player on solid ground.

    scripts/verify-web-page.py [URL_OR_DIR] [--timeout SECONDS] [--picture PATH]

Pass either a built web directory (defaults to .runtime/web-preview, served locally on an ephemeral port
with the same MIME types and Service-Worker-Allowed headers as Asset Studio) or a live http(s) URL.
Fails on any uncaught page error, console error, runtime shell failure, loading-screen trouble, or if
the player does not stand grounded with solid near-ring terrain within the timeout.
"""
import argparse
import functools
import http.server
import json
import pathlib
import re
import socketserver
import sys
import threading
import time

from playwright.sync_api import sync_playwright

ROOT = pathlib.Path(__file__).resolve().parent.parent
DEFAULT_DIR = ROOT / ".runtime" / "web-preview"
NEAR_RE = re.compile(r"near=(\d+)ch/(\d+)v")


class _QuietWebHandler(http.server.SimpleHTTPRequestHandler):
    extensions_map = {
        **http.server.SimpleHTTPRequestHandler.extensions_map,
        ".js": "application/javascript; charset=utf-8",
        ".mjs": "application/javascript; charset=utf-8",
        ".wasm": "application/wasm",
        ".rpak": "application/octet-stream",
        ".json": "application/json; charset=utf-8",
    }

    def end_headers(self):
        self.send_header("Cache-Control", "no-cache")
        if self.path.split("?", 1)[0].endswith("/files.sw.js") or self.path.split("?", 1)[0] == "/files.sw.js":
            self.send_header("Service-Worker-Allowed", "/")
        super().end_headers()

    def log_message(self, format, *args):
        pass


class _ReusableTCPServer(socketserver.ThreadingMixIn, http.server.HTTPServer):
    daemon_threads = True
    allow_reuse_address = True


def _serve_directory(directory: pathlib.Path):
    handler = functools.partial(_QuietWebHandler, directory=str(directory))
    server = _ReusableTCPServer(("127.0.0.1", 0), handler)
    port = server.server_address[1]
    thread = threading.Thread(target=server.serve_forever, daemon=True)
    thread.start()
    return server, f"http://127.0.0.1:{port}/"


def _extract_result_text(value) -> str:
    if isinstance(value, str):
        return value
    if isinstance(value, dict):
        for key in ("output", "message", "text", "value", "result"):
            if key in value and isinstance(value[key], str):
                return value[key]
        return json.dumps(value)
    return str(value)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("target", nargs="?", default=str(DEFAULT_DIR), help="URL or built web directory (default: .runtime/web-preview)")
    parser.add_argument("--timeout", type=float, default=120.0, help="Seconds to wait for the player to stand on solid ground (default: 120)")
    parser.add_argument("--settle", type=float, default=1.5, help="Extra error-free seconds to hold after standing grounded (default: 1.5)")
    parser.add_argument("--picture", type=pathlib.Path, help="Optional PNG path to capture once standing on the ground")
    args = parser.parse_args()

    server = None
    target = args.target
    if target.startswith(("http://", "https://")):
        url = target
    else:
        web_dir = pathlib.Path(target).resolve()
        if not (web_dir / "index.html").is_file():
            print(f"verify-web-page: missing {web_dir / 'index.html'}", file=sys.stderr)
            return 2
        boot_path = web_dir / "product-bootstrap.json"
        if boot_path.is_file():
            boot = json.loads(boot_path.read_text(encoding="utf-8"))
            prod = boot.get("product", {})
            eng = boot.get("engine", {})
            print(f"verify-web-page: checking {web_dir} (commit={prod.get('commit', '?')} pair={eng.get('pair', '?')} liveDebug={boot.get('liveDebug')})")
        server, url = _serve_directory(web_dir)

    faults: list[str] = []
    console_tail: list[str] = []
    started = time.monotonic()

    try:
        with sync_playwright() as p:
            browser = p.chromium.launch(
                headless=True,
                args=[
                    "--enable-unsafe-webgpu",
                    "--enable-features=Vulkan",
                    "--use-angle=vulkan",
                    "--ignore-gpu-blocklist",
                ],
            )
            try:
                context = browser.new_context(viewport={"width": 1280, "height": 720})
                page = context.new_page()
                page.on("pageerror", lambda err: faults.append(f"pageerror: {err}"))
                page.on(
                    "response",
                    lambda resp: console_tail.append(f"[http {resp.status}] {resp.url}") if resp.status >= 400 else None,
                )
                page.on(
                    "console",
                    lambda msg: (
                        console_tail.append(f"[{msg.type}] {msg.text}"),
                        faults.append(f"console.error: {msg.text}") if msg.type == "error" else None,
                    ),
                )

                page.goto(url, wait_until="domcontentloaded", timeout=30_000)

                deadline = started + args.timeout
                grounded_since = None
                last_inspect = ""

                def report_faults() -> int:
                    print("verify-web-page: FAILED:", file=sys.stderr)
                    for f in faults:
                        print(f"  {f}", file=sys.stderr)
                    if console_tail:
                        print("  recent browser log:", file=sys.stderr)
                        for line in console_tail[-15:]:
                            print(f"    {line}", file=sys.stderr)
                    return 1

                def read_page_state() -> dict:
                    return page.evaluate(
                        """() => {
                            const fail = document.querySelector('#rusty-runtime-shell-failure');
                            const cover = document.querySelector('.worlds-loading');
                            const coverVisible = !!(cover && cover.checkVisibility && cover.checkVisibility());
                            const says = coverVisible ? (cover.querySelector('.says')?.textContent || 'loading') : null;
                            const troubleEl = cover?.querySelector('.trouble');
                            const trouble = (coverVisible && troubleEl && troubleEl.checkVisibility && troubleEl.checkVisibility())
                                ? troubleEl.textContent : null;
                            return {
                                hostState: document.body.dataset.rustyProductHostState || 'starting',
                                failure: fail ? fail.textContent : null,
                                hasDebug: Boolean(globalThis.rustyDebug && typeof globalThis.rustyDebug.execute === 'function'),
                                coverVisible,
                                says,
                                trouble,
                            };
                        }"""
                    )

                def record_dom_faults(state: dict) -> None:
                    if state["failure"]:
                        faults.append(f"shell-failure: {state['failure'].strip()}")
                    if state["trouble"]:
                        faults.append(f"loading-trouble ({state['says']}): {state['trouble'].strip()}")

                while True:
                    state = read_page_state()
                    record_dom_faults(state)
                    if faults:
                        return report_faults()

                    ready = state["hostState"] != "starting" and not state["coverVisible"] and state["hasDebug"]
                    if ready:
                        raw = page.evaluate("() => globalThis.rustyDebug.execute('chaos.inspect')")
                        if faults:
                            return report_faults()
                        last_inspect = _extract_result_text(raw)
                        near_m = NEAR_RE.search(last_inspect)
                        has_ground = (
                            "grounded=True" in last_inspect
                            and "groundReady=True" in last_inspect
                            and near_m is not None
                            and int(near_m.group(1)) > 0
                            and int(near_m.group(2)) > 0
                        )
                        if has_ground:
                            if grounded_since is None:
                                grounded_since = time.monotonic()
                            elif time.monotonic() - grounded_since >= args.settle:
                                if args.picture:
                                    args.picture.parent.mkdir(parents=True, exist_ok=True)
                                    page.screenshot(path=str(args.picture))
                                    if faults:
                                        return report_faults()
                                final_state = read_page_state()
                                record_dom_faults(final_state)
                                if faults:
                                    return report_faults()
                                elapsed = time.monotonic() - started
                                print(f"verify-web-page: OK in {elapsed:.1f}s -> {last_inspect}")
                                return 0
                        else:
                            grounded_since = None

                    if time.monotonic() >= deadline:
                        print(
                            f"verify-web-page: TIMEOUT after {args.timeout:.0f}s "
                            f"(hostState={state['hostState']}, cover={state['says']}, hasDebug={state['hasDebug']})",
                            file=sys.stderr,
                        )
                        if last_inspect:
                            print(f"  last chaos.inspect: {last_inspect}", file=sys.stderr)
                        for line in console_tail[-20:]:
                            print(f"  {line}", file=sys.stderr)
                        return 1

                    time.sleep(0.25)
            finally:
                browser.close()
    finally:
        if server is not None:
            server.shutdown()
            server.server_close()


if __name__ == "__main__":
    raise SystemExit(main())
