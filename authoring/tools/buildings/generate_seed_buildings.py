#!/usr/bin/env python3
"""Generate Chaos seed building files (voxel_model + chaos metadata) in content/buildings/.

Produces:
  - content/buildings/redgate_granary.json  (12.5 cm, exact cube parity with ChaosStructures.AppendRedgate)
  - content/buildings/townhouse_125.json    (12.5 cm, hollow 2-storey 19th-century town house)
  - content/buildings/townhouse_0625.json   (6.25 cm, matching town house at 2x linear / 8x cube density)

Every generated file is a valid Asset Studio Voxel Lab `voxel_model` referencing `surfaces.json`
(`chaos_roles`) so it opens directly in Voxel Lab and passes both `studio voxel validate` and
Chaos's `BuildingCheck`.
"""

from __future__ import annotations

import json
from pathlib import Path

REPO = Path(__file__).resolve().parents[3]
OUT_DIR = REPO / "content" / "buildings"


class Grid:
    """3D cube grid indexed by (x=east, y=up, z=south)."""

    def __init__(self, sx: int, sy: int, sz: int):
        self.sx = sx
        self.sy = sy
        self.sz = sz
        self.cells = [[["." for _ in range(sx)] for _ in range(sz)] for _ in range(sy)]

    def set(self, x: int, y: int, z: int, mark: str) -> None:
        if 0 <= x < self.sx and 0 <= y < self.sy and 0 <= z < self.sz:
            self.cells[y][z][x] = mark

    def box(self, x0: int, y0: int, z0: int, x1: int, y1: int, z1: int, mark: str) -> None:
        """Fill half-open box [x0, x1) x [y0, y1) x [z0, z1)."""
        for y in range(max(0, y0), min(self.sy, y1)):
            plane = self.cells[y]
            for z in range(max(0, z0), min(self.sz, z1)):
                row = plane[z]
                for x in range(max(0, x0), min(self.sx, x1)):
                    row[x] = mark

    def to_rle_layers(self) -> list[dict]:
        """Encode y=0..sy-1 as RLE voxel_model layers (rows north->south, chars west->east)."""
        layers: list[dict] = []
        for y in range(self.sy):
            rows = ["".join(self.cells[y][z]) for z in range(self.sz)]
            if layers and layers[-1]["rows"] == rows:
                layers[-1]["times"] = layers[-1].get("times", 1) + 1
            else:
                layers.append({"rows": rows})
        return layers


def build_redgate_granary() -> dict:
    """Exact 12.5 cm cube parity with Redgate Granary in ChaosStructures.AppendRedgate.

    Redgate-local anchor: (5.75, 0, -9.25), size: 9.5 m x 10.5 m x 4.125 m = 76 x 84 x 33 cubes.
    """
    sx, sy, sz = 76, 33, 84
    g = Grid(sx, sy, sz)

    # 1. West wall north of doorway: x=[6, 6.375] -> [2, 5), y=[0, 3.25] -> [0, 26), z=[-9, -5.5] -> [2, 30)
    g.box(2, 0, 2, 5, 26, 30, "w")
    # 2. West wall south of doorway: z=[-2.5, 1] -> [54, 82)
    g.box(2, 0, 54, 5, 26, 82, "w")
    # 3. West wall lintel over doorway: y=[2.375, 3.25] -> [19, 26), z=[-5.5, -2.5] -> [30, 54)
    g.box(2, 19, 30, 5, 26, 54, "w")
    # 4. North wall: x=[6.375, 15] -> [5, 74), z=[-9, -8.625] -> [2, 5)
    g.box(5, 0, 2, 74, 26, 5, "w")
    # 5. South wall: x=[6.375, 15] -> [5, 74), z=[0.625, 1] -> [79, 82)
    g.box(5, 0, 79, 74, 26, 82, "w")
    # 6. East wall: x=[14.625, 15] -> [71, 74), z=[-8.625, 0.625] -> [5, 79)
    g.box(71, 0, 5, 74, 26, 79, "w")
    # 7. Timber eave collar: x=[5.75, 15.25] -> [0, 76), y=[3.25, 3.625] -> [26, 29), z=[-9.25, 1.25] -> [0, 84)
    g.box(0, 26, 0, 76, 29, 84, "t")
    # 8. Upper slate roof: x=[6.75, 14.25] -> [8, 68), y=[3.625, 4.125] -> [29, 33), z=[-8.5, 0.5] -> [6, 78)
    g.box(8, 29, 6, 68, 33, 78, "r")
    # 9. Interior wooden trade crate: x=[13.0, 14.375] -> [58, 69), y=[0, 1.125] -> [0, 9), z=[-2.25, -0.375] -> [56, 71)
    g.box(58, 0, 56, 69, 9, 71, "c")

    return {
        "type": "voxel_model",
        "id": "redgate_granary",
        "name": "Redgate Granary",
        "surfaces": "chaos_roles",
        "surfaces_file": "surfaces.json",
        "cube": 0.125,
        "size": [sx, sz, sy],
        "min": [0, 0, 0],
        "legend": {
            "w": "wall",
            "t": "trim",
            "r": "roof",
            "c": "crate",
        },
        "layers": g.to_rle_layers(),
        "chaos": {
            "schema": "chaos-building/1",
            "kind": "granary",
            "description": "Redgate's stone-and-plaster grain storehouse facing west onto the market square.",
            "plot": [9.5, 10.5],
            "front": "west",
            "palette": "redgate",
            "blockMetres": 16.0,
            "hollow": True,
            "storeys": [
                {"id": "ground", "name": "Grain Hall", "y": 0, "height": 26}
            ],
            "doors": [
                {
                    "id": "west_wagon_arch",
                    "name": "West Loading Doorway",
                    "kind": "gate",
                    "side": "west",
                    "at": [2, 0, 30],
                    "width": 24,
                    "height": 19,
                    "doorstep": [-4, 0, 42],
                }
            ],
            "rooms": [
                {
                    "id": "grain_hall",
                    "name": "Grain Hall",
                    "storey": "ground",
                    "min": [5, 0, 5],
                    "max": [71, 26, 79],
                }
            ],
            "spots": [
                {
                    "id": "granary_keeper_post",
                    "name": "Grain Bin Tally Post",
                    "goodFor": "work",
                    "forWhom": "keeper",
                    "storey": "ground",
                    "at": [36, 0, 42],
                    "facing": "west",
                    "indoor": True,
                },
                {
                    "id": "granary_unload_apron",
                    "name": "Wagon Unload Apron",
                    "goodFor": "unload",
                    "forWhom": "wagon",
                    "storey": "ground",
                    "at": [-6, 0, 42],
                    "facing": "east",
                    "indoor": False,
                },
            ],
        },
    }


def build_townhouse(scale: int) -> dict:
    """Build the same 7.5 m x 7.0 m x 8.0 m 19th-century fantasy town house at scale=1 (12.5 cm) or scale=2 (6.25 cm).

    Axes in voxel_model grid:
      X (east):  0 .. 60*scale (7.5 m)
      Z (south): 0 .. 56*scale (7.0 m), front faces south (+Z) onto the street!
      Y (up):    0 .. 64*scale (8.0 m)
    """
    s = scale
    cube = 0.125 / s
    sx, sy, sz = 60 * s, 64 * s, 56 * s
    g = Grid(sx, sy, sz)

    # Footprint of main body inside eaves overhang:
    # X: [6*s .. 54*s) -> 48*s cubes = 6.0 m wide (plus 0.75 m overhang/chimney margins)
    # Z: [6*s .. 48*s) -> 42*s cubes = 5.25 m deep (front face at z = 48*s - 1, yard/street porch in front)
    bx0, bx1 = 6 * s, 54 * s
    bz0, bz1 = 6 * s, 48 * s
    wt = 3 * s  # 37.5 cm thick solid outer walls (3 cubes at 12.5 cm, 6 cubes at 6.25 cm)

    ground_top = 24 * s  # 3.0 m ground storey height
    upper_top = 42 * s   # 5.25 m eaves height
    ridge_y = 60 * s     # 7.5 m roof ridge height

    # 1. Ground floor slab (hollow interior floor at y = [0, 1*s))
    g.box(bx0, 0, bz0, bx1, 1 * s, bz1, "f")

    # 2. Ground storey stone plinth (y = [0, 5*s)) and main walls (y = [5*s, ground_top))
    # Outer shell only (hollow interior!)
    for y in range(0, ground_top):
        mat = "p" if y < 5 * s else "w"
        # North wall
        g.box(bx0, y, bz0, bx1, y + 1, bz0 + wt, mat)
        # South (front) wall
        g.box(bx0, y, bz1 - wt, bx1, y + 1, bz1, mat)
        # West wall
        g.box(bx0, y, bz0 + wt, bx0 + wt, y + 1, bz1 - wt, mat)
        # East wall
        g.box(bx1 - wt, y, bz0 + wt, bx1, y + 1, bz1 - wt, mat)

    # 3. Proud stone plinth lip & alternating dressed corner quoins
    g.box(bx0 - 1, 0, bz0 - 1, bx1 + 1, 4 * s, bz0, "p")
    g.box(bx0 - 1, 0, bz1, bx1 + 1, 4 * s, bz1 + 1, "p")
    g.box(bx0 - 1, 0, bz0, bx0, 4 * s, bz1, "p")
    g.box(bx1, 0, bz0, bx1 + 1, 4 * s, bz1, "p")
    # Water-table stone cap at top of plinth
    g.box(bx0 - 1, 4 * s, bz0 - 1, bx1 + 1, 5 * s, bz0, "q")
    g.box(bx0 - 1, 4 * s, bz1, bx1 + 1, 5 * s, bz1 + 1, "q")
    g.box(bx0 - 1, 4 * s, bz0, bx0, 5 * s, bz1, "q")
    g.box(bx1, 4 * s, bz0, bx1 + 1, 5 * s, bz1, "q")

    # Alternating proud corner quoins on all 4 corners (y = 5*s .. ground_top - 1*s)
    band_h = 3 * s
    for band in range(6):
        y0 = 5 * s + band * band_h
        y1 = min(y0 + band_h, ground_top - 1 * s)
        long_x = (band % 2 == 0)
        lx = (4 if long_x else 2) * s
        lz = (2 if long_x else 4) * s
        # NW, NE, SW, SE
        g.box(bx0 - 1, y0, bz0 - 1, bx0 + lx, y1, bz0, "q")
        g.box(bx0 - 1, y0, bz0, bx0, y1, bz0 + lz, "q")
        g.box(bx1 - lx, y0, bz0 - 1, bx1 + 1, y1, bz0, "q")
        g.box(bx1, y0, bz0, bx1 + 1, y1, bz0 + lz, "q")
        g.box(bx0 - 1, y0, bz1, bx0 + lx, y1, bz1 + 1, "q")
        g.box(bx0 - 1, y0, bz1 - lz, bx0, y1, bz1, "q")
        g.box(bx1 - lx, y0, bz1, bx1 + 1, y1, bz1 + 1, "q")
        g.box(bx1, y0, bz1 - lz, bx1 + 1, y1, bz1, "q")

    # 4. Upper floor slab at y = [ground_top - 2*s, ground_top) with stairwell cutout!
    # Interior is X: [bx0+wt .. bx1-wt) = [9*s .. 51*s), Z: [bz0+wt .. bz1-wt) = [9*s .. 45*s)
    g.box(bx0 + wt, ground_top - 2 * s, bz0 + wt, bx1 - wt, ground_top, bz1 - wt, "f")
    # Stairwell along north-west interior wall: X: [9*s .. 35*s), Z: [9*s .. 17*s)
    stair_x0, stair_x1 = bx0 + wt, bx0 + wt + 26 * s
    stair_z0, stair_z1 = bz0 + wt, bz0 + wt + 8 * s
    g.box(stair_x0, ground_top - 2 * s, stair_z0, stair_x1, ground_top, stair_z1, ".")

    # Climbable interior wooden staircase rising east from x=11*s (y=1*s) to x=34*s (y=24*s)
    # Every step rises 1 cube per 1 cube run (12.5 cm step at s=1, 6.25 cm step at s=2).
    total_rise = ground_top - 1 * s  # 23*s cubes
    for step in range(total_rise):
        sx_pos = (bx0 + wt + 2 * s) + step
        sy_pos = 1 * s + step
        # Tread thickness 2*s so underside looks solid like timber stringers
        g.box(sx_pos, max(1 * s, sy_pos - 2 * s), stair_z0, sx_pos + 1, sy_pos + 1, stair_z1, "a")
    # Stair balustrade / handrail post at top landing
    g.box(stair_x0, ground_top, stair_z1, stair_x1, ground_top + 6 * s, stair_z1 + 1 * s, "t")
    if s == 2:
        # Carve balusters at 6.25 cm for fine detail
        for rx in range(stair_x0 + 2, stair_x1 - 2, 4):
            g.box(rx, ground_top + 1, stair_z1, rx + 2, ground_top + 10, stair_z1 + 2, ".")

    # 5. Jettied half-timbered upper storey (projects 1*s proud on front & back, flushed with gable beams)
    jx0, jx1 = bx0 - 1 * s, bx1 + 1 * s
    jz0, jz1 = bz0 - 1 * s, bz1 + 1 * s

    # Bressummer jetty beam + corbel brackets along front & back
    for cx in range(bx0 + 3 * s, bx1 - 2 * s, 8 * s):
        g.box(cx, ground_top - 3 * s, bz1, cx + 2 * s, ground_top - 1 * s, bz1 + 1 * s, "b")
        g.box(cx, ground_top - 3 * s, bz0 - 1 * s, cx + 2 * s, ground_top - 1 * s, bz0, "b")
        if s == 2:
            # Extra stepped corbel tooth at 6.25 cm
            g.box(cx, ground_top - 4 * s, bz1, cx + 2 * s, ground_top - 3 * s, bz1 + 1, "b")
            g.box(cx, ground_top - 4 * s, bz0 - 1, cx + 2 * s, ground_top - 3 * s, bz0, "b")

    # Continuous bressummer beam collar
    g.box(jx0, ground_top - 1 * s, jz0, jx1, ground_top + 1 * s, jz0 + wt, "b")
    g.box(jx0, ground_top - 1 * s, jz1 - wt, jx1, ground_top + 1 * s, jz1, "b")
    g.box(jx0, ground_top - 1 * s, jz0 + wt, jx0 + wt, ground_top + 1 * s, jz1 - wt, "b")
    g.box(jx1 - wt, ground_top - 1 * s, jz0 + wt, jx1, ground_top + 1 * s, jz1 - wt, "b")

    # Upper storey walls (plaster recessed 1 cube behind proud oak timber studs!)
    ux0, ux1 = jx0 + 1, jx1 - 1
    uz0, uz1 = jz0 + 1, jz1 - 1
    uwt = max(2, wt - 1)
    g.box(ux0, ground_top + 1 * s, uz0, ux1, upper_top, uz0 + uwt, "u")
    g.box(ux0, ground_top + 1 * s, uz1 - uwt, ux1, upper_top, uz1, "u")
    g.box(ux0, ground_top + 1 * s, uz0 + uwt, ux0 + uwt, upper_top, uz1 - uwt, "u")
    g.box(ux1 - uwt, ground_top + 1 * s, uz0 + uwt, ux1, upper_top, uz1 - uwt, "u")

    # Top eaves timber wall plate
    g.box(jx0, upper_top - 2 * s, jz0, jx1, upper_top, jz0 + wt, "b")
    g.box(jx0, upper_top - 2 * s, jz1 - wt, jx1, upper_top, jz1, "b")
    g.box(jx0, upper_top - 2 * s, jz0 + wt, jx0 + wt, upper_top, jz1 - wt, "b")
    g.box(jx1 - wt, upper_top - 2 * s, jz0 + wt, jx1, upper_top, jz1 - wt, "b")

    # Vertical oak bay studs on front & back walls + horizontal mid-rail
    stud_xs = [jx0, bx0 + 12 * s, bx0 + 24 * s - 1 * s, bx0 + 36 * s, jx1 - 2 * s]
    for sx_stud in stud_xs:
        g.box(sx_stud, ground_top + 1 * s, jz1 - 2 * s, sx_stud + 2 * s, upper_top, jz1, "t")
        g.box(sx_stud, ground_top + 1 * s, jz0, sx_stud + 2 * s, upper_top, jz0 + 2 * s, "t")
    mid_y = ground_top + 8 * s
    g.box(jx0, mid_y, jz1 - 1 * s, jx1, mid_y + 1 * s, jz1, "t")
    g.box(jx0, mid_y, jz0, jx1, mid_y + 1 * s, jz0 + 1 * s, "t")

    # Side studs on west & east walls
    for sz_stud in [jz0, bz0 + 14 * s, bz0 + 28 * s, jz1 - 2 * s]:
        g.box(jx0, ground_top + 1 * s, sz_stud, jx0 + 2 * s, upper_top, sz_stud + 2 * s, "t")
        g.box(jx1 - 2 * s, ground_top + 1 * s, sz_stud, jx1, upper_top, sz_stud + 2 * s, "t")
    g.box(jx0, mid_y, jz0, jx0 + 1 * s, mid_y + 1 * s, jz1, "t")
    g.box(jx1 - 1 * s, mid_y, jz0, jx1, mid_y + 1 * s, jz1, "t")

    # Diagonal oak corner braces on upper front & back (extra crisp at 6.25 cm, clean stepped at 12.5 cm)
    brace_len = 6 * s
    for i in range(brace_len):
        # Front left & right
        g.box(jx0 + 2 * s + i, ground_top + 1 * s + i, jz1 - 1 * s, jx0 + 3 * s + i, ground_top + 2 * s + i, jz1, "t")
        g.box(jx1 - 3 * s - i, ground_top + 1 * s + i, jz1 - 1 * s, jx1 - 2 * s - i, ground_top + 2 * s + i, jz1, "t")

    # 6. Attic ceiling joists / floor plate at upper_top - 1*s (keeps upper room sheltered even under roof pitch)
    g.box(ux0 + uwt, upper_top - 1 * s, uz0 + uwt, ux1 - uwt, upper_top, uz1 - uwt, "f")

    # 7. Gable walls on west (-X) and east (+X) rising from upper_top to ridge_y
    z_mid = (jz0 + jz1) // 2
    half_span = (jz1 - jz0) // 2
    roof_rise = ridge_y - upper_top
    for dy in range(roof_rise):
        y = upper_top + dy
        span = int(round(half_span * (1.0 - dy / max(1, roof_rise))))
        if span <= 0:
            break
        z_a = z_mid - span
        z_b = z_mid + span
        g.box(ux0, y, z_a, ux0 + uwt, y + 1, z_b, "u")
        g.box(ux1 - uwt, y, z_a, ux1, y + 1, z_b, "u")
        # King post & collar beam proud on gables
        g.box(jx0, y, z_mid - 1 * s, jx0 + 1 * s, y + 1, z_mid + 1 * s, "t")
        g.box(jx1 - 1 * s, y, z_mid - 1 * s, jx1, y + 1, z_mid + 1 * s, "t")
        if abs(dy - roof_rise // 2) < 1 * s:
            g.box(jx0, y, z_a, jx0 + 1 * s, y + 1, z_b, "t")
            g.box(jx1 - 1 * s, y, z_a, jx1, y + 1, z_b, "t")

    # 8. Steep pitched roof with generous eaves & gable overhang, exposed rafter tails & bargeboards
    rx0, rx1 = bx0 - 4 * s, bx1 + 4 * s
    eave_reach = half_span + 4 * s
    roof_thick = 2 * s
    for step in range(eave_reach + 1):
        # Rise smoothly from upper_top - 3*s at eave edge up to ridge_y
        y_slope = int(round((upper_top - 3 * s) + step * (ridge_y - (upper_top - 3 * s)) / eave_reach))
        zf = z_mid + (eave_reach - step)
        zb = z_mid - (eave_reach - step)
        # Main roof body
        for z_pos in (zf, zb):
            # Underside timber soffit/rafters + shingled top courses
            g.box(rx0, y_slope, z_pos, rx1, y_slope + 1 * s, z_pos + 1, "b")
            g.box(rx0, y_slope + 1 * s, z_pos, rx1, y_slope + roof_thick, z_pos + 1, "r")
            # Timber bargeboards at both gable ends
            g.box(rx0, y_slope, z_pos, rx0 + 1 * s, y_slope + roof_thick, z_pos + 1, "b")
            g.box(rx1 - 1 * s, y_slope, z_pos, rx1, y_slope + roof_thick, z_pos + 1, "b")
    # Ridge cap beam
    g.box(rx0, ridge_y + 1 * s, z_mid - 1 * s, rx1, ridge_y + 3 * s, z_mid + 1 * s, "r")

    # 9. Brick chimney on east gable (X: [bx1 - 1*s .. bx1 + 4*s), Z: [z_mid - 4*s .. z_mid + 4*s))
    ch_x0, ch_x1 = bx1 - 1 * s, bx1 + 4 * s
    ch_z0, ch_z1 = z_mid - 4 * s, z_mid + 4 * s
    g.box(ch_x0, 0, ch_z0, ch_x1, ridge_y + 3 * s, ch_z1, "k")
    # Stepped shoulder at eaves and flared cap at top
    g.box(ch_x0 - 1, ridge_y + 2 * s, ch_z0 - 1, ch_x1 + 1, ridge_y + 4 * s, ch_z1 + 1, "q")
    # Hollow chimney flue at top
    g.box(ch_x0 + 1 * s, ridge_y + 1 * s, ch_z0 + 1 * s, ch_x1 - 1 * s, ridge_y + 4 * s, ch_z1 - 1 * s, ".")

    # 10. Front entrance doorway on South wall (+Z, facing street)
    # Clear opening: 8*s cubes = 1.0 m wide (easily >= 0.75 m person clearance), 17*s cubes = 2.125 m high!
    door_x0, door_x1 = bx0 + 19 * s, bx0 + 27 * s  # centered slightly left of middle
    door_y0, door_y1 = 1 * s, 18 * s
    # Clear opening right through south wall & plinth
    g.box(door_x0, door_y0, bz1 - wt - 1, door_x1, door_y1, bz1 + 2, ".")
    # Heavy oak doorway surround & lintel proud by 1 cube
    g.box(door_x0 - 1 * s, 1 * s, bz1 - 1 * s, door_x0, door_y1 + 1 * s, bz1 + 1, "d")
    g.box(door_x1, 1 * s, bz1 - 1 * s, door_x1 + 1 * s, door_y1 + 1 * s, bz1 + 1, "d")
    g.box(door_x0 - 2 * s, door_y1, bz1 - 1 * s, door_x1 + 2 * s, door_y1 + 2 * s, bz1 + 2, "b")
    # Stone threshold & front doorstep landing extending out onto street apron
    g.box(door_x0 - 2 * s, 0, bz1, door_x1 + 2 * s, 1 * s, bz1 + 5 * s, "q")
    # Small timber porch canopy over front door
    g.box(door_x0 - 3 * s, door_y1 + 2 * s, bz1, door_x1 + 3 * s, door_y1 + 3 * s, bz1 + 5 * s, "r")
    g.box(door_x0 - 3 * s, door_y1 + 1 * s, bz1 + 3 * s, door_x0 - 2 * s, door_y1 + 2 * s, bz1 + 4 * s, "b")
    g.box(door_x1 + 2 * s, door_y1 + 1 * s, bz1 + 3 * s, door_x1 + 3 * s, door_y1 + 2 * s, bz1 + 4 * s, "b")

    # Rear yard door on North wall (-Z): 7*s = 0.875 m wide, 16*s = 2.0 m high
    back_x0, back_x1 = bx0 + 34 * s, bx0 + 41 * s
    back_y0, back_y1 = 1 * s, 17 * s
    g.box(back_x0, back_y0, bz0 - 2, back_x1, back_y1, bz0 + wt + 1, ".")
    g.box(back_x0 - 1 * s, 1 * s, bz0 - 1, back_x0, back_y1 + 1 * s, bz0 + 1 * s, "d")
    g.box(back_x1, 1 * s, bz0 - 1, back_x1 + 1 * s, back_y1 + 1 * s, bz0 + 1 * s, "d")
    g.box(back_x0 - 1 * s, back_y1, bz0 - 1, back_x1 + 1 * s, back_y1 + 2 * s, bz0 + 1 * s, "b")
    g.box(back_x0 - 1 * s, 0, bz0 - 4 * s, back_x1 + 1 * s, 1 * s, bz0, "q")

    # 11. Recessed mullioned windows with stone sills, oak lintels, warm glass & louvered shutters
    def carve_window_z(cx: int, y0: int, w_half: int, h: int, wall_z_outer: int, inward: int, shutters: bool) -> None:
        out = -inward
        # Carve recess through wall
        z_a = min(wall_z_outer, wall_z_outer + inward * (wt - 1))
        z_b = max(wall_z_outer, wall_z_outer + inward * (wt - 1)) + 1
        g.box(cx - w_half, y0, z_a, cx + w_half + 1, y0 + h, z_b, ".")
        # Frame & mullions set 1*s inside outer face, warm glass behind
        z_glass = wall_z_outer + inward * max(1, (wt - 1))
        z_frame = wall_z_outer + inward * max(1, (wt - 2))
        for y in range(y0, y0 + h):
            for x in range(cx - w_half, cx + w_half + 1):
                is_border = x == cx - w_half or x == cx + w_half or y == y0 or y == y0 + h - 1
                is_mullion = (x == cx) or (y == y0 + h // 2)
                if is_border:
                    g.set(x, y, z_frame, "m")
                    g.set(x, y, z_glass, "m")
                else:
                    if is_mullion:
                        g.set(x, y, z_frame, "m")
                    g.set(x, y, z_glass, "g")
        # Stone sill proud on outside
        sill_z0 = min(wall_z_outer, wall_z_outer + out * s)
        sill_z1 = max(wall_z_outer, wall_z_outer + out * s) + 1
        g.box(cx - w_half - 1 * s, y0 - 1 * s, sill_z0, cx + w_half + 1 * s + 1, y0, sill_z1, "q")
        # Oak lintel header
        g.box(cx - w_half - 1 * s, y0 + h, sill_z0, cx + w_half + 1 * s + 1, y0 + h + 1 * s, sill_z1, "b")
        # Flanking louvered shutters
        if shutters:
            sh_w = 3 * s
            sh_z = wall_z_outer + out
            g.box(cx - w_half - 1 - sh_w, y0, min(sh_z, wall_z_outer + out * s), cx - w_half - 1, y0 + h, max(sh_z, wall_z_outer + out * s) + 1, "s")
            g.box(cx + w_half + 2, y0, min(sh_z, wall_z_outer + out * s), cx + w_half + 2 + sh_w, y0 + h, max(sh_z, wall_z_outer + out * s) + 1, "s")
            if s == 2:
                # Iron shutter hinge straps at 6.25 cm
                for hy in (y0 + 3, y0 + h - 4):
                    g.box(cx - w_half - 3, hy, min(sh_z, wall_z_outer + out * s), cx - w_half - 1, hy + 1, max(sh_z, wall_z_outer + out * s) + 1, "i")
                    g.box(cx + w_half + 2, hy, min(sh_z, wall_z_outer + out * s), cx + w_half + 4, hy + 1, max(sh_z, wall_z_outer + out * s) + 1, "i")

    # Ground front windows (left & right of doorway)
    carve_window_z(bx0 + 10 * s, 8 * s, 4 * s, 10 * s, bz1 - 1, inward=-1, shutters=True)
    carve_window_z(bx0 + 38 * s, 8 * s, 4 * s, 10 * s, bz1 - 1, inward=-1, shutters=True)
    # Ground rear window
    carve_window_z(bx0 + 18 * s, 8 * s, 4 * s, 10 * s, bz0, inward=+1, shutters=True)
    # Upper front windows (3-bay rhythmic facade — two flanking shooting windows!)
    carve_window_z(bx0 + 10 * s, ground_top + 4 * s, 4 * s, 10 * s, jz1 - 1, inward=-1, shutters=True)
    carve_window_z(bx0 + 24 * s, ground_top + 4 * s, 4 * s, 10 * s, jz1 - 1, inward=-1, shutters=False)
    carve_window_z(bx0 + 38 * s, ground_top + 4 * s, 4 * s, 10 * s, jz1 - 1, inward=-1, shutters=True)
    # Upper rear windows
    carve_window_z(bx0 + 14 * s, ground_top + 4 * s, 4 * s, 10 * s, jz0, inward=+1, shutters=False)
    carve_window_z(bx0 + 34 * s, ground_top + 4 * s, 4 * s, 10 * s, jz0, inward=+1, shutters=False)

    # Interior counter / table & hearth stone inside ground floor
    g.box(bx0 + 34 * s, 1 * s, bz1 - wt - 10 * s, bx0 + 44 * s, 8 * s, bz1 - wt - 7 * s, "c")
    # Interior hearth breast on east wall
    g.box(bx1 - wt - 3 * s, 1 * s, z_mid - 4 * s, bx1 - wt, 12 * s, z_mid + 4 * s, "k")
    g.box(bx1 - wt - 3 * s, 1 * s, z_mid - 2 * s, bx1 - wt - 1 * s, 7 * s, z_mid + 2 * s, ".")

    model_id = "townhouse_125" if scale == 1 else "townhouse_0625"
    label = "Townhouse (12.5 cm + 6.25 cm relief)" if scale == 1 else "Townhouse (6.25 cm + 3.125 cm relief)"

    full_legend = {
        "p": "plinth",
        "q": "quoin",
        "w": "wall",
        "u": "wall_upper",
        "t": "trim",
        "b": "beam",
        "r": "roof",
        "f": "floor",
        "a": "stair",
        "d": "door",
        "s": "shutter",
        "m": "window_frame",
        "g": "window_glass",
        "k": "chimney",
        "i": "iron",
        "c": "crate",
    }
    used_marks = {ch for plane in g.cells for row in plane for ch in row if ch != "."}
    legend = {k: v for k, v in full_legend.items() if k in used_marks}

    return {
        "type": "voxel_model",
        "id": model_id,
        "name": label,
        "surfaces": "chaos_roles",
        "surfaces_file": "surfaces.json",
        "cube": cube,
        "size": [sx, sz, sy],
        "min": [0, 0, 0],
        "legend": legend,
        "layers": g.to_rle_layers(),
        "chaos": {
            "schema": "chaos-building/1",
            "kind": "house",
            "description": (
                "Hollow two-storey 19th-century fantasy town house with stone plinth, corner quoins, "
                "jettied half-timbered upper floor, climbable interior stairs, pitched roof, and brick chimney."
            ),
            "plot": [7.5, 7.0],
            "front": "south",
            "palette": "redgate",
            "blockMetres": 16.0,
            "hollow": True,
            "storeys": [
                {"id": "ground", "name": "Ground Parlour", "y": 1 * s, "height": 21 * s},
                {"id": "upper", "name": "Upper Chamber", "y": ground_top, "height": 17 * s},
            ],
            "doors": [
                {
                    "id": "front_door",
                    "name": "Street Front Door",
                    "kind": "door",
                    "side": "south",
                    "at": [door_x0, 1 * s, bz1 - wt],
                    "width": door_x1 - door_x0,
                    "height": door_y1 - door_y0,
                    "doorstep": [(door_x0 + door_x1) // 2, 1 * s, bz1 + 3 * s],
                },
                {
                    "id": "yard_door",
                    "name": "Back Yard Door",
                    "kind": "door",
                    "side": "north",
                    "at": [back_x0, 1 * s, bz0],
                    "width": back_x1 - back_x0,
                    "height": back_y1 - back_y0,
                    "doorstep": [(back_x0 + back_x1) // 2, 1 * s, bz0 - 3 * s],
                },
            ],
            "rooms": [
                {
                    "id": "parlour",
                    "name": "Ground Parlour",
                    "storey": "ground",
                    "min": [bx0 + wt, 1 * s, bz0 + wt],
                    "max": [bx1 - wt, ground_top - 2 * s, bz1 - wt],
                },
                {
                    "id": "upper_chamber",
                    "name": "Upper Chamber",
                    "storey": "upper",
                    "min": [ux0 + uwt, ground_top, uz0 + uwt],
                    "max": [ux1 - uwt, upper_top - 1 * s, uz1 - uwt],
                },
            ],
            "spots": [
                {
                    "id": "keeper_counter",
                    "name": "Front Counter Spot",
                    "goodFor": "work",
                    "forWhom": "keeper",
                    "storey": "ground",
                    "at": [bx0 + 39 * s, 1 * s, bz1 - wt - 13 * s],
                    "facing": "south",
                    "indoor": True,
                },
                {
                    "id": "parlour_hearth",
                    "name": "Hearth Seat",
                    "goodFor": "rest",
                    "forWhom": "resident",
                    "storey": "ground",
                    "at": [bx1 - wt - 8 * s, 1 * s, z_mid],
                    "facing": "east",
                    "indoor": True,
                },
                {
                    "id": "bed_west",
                    "name": "West Bed",
                    "goodFor": "sleep",
                    "forWhom": "resident",
                    "storey": "upper",
                    "at": [ux0 + uwt + 6 * s, ground_top, bz1 - wt - 10 * s],
                    "facing": "east",
                    "indoor": True,
                },
                {
                    "id": "bed_east",
                    "name": "East Guest Bed",
                    "goodFor": "sleep",
                    "forWhom": "guest",
                    "storey": "upper",
                    "at": [ux1 - uwt - 6 * s, ground_top, bz1 - wt - 10 * s],
                    "facing": "west",
                    "indoor": True,
                },
                {
                    "id": "shoot_window_west",
                    "name": "Upper West Street Window",
                    "goodFor": "shoot",
                    "forWhom": "defender",
                    "storey": "upper",
                    "at": [bx0 + 10 * s, ground_top, jz1 - wt - 2 * s],
                    "facing": "south",
                    "indoor": True,
                },
                {
                    "id": "shoot_window_east",
                    "name": "Upper East Street Window",
                    "goodFor": "shoot",
                    "forWhom": "defender",
                    "storey": "upper",
                    "at": [bx0 + 38 * s, ground_top, jz1 - wt - 2 * s],
                    "facing": "south",
                    "indoor": True,
                },
            ],
            "parametric": {
                "widthMetres": 6.0,
                "depthMetres": 5.25,
                "storeys": 2,
                "roof": "gable",
                "windowPattern": "three_bay",
                "variants": {
                    "narrow":       { "label": "Narrow Rowhouse",   "widthMetres": 4.75, "depthMetres": 5.0,  "storeys": 2, "roof": "gable",   "windowPattern": "two_bay" },
                    "standard":     { "label": "Standard Townhouse","widthMetres": 6.0,  "depthMetres": 5.25, "storeys": 2, "roof": "gable",   "windowPattern": "three_bay" },
                    "cottage_one":  { "label": "Single-Storey Cot", "widthMetres": 5.5,  "depthMetres": 4.75, "storeys": 1, "roof": "gable",   "windowPattern": "two_bay" },
                    "tall":         { "label": "Three-Storey House","widthMetres": 5.75, "depthMetres": 5.25, "storeys": 3, "roof": "hip",     "windowPattern": "three_bay" },
                    "wide_merchant":{ "label": "Wide Merchant House","widthMetres": 7.5, "depthMetres": 5.75, "storeys": 2, "roof": "stepped", "windowPattern": "four_bay" }
                }
            },
        },
    }


def write_building(path: Path, data: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    # Compact rows formatting while staying readable
    text = json.dumps(data, indent=2) + "\n"
    path.write_text(text, encoding="utf-8")
    solid = sum(
        sum(ch != "." for row in layer["rows"] for ch in row) * layer.get("times", 1)
        for layer in data["layers"]
    )
    print(f"Wrote {path.relative_to(REPO)}: size={data['size']} cube={data['cube']} layers={len(data['layers'])} solid={solid:,}")


def main() -> None:
    write_building(OUT_DIR / "redgate_granary.json", build_redgate_granary())
    write_building(OUT_DIR / "townhouse_125.json", build_townhouse(scale=1))
    write_building(OUT_DIR / "townhouse_0625.json", build_townhouse(scale=2))


if __name__ == "__main__":
    main()
