namespace Chaos.Buildings;

/// <summary>
/// Parametric townhouse variant builder (Guideline 6 &amp; Order 3):
/// varies width, depth, storeys (1–3), roof shape (gable, hip, stepped), and window bay pattern
/// from numbers so one house recipe serves an entire street in either 12.5 cm or 6.25 cm cubes.
/// </summary>
internal static class ChaosBuildingVariants
{
    private static readonly (char Mark, string Role)[] PaletteMarks =
    [
        ('p', "plinth"),
        ('q', "quoin"),
        ('w', "wall"),
        ('u', "wall_upper"),
        ('t', "trim"),
        ('b', "beam"),
        ('r', "roof"),
        ('f', "floor"),
        ('a', "stair"),
        ('d', "door"),
        ('s', "shutter"),
        ('m', "window_frame"),
        ('g', "window_glass"),
        ('k', "chimney"),
        ('c', "crate"),
    ];

    internal static ChaosBuilding BuildVariant(
        ChaosBuilding baseBuilding,
        string variantId,
        ChaosBuildingVariantSpec spec) =>
        BuildHouse(
            id: $"{baseBuilding.Id}__{variantId}",
            name: $"{baseBuilding.Name} — {spec.Label}",
            cubeSize: baseBuilding.CubeSize,
            widthMetres: spec.WidthMetres,
            depthMetres: spec.DepthMetres,
            storeys: Math.Clamp(spec.Storeys, 1, 3),
            roofStyle: spec.Roof,
            windowPattern: spec.WindowPattern,
            defaultPalette: baseBuilding.Meta.DefaultPalette,
            blockMetres: baseBuilding.Meta.BlockMetres,
            parametric: baseBuilding.Meta.Parametric);

    internal static ChaosBuilding BuildHouse(
        string id,
        string name,
        float cubeSize,
        float widthMetres,
        float depthMetres,
        int storeys,
        string roofStyle,
        string windowPattern,
        string defaultPalette = "redgate",
        float blockMetres = 16f,
        ChaosParametricSpec? parametric = null)
    {
        int s = MathF.Abs(cubeSize - 0.0625f) < 1e-4f ? 2 : 1;
        float cube = 0.125f / s;
        storeys = Math.Clamp(storeys, 1, 3);

        // Snap body dimensions to whole cubes, keeping generous margins for eaves/porch/chimney and <= 128 cap
        int maxBodyX = (ChaosBuildingValidator.MaxModelEdge - 10 * s);
        int maxBodyZ = (ChaosBuildingValidator.MaxModelEdge - 12 * s);
        int bodyW = Math.Clamp((int)MathF.Round(widthMetres / cube), 34 * s, maxBodyX);
        int bodyD = Math.Clamp((int)MathF.Round(depthMetres / cube), 34 * s, maxBodyZ);
        int wt = 3 * s; // 37.5 cm wall thickness

        int groundH = 22 * s; // 2.75 m
        int upperH = 18 * s;  // 2.25 m per upper floor
        int eavesY = groundH + (storeys - 1) * upperH;
        int roofRise = Math.Clamp(bodyD / 2, 12 * s, 20 * s);
        int capTop = eavesY + roofRise + 5 * s;

        // Ensure height fits within 128 even for 3-storey at 6.25 cm
        if (capTop > ChaosBuildingValidator.MaxModelEdge)
        {
            int excess = capTop - ChaosBuildingValidator.MaxModelEdge;
            roofRise = Math.Max(8 * s, roofRise - excess);
            capTop = Math.Min(ChaosBuildingValidator.MaxModelEdge, eavesY + roofRise + 5 * s);
        }

        int marginX = 5 * s;
        int marginZBack = 5 * s;
        int marginZFront = 7 * s;
        int sx = Math.Min(ChaosBuildingValidator.MaxModelEdge, bodyW + marginX * 2);
        int sz = Math.Min(ChaosBuildingValidator.MaxModelEdge, bodyD + marginZBack + marginZFront);
        int sy = Math.Min(ChaosBuildingValidator.MaxModelEdge, capTop);

        int bx0 = marginX;
        int bx1 = Math.Min(sx - 4 * s, bx0 + bodyW);
        int bz0 = marginZBack;
        int bz1 = Math.Min(sz - 6 * s, bz0 + bodyD);

        Dictionary<char, byte> roleOf = [];
        for (int i = 0; i < PaletteMarks.Length; i++) roleOf[PaletteMarks[i].Mark] = (byte)(i + 1);
        byte[] grid = new byte[sx * sy * sz];

        void Set(int x, int y, int z, char mark)
        {
            if ((uint)x >= (uint)sx || (uint)y >= (uint)sy || (uint)z >= (uint)sz) return;
            grid[(y * sz + z) * sx + x] = mark == '.' ? (byte)0 : roleOf[mark];
        }

        void Box(int x0, int y0, int z0, int x1, int y1, int z1, char mark)
        {
            byte val = mark == '.' ? (byte)0 : roleOf[mark];
            int ya = Math.Max(0, y0), yb = Math.Min(sy, y1);
            int za = Math.Max(0, z0), zb = Math.Min(sz, z1);
            int xa = Math.Max(0, x0), xb = Math.Min(sx, x1);
            for (int y = ya; y < yb; y++)
            {
                int yOff = y * sx * sz;
                for (int z = za; z < zb; z++)
                {
                    int zOff = yOff + z * sx;
                    for (int x = xa; x < xb; x++)
                        grid[zOff + x] = val;
                }
            }
        }

        void HollowWalls(int x0, int y0, int z0, int x1, int y1, int z1, int thick, char mark)
        {
            Box(x0, y0, z0, x1, y1, z0 + thick, mark);
            Box(x0, y0, z1 - thick, x1, y1, z1, mark);
            Box(x0, y0, z0 + thick, x0 + thick, y1, z1 - thick, mark);
            Box(x1 - thick, y0, z0 + thick, x1, y1, z1 - thick, mark);
        }

        // 1. Ground floor slab & foundation plinth
        Box(bx0, 0, bz0, bx1, 1 * s, bz1, 'f');
        HollowWalls(bx0, 0, bz0, bx1, 4 * s, bz1, wt, 'p');
        HollowWalls(bx0, 4 * s, bz0, bx1, groundH, bz1, wt, 'w');
        // Proud plinth water-table
        HollowWalls(bx0 - 1, 0, bz0 - 1, bx1 + 1, 3 * s, bz1 + 1, 1, 'p');
        HollowWalls(bx0 - 1, 3 * s, bz0 - 1, bx1 + 1, 4 * s, bz1 + 1, 1, 'q');

        // Corner quoins on ground floor
        for (int y = 4 * s; y < groundH - 1 * s; y += 4 * s)
        {
            int yEnd = Math.Min(y + 2 * s, groundH - 1 * s);
            Box(bx0 - 1, y, bz0 - 1, bx0 + 2 * s, yEnd, bz0 + 2 * s, 'q');
            Box(bx1 - 2 * s, y, bz0 - 1, bx1 + 1, yEnd, bz0 + 2 * s, 'q');
            Box(bx0 - 1, y, bz1 - 2 * s, bx0 + 2 * s, yEnd, bz1 + 1, 'q');
            Box(bx1 - 2 * s, y, bz1 - 2 * s, bx1 + 1, yEnd, bz1 + 1, 'q');
        }

        // 2. Upper storeys (jettied timber frame on floor 1+, floor slabs + climbable stairs between every floor)
        List<ChaosStoreySpec> storeySpecs = [new("ground", "Ground Floor", 1 * s, groundH - 2 * s)];
        List<ChaosRoomSpec> roomSpecs =
        [
            new("ground_hall", "Ground Hall", "ground", bx0 + wt, 1 * s, bz0 + wt, bx1 - wt, groundH - 1 * s, bz1 - wt),
        ];

        int curX0 = bx0, curX1 = bx1, curZ0 = bz0, curZ1 = bz1;
        for (int fl = 1; fl < storeys; fl++)
        {
            int floorY = groundH + (fl - 1) * upperH;
            int topY = floorY + upperH;
            // Jettied bressummer on first upper storey
            if (fl == 1)
            {
                curX0 = bx0 - 1 * s;
                curX1 = bx1 + 1 * s;
                curZ0 = bz0 - 1 * s;
                curZ1 = bz1 + 1 * s;
            }

            // Floor slab
            Box(bx0 + wt, floorY - 1 * s, bz0 + wt, bx1 - wt, floorY, bz1 - wt, 'f');
            // Bressummer collar
            HollowWalls(curX0, floorY - 1 * s, curZ0, curX1, floorY + 1 * s, curZ1, wt, 'b');
            // Upper plaster walls recessed 1 cube behind timber studs
            HollowWalls(curX0 + 1, floorY + 1 * s, curZ0 + 1, curX1 - 1, topY, curZ1 - 1, Math.Max(2, wt - 1), 'u');
            // Timber vertical corner & bay studs
            int bays = windowPattern switch { "two_bay" => 2, "four_bay" => 4, _ => 3 };
            for (int bIdx = 0; bIdx <= bays; bIdx++)
            {
                int studX = curX0 + (int)MathF.Round((curX1 - curX0 - 2 * s) * (bIdx / (float)bays));
                Box(studX, floorY + 1 * s, curZ1 - 1 * s, studX + 2 * s, topY, curZ1, 't');
                Box(studX, floorY + 1 * s, curZ0, studX + 2 * s, topY, curZ0 + 1 * s, 't');
            }
            // Mid-rail & top plate
            HollowWalls(curX0, floorY + 7 * s, curZ0, curX1, floorY + 8 * s, curZ1, 1 * s, 't');
            HollowWalls(curX0, topY - 2 * s, curZ0, curX1, topY, curZ1, wt, 'b');

            // Climbable wooden stairs connecting previous floor to this floor along north interior wall.
            // Alternate Z-lane on odd/even flights so stacked flights in 3-storey houses keep full headroom!
            int prevFloorY = fl == 1 ? 1 * s : groundH + (fl - 2) * upperH;
            int rise = floorY - prevFloorY;
            int laneOffset = fl == 1 ? 0 : 7 * s;
            int stairZ0 = bz0 + wt + 1 * s + laneOffset;
            int stairZ1 = Math.Min(bz1 - wt - 4 * s, stairZ0 + 6 * s);
            int stairRun = Math.Min(rise, (bx1 - wt) - (bx0 + wt) - 6 * s);
            int stairX0 = bx0 + wt + 2 * s;
            // Clear stairwell opening in floor slab (with landing clearance at both ends)
            Box(stairX0 - 1 * s, floorY - 1 * s, stairZ0, stairX0 + stairRun + 2 * s, floorY + 1, stairZ1, '.');
            for (int step = 0; step < stairRun; step++)
            {
                int syStep = prevFloorY + (int)MathF.Round((step + 1) * (rise / (float)stairRun));
                int sxPos = fl % 2 == 1 ? stairX0 + step : stairX0 + stairRun - 1 - step;
                Box(sxPos, Math.Max(prevFloorY - 1 * s, syStep - 2 * s), stairZ0, sxPos + 1, syStep, stairZ1, 'a');
            }

            string stId = fl == 1 ? "upper" : $"storey_{fl + 1}";
            storeySpecs.Add(new(stId, fl == 1 ? "Upper Floor" : $"Floor {fl + 1}", floorY, upperH - 1 * s));
            roomSpecs.Add(new($"room_{stId}", $"{(fl == 1 ? "Upper" : $"Floor {fl + 1}")} Chamber", stId,
                curX0 + wt, floorY, curZ0 + wt, curX1 - wt, topY - 1 * s, curZ1 - wt));
        }

        // Top ceiling joists under the roof
        Box(curX0 + wt, eavesY - 1 * s, curZ0 + wt, curX1 - wt, eavesY, curZ1 - wt, 'f');

        // 3. Roof styles: gable, hip, or stepped
        int rx0 = Math.Max(0, curX0 - 3 * s);
        int rx1 = Math.Min(sx, curX1 + 3 * s);
        int rz0 = Math.Max(0, curZ0 - 3 * s);
        int rz1 = Math.Min(sz, curZ1 + 3 * s);
        int zMid = (curZ0 + curZ1) / 2;
        int halfZ = (rz1 - rz0) / 2;
        int halfX = (rx1 - rx0) / 2;

        if (string.Equals(roofStyle, "hip", StringComparison.OrdinalIgnoreCase))
        {
            // Four-sided hipped roof sloping inward from all 4 eaves (overlap thickness ensures 6-neighbor connectivity)
            for (int dy = 0; dy <= roofRise; dy++)
            {
                int y = eavesY - 1 * s + dy;
                float t = dy / (float)Math.Max(1, roofRise);
                int ix0 = rx0 + (int)MathF.Round(t * Math.Min(halfX - 2 * s, halfZ));
                int ix1 = rx1 - (int)MathF.Round(t * Math.Min(halfX - 2 * s, halfZ));
                int iz0 = rz0 + (int)MathF.Round(t * halfZ);
                int iz1 = rz1 - (int)MathF.Round(t * halfZ);
                if (ix0 >= ix1 || iz0 >= iz1) break;
                HollowWalls(ix0, y, iz0, ix1, y + 2 * s, iz1, 3 * s, 'r');
                if (dy == roofRise)
                    Box(ix0, y, iz0, ix1, y + 2 * s, iz1, 'r');
            }
        }
        else
        {
            // Gable or Dutch stepped-gable roof
            bool stepped = string.Equals(roofStyle, "stepped", StringComparison.OrdinalIgnoreCase);
            for (int dy = 0; dy < roofRise; dy++)
            {
                int y = eavesY + dy;
                int span = (int)MathF.Round(((curZ1 - curZ0) / 2f) * (1f - dy / (float)Math.Max(1, roofRise)));
                if (span <= 0) break;
                char gMat = storeys > 1 ? 'u' : 'w';
                Box(curX0 + 1, y, zMid - span, curX0 + wt, y + 1, zMid + span, gMat);
                Box(curX1 - wt, y, zMid - span, curX1 - 1, y + 1, zMid + span, gMat);
                if (stepped)
                {
                    int stepSpan = ((span / (3 * s)) + 1) * (3 * s);
                    Box(rx0, y, zMid - stepSpan, rx0 + 2 * s, y + 2 * s, zMid + stepSpan, 'q');
                    Box(rx1 - 2 * s, y, zMid - stepSpan, rx1, y + 2 * s, zMid + stepSpan, 'q');
                }
            }
            for (int step = 0; step <= halfZ; step++)
            {
                int ySlope = eavesY - 2 * s + (int)MathF.Round(step * ((roofRise + 2 * s) / (float)Math.Max(1, halfZ)));
                int zf = zMid + (halfZ - step);
                int zb = zMid - (halfZ - step);
                Box(rx0, ySlope, zf, rx1, ySlope + 1 * s, zf + 1, 'b');
                Box(rx0, ySlope + 1 * s, zf, rx1, ySlope + 2 * s, zf + 1, 'r');
                Box(rx0, ySlope, zb, rx1, ySlope + 1 * s, zb + 1, 'b');
                Box(rx0, ySlope + 1 * s, zb, rx1, ySlope + 2 * s, zb + 1, 'r');
            }
            Box(rx0, eavesY + roofRise, zMid - 1 * s, rx1, eavesY + roofRise + 2 * s, zMid + 1 * s, 'r');
        }

        // Chimney on east side
        int chX0 = Math.Min(sx - 4 * s, bx1 - 1 * s);
        int chX1 = Math.Min(sx - 1, chX0 + 4 * s);
        int chTop = Math.Min(sy - 1, eavesY + roofRise + 4 * s);
        Box(chX0, 0, zMid - 3 * s, chX1, chTop, zMid + 3 * s, 'k');
        Box(chX0, chTop - 1 * s, zMid - 3 * s, chX1, chTop, zMid + 3 * s, 'q');

        // 4. Front door on South (+Z) — always >= 1.0 m wide x 2.125 m high
        int doorW = 8 * s;
        int doorH = 17 * s;
        int doorX0 = bx0 + ((bx1 - bx0) - doorW) / 2;
        int doorX1 = doorX0 + doorW;
        Box(doorX0, 1 * s, bz1 - wt - 1, doorX1, 1 * s + doorH, bz1 + 2, '.');
        Box(doorX0 - 1 * s, 1 * s, bz1 - 1 * s, doorX0, 1 * s + doorH + 1 * s, bz1 + 1, 'd');
        Box(doorX1, 1 * s, bz1 - 1 * s, doorX1 + 1 * s, 1 * s + doorH + 1 * s, bz1 + 1, 'd');
        Box(doorX0 - 2 * s, 1 * s + doorH, bz1 - 1 * s, doorX1 + 2 * s, 1 * s + doorH + 2 * s, bz1 + 2, 'b');
        Box(doorX0 - 2 * s, 0, bz1, doorX1 + 2 * s, 1 * s, Math.Min(sz, bz1 + 4 * s), 'q');
        Box(doorX0 - 2 * s, 1 * s + doorH + 2 * s, bz1, doorX1 + 2 * s, 1 * s + doorH + 3 * s, Math.Min(sz, bz1 + 4 * s), 'r');

        // 5. Rhythmic windows on every storey according to windowPattern
        void CarveWindow(int cx, int y0, int halfW, int h, int wallZOuter, int inward, bool shutters)
        {
            int outDir = -inward;
            int za = Math.Min(wallZOuter, wallZOuter + inward * (wt - 1));
            int zb = Math.Max(wallZOuter, wallZOuter + inward * (wt - 1)) + 1;
            Box(cx - halfW, y0, za, cx + halfW + 1, y0 + h, zb, '.');
            int zGlass = wallZOuter + inward * Math.Max(1, wt - 1);
            int zFrame = wallZOuter + inward * Math.Max(1, wt - 2);
            for (int y = y0; y < y0 + h; y++)
            for (int x = cx - halfW; x <= cx + halfW; x++)
            {
                bool border = x == cx - halfW || x == cx + halfW || y == y0 || y == y0 + h - 1;
                bool mullion = x == cx || y == y0 + h / 2;
                if (border) { Set(x, y, zFrame, 'm'); Set(x, y, zGlass, 'm'); }
                else { if (mullion) Set(x, y, zFrame, 'm'); Set(x, y, zGlass, 'g'); }
            }
            Box(cx - halfW - 1 * s, y0 - 1 * s, Math.Min(wallZOuter, wallZOuter + outDir * s), cx + halfW + 1 * s + 1, y0, Math.Max(wallZOuter, wallZOuter + outDir * s) + 1, 'q');
            Box(cx - halfW - 1 * s, y0 + h, Math.Min(wallZOuter, wallZOuter + outDir * s), cx + halfW + 1 * s + 1, y0 + h + 1 * s, Math.Max(wallZOuter, wallZOuter + outDir * s) + 1, 'b');
            if (shutters)
            {
                int shW = 2 * s;
                int sz0 = Math.Min(wallZOuter + outDir, wallZOuter + outDir * s);
                int sz1 = Math.Max(wallZOuter + outDir, wallZOuter + outDir * s) + 1;
                Box(cx - halfW - 1 - shW, y0, sz0, cx - halfW - 1, y0 + h, sz1, 's');
                Box(cx + halfW + 2, y0, sz0, cx + halfW + 2 + shW, y0 + h, sz1, 's');
            }
        }

        int bayCount = windowPattern switch { "two_bay" => 2, "four_bay" => 4, _ => 3 };
        int winHalfW = bayCount >= 4 ? 3 * s : (bayCount == 2 ? 4 * s : 3 * s);
        int winH = 9 * s;
        // Ground flanking windows (avoid door overlap)
        int leftWinX = bx0 + Math.Max(wt + winHalfW + 3 * s, (doorX0 - bx0) / 2);
        int rightWinX = bx1 - Math.Max(wt + winHalfW + 3 * s, (bx1 - doorX1) / 2);
        if (leftWinX + winHalfW + 2 * s < doorX0)
            CarveWindow(leftWinX, 7 * s, winHalfW, winH, bz1 - 1, -1, shutters: true);
        if (rightWinX - winHalfW - 2 * s > doorX1)
            CarveWindow(rightWinX, 7 * s, winHalfW, winH, bz1 - 1, -1, shutters: true);
        // Rear ground window
        CarveWindow((bx0 + bx1) / 2, 7 * s, winHalfW, winH, bz0, +1, shutters: true);

        // Upper storey windows
        List<ChaosSpotSpec> spotSpecs =
        [
            new("parlour_seat", "Ground Parlour Seat", "rest", "resident", "ground",
                Math.Clamp(bx1 - wt - 5 * s, bx0 + wt + 2 * s, bx1 - wt - 2 * s), 1 * s, bz1 - wt - 6 * s, "west", true),
        ];

        for (int fl = 1; fl < storeys; fl++)
        {
            int floorY = groundH + (fl - 1) * upperH;
            string stId = fl == 1 ? "upper" : $"storey_{fl + 1}";
            int usableW = (curX1 - curX0) - wt * 2;
            for (int b = 0; b < bayCount; b++)
            {
                int wx = curX0 + wt + (int)MathF.Round(usableW * ((b + 0.5f) / bayCount));
                if (wx - winHalfW > curX0 + wt && wx + winHalfW < curX1 - wt)
                {
                    CarveWindow(wx, floorY + 4 * s, winHalfW, winH, curZ1 - 1, -1, shutters: b == 0 || b == bayCount - 1);
                    if (fl == 1 && (b == 0 || b == bayCount - 1))
                    {
                        spotSpecs.Add(new($"shoot_{stId}_{b}", $"Upper Window {b + 1}", "shoot", "defender", stId,
                            wx, floorY, curZ1 - wt - 3 * s, "south", true));
                    }
                }
            }
            // Bed spot on each upper floor
            int bedX = Math.Clamp(curX1 - wt - 5 * s, curX0 + wt + 2 * s, curX1 - wt - 2 * s);
            int bedZ = Math.Clamp(curZ1 - wt - 10 * s, curZ0 + wt + 9 * s, curZ1 - wt - 4 * s);
            spotSpecs.Add(new($"bed_{stId}", $"{(fl == 1 ? "Main" : $"Floor {fl + 1}")} Bed", "sleep",
                fl == 1 ? "resident" : "guest", stId, bedX, floorY, bedZ, "west", true));
        }

        if (storeys == 1)
        {
            spotSpecs.Add(new("bed_ground", "Ground Bed", "sleep", "resident", "ground",
                bx0 + wt + 5 * s, 1 * s, bz0 + wt + 5 * s, "east", true));
        }

        List<ChaosDoorSpec> doorSpecs =
        [
            new("front_door", "Street Front Door", "door", "south",
                doorX0, 1 * s, bz1 - wt, doorW, doorH,
                (doorX0 + doorX1) / 2, 1 * s, Math.Min(sz - 1, bz1 + 2 * s)),
        ];

        ChaosBuildingMeta meta = new(
            Kind: "house",
            Description: $"Parametric {storeys}-storey {roofStyle}-roof house ({widthMetres:0.##} x {depthMetres:0.##} m, {windowPattern}).",
            PlotWidthMetres: sx * cube,
            PlotDepthMetres: sz * cube,
            Front: "south",
            DefaultPalette: defaultPalette,
            BlockMetres: blockMetres,
            Hollow: true,
            Storeys: storeySpecs,
            Doors: doorSpecs,
            Rooms: roomSpecs,
            Spots: spotSpecs,
            Parametric: parametric);

        return new ChaosBuilding(
            id,
            name,
            cube,
            sx, sy, sz,
            [.. PaletteMarks.Select(p => p.Role)],
            [.. PaletteMarks.Select(p => p.Mark)],
            grid,
            meta);
    }
}
