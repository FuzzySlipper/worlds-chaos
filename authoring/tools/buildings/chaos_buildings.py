#!/usr/bin/env python3
"""Chaos Buildings CLI & Proof-Sheet Renderer (Guideline 12).

Everything the Asset Studio Chaos Buildings page can do also works from the command line:
  - list            List authored buildings, palettes, parametric variants and cottages
  - check           Run Chaos's own BuildingCheck validator across all buildings (or one candidate)
  - inspect         Inspect metadata, metrics, and validation of one building / variant / palette / LOD
  - compare         Compare 12.5 cm vs 6.25 cm costs for one house and a street of 20
  - blast           Simulate shooting a blast hole and report surviving vs collapsing cubes & spots
  - set-meta        Edit chaos metadata (palette, front, add-spot, add-door), gated by BuildingCheck
  - render-sheet    Draw a multi-panel PNG proof sheet: 4 sides, top, cutaway, 3 LODs, and blast hole
  - render-compare  Draw the 12.5 cm vs 6.25 cm side-by-side comparison sheet + cost table
  - render-street   Draw all 5 house variants across 2 town palettes side by side
"""

from __future__ import annotations

import argparse
import hashlib
import json
import math
import subprocess
import sys
import tempfile
from functools import cache
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

REPO = Path(__file__).resolve().parents[3]
BUILDINGS_DIR = REPO / "content" / "buildings"
CHECK_PROJECT = REPO / "authoring" / "tools" / "buildings" / "BuildingCheck"
CHECK_DLL = CHECK_PROJECT / "bin" / "Release" / "net10.0" / "BuildingCheck.dll"


@cache
def ensure_check_built() -> Path:
    # A previous checkout's CLI can still apply the old 128-cell limit.
    cli_sources = [CHECK_PROJECT / "Program.cs", CHECK_PROJECT / "BuildingCheck.csproj"]
    game = CHECK_DLL.with_name("Chaos.dll")
    sources = [REPO / "Directory.Build.props"]
    for folder in ("Buildings", "Voxels", "Land"):
        sources.extend((REPO / "src" / "Chaos" / folder).glob("*.cs"))
    if (CHECK_DLL.is_file() and game.is_file()
            and CHECK_DLL.stat().st_mtime >= max(p.stat().st_mtime for p in cli_sources)
            and game.stat().st_mtime >= max(p.stat().st_mtime for p in sources)):
        return CHECK_DLL
    subprocess.run(
        ["dotnet", "build", "-c", "Release", str(CHECK_PROJECT), "--nologo"],
        cwd=REPO,
        stdout=sys.stderr,
        check=True,
    )
    return CHECK_DLL


def run_check_cli(*args: str, strict: bool = False) -> dict:
    dll = ensure_check_built()
    cmd = ["dotnet", str(dll), *args]
    if strict:
        cmd.append("--strict")
    proc = subprocess.run(cmd, cwd=REPO, capture_output=True, text=True)
    if proc.returncode not in (0, 1):
        raise RuntimeError(f"BuildingCheck failed ({proc.returncode}): {proc.stderr.strip()}")
    if not proc.stdout.strip():
        raise RuntimeError(f"BuildingCheck produced no output: {proc.stderr.strip()}")
    return json.loads(proc.stdout)


def hex_to_rgb(h: str) -> tuple[int, int, int]:
    h = h.lstrip("#")
    if len(h) != 6:
        return (160, 160, 160)
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16))


def load_font(size: int) -> ImageFont.FreeTypeFont | ImageFont.ImageFont:
    for candidate in (
        "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
        "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
    ):
        if Path(candidate).is_file():
            return ImageFont.truetype(candidate, size)
    return ImageFont.load_default()


def render_ortho_boxes(
    boxes: list[dict],
    view: str,
    width_px: int,
    height_px: int,
    bounds: tuple[float, float, float],
    cutaway_axis: str | None = None,
    cutaway_max: float | None = None,
    extra_red_boxes: list[dict] | None = None,
    bg: tuple[int, int, int] = (24, 27, 34),
) -> Image.Image:
    """Fast depth-buffered orthographic / 3/4 isometric rasterizer over greedy boxes with warm/cool shading."""
    sx_m, sy_m, sz_m = bounds
    img = np.full((height_px, width_px, 3), bg, dtype=np.uint8)
    zbuf = np.full((height_px, width_px), -1e9, dtype=np.float32)

    all_boxes: list[tuple[dict, bool]] = [(b, False) for b in boxes]
    if extra_red_boxes:
        all_boxes.extend((b, True) for b in extra_red_boxes)

    # Projection setup: map world (x, y, z) -> (u, v, depth)
    if view == "iso":
        # 3/4 south-east architectural isometric view looking at the front (+Z) & east (+X)
        yaw = math.radians(-34.0)
        pitch = math.radians(24.0)
        cy, sy_ = math.cos(yaw), math.sin(yaw)
        cp, sp = math.cos(pitch), math.sin(pitch)
        cx0, cy0, cz0 = sx_m * 0.5, sy_m * 0.48, sz_m * 0.5

        def project_pt(x: float, y: float, z: float) -> tuple[float, float, float]:
            dx, dy, dz = x - cx0, y - cy0, z - cz0
            rx = dx * cy - dz * sy_
            rz = dx * sy_ + dz * cy
            ry = dy * cp - rz * sp
            depth = dy * sp + rz * cp
            return rx, ry, depth

        span = max(sx_m, sy_m, sz_m) * 1.38
        scale = min(width_px, height_px) * 0.88 / max(1e-3, span)
        ox = width_px * 0.5
        oy = height_px * 0.54

        # Exact per-pixel z-buffered 3/4 isometric rasterizer (zero painter's artifacts!)
        def raster_quad(pts3: list[tuple[float, float, float]], rgb_col: tuple[int, int, int]) -> None:
            proj = [project_pt(*p) for p in pts3]
            xs = [ox + p[0] * scale for p in proj]
            ys = [oy - p[1] * scale for p in proj]
            ds = [p[2] for p in proj]
            # Split quad into two triangles: (0,1,2) and (0,2,3)
            for i0, i1, i2 in ((0, 1, 2), (0, 2, 3)):
                x0_, y0_, d0_ = xs[i0], ys[i0], ds[i0]
                x1_, y1_, d1_ = xs[i1], ys[i1], ds[i1]
                x2_, y2_, d2_ = xs[i2], ys[i2], ds[i2]
                min_x = max(0, int(math.floor(min(x0_, x1_, x2_))))
                max_x = min(width_px - 1, int(math.ceil(max(x0_, x1_, x2_))))
                min_y = max(0, int(math.floor(min(y0_, y1_, y2_))))
                max_y = min(height_px - 1, int(math.ceil(max(y0_, y1_, y2_))))
                if min_x > max_x or min_y > max_y:
                    continue
                denom = (y1_ - y2_) * (x0_ - x2_) + (x2_ - x1_) * (y0_ - y2_)
                if abs(denom) < 1e-6:
                    continue
                inv_d = 1.0 / denom
                gx = np.arange(min_x, max_x + 1, dtype=np.float32) + 0.5
                gy = np.arange(min_y, max_y + 1, dtype=np.float32) + 0.5
                px, py = np.meshgrid(gx, gy)
                w0 = ((y1_ - y2_) * (px - x2_) + (x2_ - x1_) * (py - y2_)) * inv_d
                w1 = ((y2_ - y0_) * (px - x2_) + (x0_ - x2_) * (py - y2_)) * inv_d
                w2 = 1.0 - w0 - w1
                inside = (w0 >= -1e-4) & (w1 >= -1e-4) & (w2 >= -1e-4)
                if not np.any(inside):
                    continue
                depth = w0 * d0_ + w1 * d1_ + w2 * d2_
                sub_z = zbuf[min_y : max_y + 1, min_x : max_x + 1]
                hit = inside & (depth > sub_z)
                if np.any(hit):
                    sub_z[hit] = depth[hit]
                    img[min_y : max_y + 1, min_x : max_x + 1][hit] = rgb_col

        # Ground pad at y = -0.02 so building foundation sits cleanly on top
        raster_quad([(-0.6, -0.02, -0.6), (sx_m + 0.6, -0.02, -0.6), (sx_m + 0.6, -0.02, sz_m + 0.6), (-0.6, -0.02, sz_m + 0.6)], (40, 44, 52))

        for b, is_collapse in all_boxes:
            x0, y0, z0 = b["min"]
            x1, y1, z1 = b["max"]
            if cutaway_axis == "y" and cutaway_max is not None:
                if y0 >= cutaway_max:
                    continue
                y1 = min(y1, cutaway_max)
            elif cutaway_axis == "z" and cutaway_max is not None:
                if z0 >= cutaway_max:
                    continue
                z1 = min(z1, cutaway_max)
            rgb = (232, 72, 62) if is_collapse else hex_to_rgb(b["color"])

            def shade_col(factor: float) -> tuple[int, int, int]:
                return (
                    max(0, min(255, int(rgb[0] * factor))),
                    max(0, min(255, int(rgb[1] * factor))),
                    max(0, min(255, int(rgb[2] * factor))),
                )

            # +Z front face (sunlit warm), -X west face (visible from yaw=-34!), +X east face, +Y top face
            raster_quad([(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)], shade_col(1.04))
            raster_quad([(x0, y0, z0), (x0, y0, z1), (x0, y1, z1), (x0, y1, z0)], shade_col(0.76))
            raster_quad([(x1, y0, z0), (x1, y0, z1), (x1, y1, z1), (x1, y1, z0)], shade_col(0.82))
            raster_quad([(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)], shade_col(1.14))

        return Image.fromarray(img)

    # Orthographic elevations (front=+Z, back=-Z, right=+X, left=-X, top=+Y)
    if view == "front":
        u_span, v_span = sx_m, sy_m
    elif view == "back":
        u_span, v_span = sx_m, sy_m
    elif view in ("right", "left"):
        u_span, v_span = sz_m, sy_m
    else:  # top
        u_span, v_span = sx_m, sz_m

    scale = min((width_px - 24) / max(1e-3, u_span), (height_px - 28) / max(1e-3, v_span))
    ox = (width_px - u_span * scale) * 0.5
    oy_bottom = height_px - (height_px - v_span * scale) * 0.5

    for b, is_collapse in all_boxes:
        x0, y0, z0 = b["min"]
        x1, y1, z1 = b["max"]
        if cutaway_axis == "y" and cutaway_max is not None:
            if y0 >= cutaway_max:
                continue
            y1 = min(y1, cutaway_max)
        elif cutaway_axis == "z" and cutaway_max is not None:
            if z0 >= cutaway_max:
                continue
            z1 = min(z1, cutaway_max)

        if view == "front":
            u0, u1, v0, v1, depth, max_d = x0, x1, y0, y1, z1, sz_m
        elif view == "back":
            u0, u1, v0, v1, depth, max_d = sx_m - x1, sx_m - x0, y0, y1, -z0, sz_m
        elif view == "right":
            u0, u1, v0, v1, depth, max_d = sz_m - z1, sz_m - z0, y0, y1, x1, sx_m
        elif view == "left":
            u0, u1, v0, v1, depth, max_d = z0, z1, y0, y1, -x0, sx_m
        else:  # top
            u0, u1, v0, v1, depth, max_d = x0, x1, sz_m - z1, sz_m - z0, y1, sy_m

        px0 = max(0, int(math.floor(ox + u0 * scale)))
        px1 = min(width_px, int(math.ceil(ox + u1 * scale)))
        py0 = max(0, int(math.floor(oy_bottom - v1 * scale)))
        py1 = min(height_px, int(math.ceil(oy_bottom - v0 * scale)))
        if px0 >= px1 or py0 >= py1:
            continue

        # Subtle depth-based relief shading so recessed windows & overhanging eaves pop!
        norm_d = max(0.0, min(1.0, (depth if depth >= 0 else depth + max_d) / max(1e-3, max_d)))
        shade = 0.72 + 0.34 * norm_d
        rgb = (232, 72, 62) if is_collapse else hex_to_rgb(b["color"])
        col = np.array([min(255, int(rgb[0] * shade)), min(255, int(rgb[1] * shade)), min(255, int(rgb[2] * shade))], dtype=np.uint8)

        sub_z = zbuf[py0:py1, px0:px1]
        mask = depth > sub_z
        if np.any(mask):
            sub_z[mask] = depth
            img[py0:py1, px0:px1][mask] = col

    return Image.fromarray(img)


def render_building_sheet(
    building_id: str,
    out_path: Path,
    palette: str | None = None,
    variant: str | None = None,
    blast_spec: tuple[float, float, float, float] | None = None,
) -> Path:
    """Render a full 8-panel architectural proof sheet PNG:
    Front, Right, Back, Left, Top, Cutaway, 3-Ring LODs (Near/50 cm/2 m), and Blast Hole Simulation.
    """
    inspect_args = ["inspect", str(BUILDINGS_DIR), building_id, "--boxes"]
    if palette:
        inspect_args += ["--palette", palette]
    if variant:
        inspect_args += ["--variant", variant]
    data = run_check_cli(*inspect_args)
    boxes = data["boxes"]
    m = data["metrics"]
    bounds = (m["widthMetres"], m["heightMetres"], m["depthMetres"])

    lod_args = ["lod", str(BUILDINGS_DIR), building_id, "--boxes"]
    if palette:
        lod_args += ["--palette", palette]
    if variant:
        lod_args += ["--variant", variant]
    lod_data = run_check_cli(*lod_args)

    if blast_spec is None:
        bx, by, bz, br = bounds[0] * 0.5, bounds[1] * 0.55, bounds[2] * 0.85, min(2.0, bounds[0] * 0.28)
    else:
        bx, by, bz, br = blast_spec
    blast_args = ["blast", str(BUILDINGS_DIR), building_id, f"{bx:.2f}", f"{by:.2f}", f"{bz:.2f}", f"{br:.2f}", "--boxes"]
    if palette:
        blast_args += ["--palette", palette]
    if variant:
        blast_args += ["--variant", variant]
    blast_data = run_check_cli(*blast_args)

    pw, ph = 380, 300
    cols, rows = 4, 2
    header_h = 68
    sheet = Image.new("RGB", (pw * cols + 24, ph * rows + header_h + 24), (16, 18, 24))
    draw = ImageDraw.Draw(sheet)
    font_title = load_font(20)
    font_label = load_font(13)
    font_small = load_font(11)

    draw.text(
        (16, 12),
        f"{data['name']}  [{data['id']}]  ·  {m['cube']*100:.2f} cm  ·  palette: {data['palette']}",
        fill=(242, 236, 220),
        font=font_title,
    )
    draw.text(
        (16, 40),
        (
            f"{m['widthMetres']:.2f} × {m['depthMetres']:.2f} × {m['heightMetres']:.2f} m  |  "
            f"{m['solidCubes']:,} cubes  |  {m['greedyFaces']:,} greedy faces  |  "
            f"build {m['buildMs']:.1f} ms  |  Street of 20: {m['streetOf20']['solidCubes']:,} cubes, {m['streetOf20']['greedyFaces']:,} faces"
        ),
        fill=(176, 188, 206),
        font=font_small,
    )

    # Panel 7 composite: 3 LODs side by side
    lod_panel = Image.new("RGB", (pw, ph), (24, 27, 34))
    ldraw = ImageDraw.Draw(lod_panel)
    sub_w = pw // 3
    for i, ring in enumerate(lod_data["rings"]):
        sub = render_ortho_boxes(ring["boxes"], "iso", sub_w - 4, ph - 48, bounds)
        lod_panel.paste(sub, (i * sub_w + 2, 26))
        ldraw.text(
            (i * sub_w + 8, ph - 20),
            f"{ring['ring']} {ring['cube']*100:g}cm {ring['silhouetteRetention']*100:.0f}%",
            fill=(206, 214, 228),
            font=font_small,
        )

    front_side = (data.get("meta") or {}).get("front", "south")
    front_view = {"south": "front", "north": "back", "east": "right", "west": "left"}.get(front_side, "front")
    side_view = "front" if front_view in ("left", "right") else "right"
    back_view = {"front": "back", "back": "front", "left": "right", "right": "left"}[front_view]

    panels: list[tuple[str, Image.Image]] = [
        ("3/4 Isometric (Exterior)", render_ortho_boxes(boxes, "iso", pw, ph, bounds)),
        (f"Front Elevation ({front_side})", render_ortho_boxes(boxes, front_view, pw, ph, bounds)),
        ("Side Elevation", render_ortho_boxes(boxes, side_view, pw, ph, bounds)),
        ("Back Elevation", render_ortho_boxes(boxes, back_view, pw, ph, bounds)),
        ("Top Plan (+Y)", render_ortho_boxes(boxes, "top", pw, ph, bounds)),
        ("Interior Cutaway", render_ortho_boxes(boxes, "iso", pw, ph, bounds, cutaway_axis="z", cutaway_max=bounds[2] * 0.56)),
        ("Distance LODs (Near / 50 cm / 2 m)", lod_panel),
        (
            f"Blast (r={br:.1f}m): {blast_data['removedByBlast']:,} cut, {blast_data['unsupportedCollapseCubes']:,} fall, {blast_data['roofShelterFraction']*100:.0f}% roof",
            render_ortho_boxes(
                blast_data["supportedBoxes"],
                "iso",
                pw,
                ph,
                bounds,
                extra_red_boxes=blast_data["unsupportedBoxes"],
            ),
        ),
    ]

    for idx, (label, panel_img) in enumerate(panels):
        c = idx % cols
        r = idx // cols
        x = 12 + c * pw
        y = header_h + 12 + r * ph
        sheet.paste(panel_img, (x, y))
        draw.rectangle([x, y, x + pw - 2, y + ph - 2], outline=(52, 58, 72), width=1)
        draw.rectangle([x + 1, y + 1, x + pw - 3, y + 23], fill=(18, 20, 26))
        draw.text((x + 8, y + 5), label, fill=(228, 224, 212), font=font_label)

    out_path.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out_path)
    return out_path


def render_comparison_sheet(out_path: Path, palette: str = "redgate") -> Path:
    """Guideline 4 & Order 2: 12.5 cm vs 6.25 cm side-by-side comparison proof sheet with full cost breakdown."""
    cmp_data = run_check_cli("compare", str(BUILDINGS_DIR), "--palette", palette)
    d125 = run_check_cli("inspect", str(BUILDINGS_DIR), "townhouse_125", "--palette", palette, "--boxes")
    d0625 = run_check_cli("inspect", str(BUILDINGS_DIR), "townhouse_0625", "--palette", palette, "--boxes")

    m125, m0625 = d125["metrics"], d0625["metrics"]
    b125 = (m125["widthMetres"], m125["heightMetres"], m125["depthMetres"])
    b0625 = (m0625["widthMetres"], m0625["heightMetres"], m0625["depthMetres"])

    pw, ph = 580, 360
    header_h, footer_h = 74, 154
    sheet = Image.new("RGB", (pw * 2 + 36, ph * 2 + header_h + footer_h), (16, 18, 24))
    draw = ImageDraw.Draw(sheet)
    font_title = load_font(20)
    font_h = load_font(14)
    font_body = load_font(12)

    draw.text((18, 14), f"Chaos Buildings — Cube Size Decision: 12.5 cm vs 6.25 cm (palette: {palette})", fill=(244, 238, 222), font=font_title)
    draw.text((18, 44), "Same 7.5 × 7.0 × 8.0 m hollow 2-storey town house with interior floors, climbable stairs, doors & spots", fill=(176, 188, 206), font=font_body)

    panels = [
        ("12.5 cm (in land's Ring 0 + 6.25 cm relief) — 3/4 View", render_ortho_boxes(d125["boxes"], "iso", pw, ph, b125)),
        ("6.25 cm (dedicated session + 3.125 cm relief) — 3/4 View", render_ortho_boxes(d0625["boxes"], "iso", pw, ph, b0625)),
        ("12.5 cm — Front Elevation & Interior Cutaway", _split_pair(
            render_ortho_boxes(d125["boxes"], "front", pw // 2, ph, b125),
            render_ortho_boxes(d125["boxes"], "iso", pw // 2, ph, b125, cutaway_axis="z", cutaway_max=b125[2] * 0.56),
        )),
        ("6.25 cm — Front Elevation & Interior Cutaway", _split_pair(
            render_ortho_boxes(d0625["boxes"], "front", pw // 2, ph, b0625),
            render_ortho_boxes(d0625["boxes"], "iso", pw // 2, ph, b0625, cutaway_axis="z", cutaway_max=b0625[2] * 0.56),
        )),
    ]

    for idx, (label, pimg) in enumerate(panels):
        c, r = idx % 2, idx // 2
        x = 12 + c * (pw + 12)
        y = header_h + r * (ph + 10)
        sheet.paste(pimg, (x, y))
        draw.rectangle([x, y, x + pw - 1, y + ph - 1], outline=(58, 66, 82), width=1)
        draw.rectangle([x + 1, y + 1, x + pw - 2, y + 26], fill=(18, 20, 26))
        draw.text((x + 8, y + 5), label, fill=(235, 228, 214), font=font_h)

    fy = header_h + 2 * (ph + 10) + 6
    draw.rectangle([12, fy, pw * 2 + 24, fy + footer_h - 18], fill=(22, 26, 34), outline=(58, 66, 82))
    s20 = cmp_data["streetOf20"]
    lines = [
        f"MEASURED COST COMPARISON (1 house & Street of 20 across 5 variants):",
        f"  12.5 cm (Ring 0):  1 house = {m125['solidCubes']:>9,} cubes | {m125['greedyFaces']:>6,} greedy faces | {m125['buildMs']:>5.1f} ms   ||   Street of 20 = {s20['scale125']['solidCubes']:>10,} cubes | {s20['scale125']['greedyFaces']:>7,} faces",
        f"  6.25 cm (Session): 1 house = {m0625['solidCubes']:>9,} cubes | {m0625['greedyFaces']:>6,} greedy faces | {m0625['buildMs']:>5.1f} ms   ||   Street of 20 = {s20['scale0625']['solidCubes']:>10,} cubes | {s20['scale0625']['greedyFaces']:>7,} faces",
        f"  Ratio (6.25 / 12.5): {cmp_data['cubeRatio']:.2f}x solid cubes, {cmp_data['faceRatio']:.2f}x greedy faces. Run both streets in game to time the live build.",
        f"  In-game commands: `chaos.compare {palette}` (side-by-side)  ·  `chaos.street 125 poor_quarter rich_quarter 20`  ·  `chaos.street 0625 poor_quarter rich_quarter 20`",
    ]
    for i, line in enumerate(lines):
        draw.text((22, fy + 10 + i * 24), line, fill=(240, 232, 210) if i == 0 else (196, 208, 224), font=font_h if i == 0 else font_body)

    out_path.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out_path)
    return out_path


def render_street_variants_sheet(out_path: Path, scale: str = "0625", pal_a: str = "poor_quarter", pal_b: str = "rich_quarter") -> Path:
    """Order 3: Render all 5 parametric house variants across 2 town palettes side by side."""
    base_id = "townhouse_0625" if scale in ("0625", "6.25", "fine") else "townhouse_125"
    variants = ["narrow", "standard", "cottage_one", "tall", "wide_merchant"]
    palettes = [pal_a, pal_b]

    pw, ph = 300, 260
    header_h = 64
    sheet = Image.new("RGB", (pw * len(variants) + 24, ph * 2 + header_h + 24), (16, 18, 24))
    draw = ImageDraw.Draw(sheet)
    font_title = load_font(20)
    font_label = load_font(12)

    draw.text(
        (16, 14),
        f"5 Parametric House Variants × 2 Town Palettes ({base_id}: {pal_a} vs {pal_b})",
        fill=(244, 238, 222),
        font=font_title,
    )
    draw.text(
        (16, 40),
        "One building recipe varying width, storeys, roof shape (gable/hip/stepped), and window bay pattern by numbers",
        fill=(176, 188, 206),
        font=font_label,
    )

    for r, pal in enumerate(palettes):
        for c, var in enumerate(variants):
            data = run_check_cli("inspect", str(BUILDINGS_DIR), base_id, "--palette", pal, "--variant", var, "--boxes")
            m = data["metrics"]
            bounds = (m["widthMetres"], m["heightMetres"], m["depthMetres"])
            pimg = render_ortho_boxes(data["boxes"], "iso", pw, ph, bounds)
            x = 12 + c * pw
            y = header_h + 12 + r * ph
            sheet.paste(pimg, (x, y))
            draw.rectangle([x, y, x + pw - 2, y + ph - 2], outline=(52, 58, 72), width=1)
            draw.rectangle([x + 1, y + 1, x + pw - 3, y + 22], fill=(18, 20, 26))
            draw.text((x + 6, y + 4), f"{var} · {pal} ({m['solidCubes']:,} cubes)", fill=(230, 224, 210), font=font_label)

    out_path.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out_path)
    return out_path


def _split_pair(left: Image.Image, right: Image.Image) -> Image.Image:
    out = Image.new("RGB", (left.width + right.width, max(left.height, right.height)), (24, 27, 34))
    out.paste(left, (0, 0))
    out.paste(right, (left.width, 0))
    return out


def cottage_forms() -> dict:
    path = BUILDINGS_DIR / "rules" / "cottages.json"
    return json.loads(path.read_text(encoding="utf-8"))["homes"] if path.is_file() else {}


def cmd_list(_args: argparse.Namespace) -> int:
    palettes = json.loads((BUILDINGS_DIR / "palettes.json").read_text(encoding="utf-8"))
    print("Palettes:", ", ".join(palettes["palettes"].keys()))
    for path in sorted(BUILDINGS_DIR.glob("*.json")):
        if path.name in ("palettes.json", "surfaces.json"):
            continue
        data = json.loads(path.read_text(encoding="utf-8"))
        chaos = data.get("chaos", {})
        variants = list((chaos.get("parametric") or {}).get("variants", {}).keys())
        print(
            f"  {data['id']:20s} cube={data.get('cube', 0.125):<6g} size={data['size']} "
            f"kind={chaos.get('kind', '-'):10s} front={chaos.get('front', '-'):6s} "
            f"doors={len(chaos.get('doors', []))} spots={len(chaos.get('spots', []))} "
            f"variants={variants}"
        )
    for key, form in cottage_forms().items():
        print(f"  {key:20s} cottage={form['name']} household={form['household']}")
    return 0


def cmd_check(args: argparse.Namespace) -> int:
    path = BUILDINGS_DIR / f"{args.id}.json"
    if args.id and not path.is_file() and args.id in cottage_forms():
        res = run_check_cli("cottage", str(BUILDINGS_DIR), "--id", args.id)
    else:
        extra = [args.id, str(path)] if args.id else []
        res = run_check_cli("check", str(BUILDINGS_DIR), *extra)
    print(json.dumps(res, indent=2))
    return 0 if res.get("ok") else 1


def cmd_inspect(args: argparse.Namespace) -> int:
    cmd = ["inspect", str(BUILDINGS_DIR), args.id]
    if args.palette:
        cmd += ["--palette", args.palette]
    if args.variant:
        cmd += ["--variant", args.variant]
    if args.lod:
        cmd += ["--lod", args.lod]
    res = run_check_cli(*cmd)
    print(json.dumps(res, indent=2))
    return 0


def cmd_compare(args: argparse.Namespace) -> int:
    cmd = ["compare", str(BUILDINGS_DIR)]
    if args.palette:
        cmd += ["--palette", args.palette]
    res = run_check_cli(*cmd)
    print(json.dumps(res, indent=2))
    return 0


def cmd_blast(args: argparse.Namespace) -> int:
    cmd = ["blast", str(BUILDINGS_DIR), args.id, str(args.x), str(args.y), str(args.z), str(args.radius)]
    if args.palette:
        cmd += ["--palette", args.palette]
    res = run_check_cli(*cmd)
    print(json.dumps(res, indent=2))
    return 0


def cmd_set_meta(args: argparse.Namespace) -> int:
    path = BUILDINGS_DIR / f"{args.id}.json"
    if not path.is_file():
        print(f"Building not found: {path}", file=sys.stderr)
        return 2
    raw = path.read_text(encoding="utf-8")
    before_sha = hashlib.sha256(raw.encode("utf-8")).hexdigest()
    data = json.loads(raw)
    chaos = data.setdefault("chaos", {})
    if args.palette:
        chaos["palette"] = args.palette
    if args.front:
        chaos["front"] = args.front
    if args.block_metres is not None:
        chaos["blockMetres"] = args.block_metres

    candidate_text = json.dumps(data, indent=2) + "\n"
    with tempfile.NamedTemporaryFile("w", suffix=".json", delete=False, encoding="utf-8") as tmp:
        tmp.write(candidate_text)
        tmp_path = Path(tmp.name)
    try:
        report = run_check_cli("check", str(BUILDINGS_DIR), args.id, str(tmp_path))
        if not report.get("ok"):
            print("Refused by BuildingCheck:", json.dumps(report["problems"], indent=2), file=sys.stderr)
            return 1
        current_sha = hashlib.sha256(path.read_text(encoding="utf-8").encode("utf-8")).hexdigest()
        if current_sha != before_sha:
            print("Refused: file changed on disk meanwhile.", file=sys.stderr)
            return 1
        path.write_text(candidate_text, encoding="utf-8")
        print(f"Saved {path.relative_to(REPO)} (BuildingCheck passed).")
        return 0
    finally:
        tmp_path.unlink(missing_ok=True)


def main() -> int:
    parser = argparse.ArgumentParser(description="Chaos Buildings CLI & proof-sheet renderer")
    sub = parser.add_subparsers(dest="cmd", required=True)

    sub.add_parser("list").set_defaults(func=cmd_list)

    p_chk = sub.add_parser("check")
    p_chk.add_argument("id", nargs="?")
    p_chk.set_defaults(func=cmd_check)

    p_ins = sub.add_parser("inspect")
    p_ins.add_argument("id")
    p_ins.add_argument("--palette")
    p_ins.add_argument("--variant")
    p_ins.add_argument("--lod", choices=["near", "mid", "far"])
    p_ins.set_defaults(func=cmd_inspect)

    p_cmp = sub.add_parser("compare")
    p_cmp.add_argument("--palette", default="redgate")
    p_cmp.set_defaults(func=cmd_compare)

    p_bl = sub.add_parser("blast")
    p_bl.add_argument("id")
    p_bl.add_argument("x", type=float)
    p_bl.add_argument("y", type=float)
    p_bl.add_argument("z", type=float)
    p_bl.add_argument("radius", type=float)
    p_bl.add_argument("--palette")
    p_bl.set_defaults(func=cmd_blast)

    p_meta = sub.add_parser("set-meta")
    p_meta.add_argument("id")
    p_meta.add_argument("--palette")
    p_meta.add_argument("--front")
    p_meta.add_argument("--block-metres", type=float)
    p_meta.set_defaults(func=cmd_set_meta)

    p_sheet = sub.add_parser("render-sheet")
    p_sheet.add_argument("id")
    p_sheet.add_argument("--palette")
    p_sheet.add_argument("--variant")
    p_sheet.add_argument("--blast", help="x,y,z,radius in metres")
    p_sheet.add_argument("--out", required=True)
    p_sheet.set_defaults(func=lambda a: (
        render_building_sheet(
            a.id,
            Path(a.out),
            a.palette,
            a.variant,
            tuple(float(v) for v in a.blast.split(",")) if a.blast else None,
        ),
        print(f"Wrote {a.out}"),
        0,
    )[-1])

    p_rcmp = sub.add_parser("render-compare")
    p_rcmp.add_argument("--palette", default="redgate")
    p_rcmp.add_argument("--out", required=True)
    p_rcmp.set_defaults(func=lambda a: (render_comparison_sheet(Path(a.out), a.palette), print(f"Wrote {a.out}"), 0)[-1])

    p_rst = sub.add_parser("render-street")
    p_rst.add_argument("--scale", default="0625")
    p_rst.add_argument("--palette-a", default="poor_quarter")
    p_rst.add_argument("--palette-b", default="rich_quarter")
    p_rst.add_argument("--out", required=True)
    p_rst.set_defaults(func=lambda a: (render_street_variants_sheet(Path(a.out), a.scale, a.palette_a, a.palette_b), print(f"Wrote {a.out}"), 0)[-1])

    args = parser.parse_args()
    return args.func(args)


if __name__ == "__main__":
    raise SystemExit(main())
