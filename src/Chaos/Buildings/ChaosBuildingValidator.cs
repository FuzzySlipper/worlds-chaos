namespace Chaos.Buildings;

/// <summary>One validation issue reported by Chaos's game-side building checker.</summary>
internal readonly record struct ChaosBuildingProblem(string Severity, string Where, string Message);

/// <summary>
/// Authoritative Chaos building validator: used by <c>Chaos.Tests</c>, <c>BuildingCheck</c>,
/// and Asset Studio's save gate so nothing is written unless it passes the game's own rules.
/// </summary>
internal static class ChaosBuildingValidator
{
    internal const int MaxModelEdge = 128;
    internal const float PersonDoorMinWidthMetres = 0.75f;
    internal const float PersonDoorMinHeightMetres = 1.875f;
    internal const float WagonGateMinWidthMetres = 1.25f;
    internal const float WagonGateMinHeightMetres = 2.25f;
    internal const float PersonHeadroomMetres = 1.75f;
    internal const float StoreyMinHeightMetres = 2.0f;

    private static readonly HashSet<string> ValidSides = ["north", "east", "south", "west"];

    internal static List<ChaosBuildingProblem> Check(ChaosBuilding building, ChaosBuildingPaletteSet palettes)
    {
        List<ChaosBuildingProblem> problems = [];
        void Error(string where, string msg) => problems.Add(new("error", where, msg));
        void Warn(string where, string msg) => problems.Add(new("warning", where, msg));

        // 1. Cube size and grid bounds
        if (MathF.Abs(building.CubeSize - 0.125f) > 1e-4f && MathF.Abs(building.CubeSize - 0.0625f) > 1e-4f)
            Error("cube", $"Cube size must be 0.125 m (12.5 cm) or 0.0625 m (6.25 cm), got {building.CubeSize} m.");

        if (building.SizeX > MaxModelEdge || building.SizeY > MaxModelEdge || building.SizeZ > MaxModelEdge)
            Error("size", $"Building dimensions [{building.SizeX}, {building.SizeZ}, {building.SizeY}] exceed max {MaxModelEdge} cubes per side.");

        int solid = building.CountSolid();
        if (solid == 0)
        {
            Error("layers", "Building contains zero solid cubes.");
            return problems;
        }

        // 2. Palette roles: every role in legend must resolve cleanly in every palette
        if (!palettes.TryGet(building.Meta.DefaultPalette, out _))
            Error("chaos.palette", $"Default palette '{building.Meta.DefaultPalette}' does not exist in palettes.json.");

        foreach (string role in building.Roles)
        {
            foreach ((string palId, ChaosBuildingPalette pal) in palettes.Palettes)
            {
                if (!pal.TryResolve(role, out _))
                    Error($"legend.{role}", $"Role '{role}' is not mapped in town palette '{palId}'.");
            }
        }

        // 3. Plot, front, and block side configuration
        if (building.Meta.PlotWidthMetres <= 0 || building.Meta.PlotDepthMetres <= 0)
            Error("chaos.plot", "Plot width and depth must be positive metres.");
        if (!ValidSides.Contains(building.Meta.Front))
            Error("chaos.front", $"Front side '{building.Meta.Front}' must be north, east, south, or west.");
        if (building.Meta.BlockMetres <= 0)
            Error("chaos.blockMetres", "blockMetres must be positive.");

        // 4. Storeys
        HashSet<string> storeyIds = [];
        foreach (ChaosStoreySpec st in building.Meta.Storeys)
        {
            string where = $"chaos.storeys.{st.Id}";
            if (string.IsNullOrWhiteSpace(st.Id))
                Error("chaos.storeys", "Every storey must have a stable non-empty id.");
            else if (!storeyIds.Add(st.Id))
                Error(where, $"Duplicate storey id '{st.Id}'.");

            float hMetres = st.Height * building.CubeSize;
            if (hMetres + 1e-4f < StoreyMinHeightMetres)
                Error(where, $"Storey '{st.Id}' height {hMetres:0.###} m is below minimum {StoreyMinHeightMetres:0.##} m.");
            if (st.Y < 0 || st.Y >= building.SizeY)
                Error(where, $"Storey '{st.Id}' floor y={st.Y} is outside building height [0..{building.SizeY}).");
        }

        // 5. Doors and gates: width, height, clear air opening, doorstep headroom
        HashSet<string> doorIds = [];
        int headroomCubes = (int)MathF.Ceiling(PersonHeadroomMetres / building.CubeSize - 1e-4f);
        foreach (ChaosDoorSpec door in building.Meta.Doors)
        {
            string where = $"chaos.doors.{door.Id}";
            if (string.IsNullOrWhiteSpace(door.Id))
                Error("chaos.doors", "Every door must have a fixed non-empty id.");
            else if (!doorIds.Add(door.Id))
                Error(where, $"Duplicate door id '{door.Id}'.");

            if (!ValidSides.Contains(door.Side))
                Error(where, $"Door '{door.Id}' side '{door.Side}' must be north, east, south, or west.");

            bool isGate = string.Equals(door.Kind, "gate", StringComparison.OrdinalIgnoreCase);
            float minW = isGate ? WagonGateMinWidthMetres : PersonDoorMinWidthMetres;
            float minH = isGate ? WagonGateMinHeightMetres : PersonDoorMinHeightMetres;
            float wM = door.Width * building.CubeSize;
            float hM = door.Height * building.CubeSize;

            if (wM + 1e-4f < minW)
                Error(where, $"{(isGate ? "Gate" : "Door")} '{door.Id}' clear width {wM:0.###} m is below required {minW:0.##} m.");
            if (hM + 1e-4f < minH)
                Error(where, $"{(isGate ? "Gate" : "Door")} '{door.Id}' clear height {hM:0.###} m is below required {minH:0.##} m.");

            // Verify opening is actually open air in the voxel grid (sample across width & height)
            bool alongX = door.Side is "north" or "south";
            int blocked = 0;
            for (int dy = 0; dy < door.Height; dy++)
            for (int dw = 0; dw < door.Width; dw++)
            {
                int cx = alongX ? door.X + dw : door.X;
                int cz = alongX ? door.Z : door.Z + dw;
                int cy = door.Y + dy;
                if (building.InBounds(cx, cy, cz) && building.At(cx, cy, cz) != 0)
                    blocked++;
            }
            if (blocked > 0)
                Error(where, $"Door '{door.Id}' opening has {blocked} solid cube(s) blocking the passage.");

            // Verify doorstep headroom (if doorstep lies inside grid)
            for (int dy = 0; dy < headroomCubes; dy++)
            {
                int cy = door.DoorstepY + dy;
                if (building.InBounds(door.DoorstepX, cy, door.DoorstepZ) && building.At(door.DoorstepX, cy, door.DoorstepZ) != 0)
                {
                    Error(where, $"Door '{door.Id}' doorstep [{door.DoorstepX},{door.DoorstepY},{door.DoorstepZ}] is blocked at y={cy}.");
                    break;
                }
            }
        }

        // 6. Rooms (must be hollow air volume when hollow=true)
        HashSet<string> roomIds = [];
        foreach (ChaosRoomSpec room in building.Meta.Rooms)
        {
            string where = $"chaos.rooms.{room.Id}";
            if (string.IsNullOrWhiteSpace(room.Id))
                Error("chaos.rooms", "Every room must have a fixed non-empty id.");
            else if (!roomIds.Add(room.Id))
                Error(where, $"Duplicate room id '{room.Id}'.");
            if (storeyIds.Count > 0 && !storeyIds.Contains(room.Storey))
                Error(where, $"Room '{room.Id}' references unknown storey '{room.Storey}'.");
            if (room.MaxX <= room.MinX || room.MaxY <= room.MinY || room.MaxZ <= room.MinZ)
            {
                Error(where, $"Room '{room.Id}' bounds [{room.MinX},{room.MinY},{room.MinZ}]..[{room.MaxX},{room.MaxY},{room.MaxZ}] are empty.");
                continue;
            }

            if (building.Meta.Hollow)
            {
                long totalCells = 0, airCells = 0;
                for (int y = Math.Max(0, room.MinY); y < Math.Min(building.SizeY, room.MaxY); y++)
                for (int z = Math.Max(0, room.MinZ); z < Math.Min(building.SizeZ, room.MaxZ); z++)
                for (int x = Math.Max(0, room.MinX); x < Math.Min(building.SizeX, room.MaxX); x++)
                {
                    totalCells++;
                    if (building.At(x, y, z) == 0) airCells++;
                }
                if (totalCells > 0 && (double)airCells / totalCells < 0.50)
                    Error(where, $"Hollow building room '{room.Id}' is only {(100.0 * airCells / totalCells):0.#}% open air (must be >= 50%).");
            }
        }

        // 7. Multi-storey climbable stairs check (for hollow multi-storey buildings)
        if (building.Meta.Hollow && building.Meta.Storeys.Count > 1)
        {
            List<ChaosStoreySpec> ordered = [.. building.Meta.Storeys.OrderBy(s => s.Y)];
            for (int i = 0; i < ordered.Count - 1; i++)
            {
                if (!HasClimbableRoute(building, ordered[i].Y, ordered[i + 1].Y))
                    Error($"chaos.storeys.{ordered[i + 1].Id}", $"No climbable stair route connects storey '{ordered[i].Id}' (y={ordered[i].Y}) to '{ordered[i + 1].Id}' (y={ordered[i + 1].Y}).");
            }
        }

        // 8. Spots: unique IDs, clear standing headroom, solid floor beneath
        HashSet<string> spotIds = [];
        foreach (ChaosSpotSpec spot in building.Meta.Spots)
        {
            string where = $"chaos.spots.{spot.Id}";
            if (string.IsNullOrWhiteSpace(spot.Id))
                Error("chaos.spots", "Every spot must have a fixed non-empty id.");
            else if (!spotIds.Add(spot.Id))
                Error(where, $"Duplicate spot id '{spot.Id}'.");

            if (string.IsNullOrWhiteSpace(spot.GoodFor))
                Error(where, $"Spot '{spot.Id}' must declare what it is goodFor (e.g. sleep, work, shoot, rest).");
            if (string.IsNullOrWhiteSpace(spot.ForWhom))
                Error(where, $"Spot '{spot.Id}' must declare forWhom (e.g. resident, guest, keeper, defender).");
            if (!ValidSides.Contains(spot.Facing))
                Error(where, $"Spot '{spot.Id}' facing '{spot.Facing}' must be north, east, south, or west.");
            if (storeyIds.Count > 0 && !storeyIds.Contains(spot.Storey))
                Error(where, $"Spot '{spot.Id}' references unknown storey '{spot.Storey}'.");

            if (spot.Indoor)
            {
                if (!building.InBounds(spot.X, spot.Y, spot.Z))
                {
                    Error(where, $"Indoor spot '{spot.Id}' at [{spot.X},{spot.Y},{spot.Z}] lies outside building bounds.");
                    continue;
                }
                if (spot.Y > 0 && building.At(spot.X, spot.Y - 1, spot.Z) == 0)
                    Error(where, $"Indoor spot '{spot.Id}' at [{spot.X},{spot.Y},{spot.Z}] has no solid floor directly underneath.");
            }

            for (int dy = 0; dy < headroomCubes; dy++)
            {
                int cy = spot.Y + dy;
                if (building.InBounds(spot.X, cy, spot.Z) && building.At(spot.X, cy, spot.Z) != 0)
                {
                    Error(where, $"Spot '{spot.Id}' at [{spot.X},{spot.Y},{spot.Z}] is obstructed by a solid cube at y={cy}.");
                    break;
                }
            }
        }

        // 9. Structural grounding: every cube must be 6-connected to y == 0 (no floating geometry)
        int unsupported = ChaosBuildingDestruction.CountUnsupportedCubes(building.Grid, building.SizeX, building.SizeY, building.SizeZ);
        if (unsupported > 0)
            Warn("layers", $"{unsupported} solid cube(s) are not structurally connected to the ground (y=0).");

        return problems;
    }

    private static bool HasClimbableRoute(ChaosBuilding b, int fromY, int toY)
    {
        int sx = b.SizeX, sy = b.SizeY, sz = b.SizeZ;
        int minHead = Math.Max(2, (int)MathF.Floor(1.5f / b.CubeSize));
        bool[] visited = new bool[sx * sy * sz];
        Queue<(int X, int Y, int Z)> q = new();

        bool Standable(int x, int y, int z)
        {
            if (x < 0 || x >= sx || y < 0 || y >= sy || z < 0 || z >= sz) return false;
            if (y > 0 && b.At(x, y - 1, z) == 0) return false;
            for (int dy = 0; dy < minHead; dy++)
                if (y + dy < sy && b.At(x, y + dy, z) != 0) return false;
            return true;
        }

        // Seed from all standable air cells on fromY
        for (int z = 0; z < sz; z++)
        for (int x = 0; x < sx; x++)
        {
            if (!Standable(x, fromY, z)) continue;
            int idx = (fromY * sz + z) * sx + x;
            visited[idx] = true;
            q.Enqueue((x, fromY, z));
        }

        ReadOnlySpan<(int Dx, int Dz)> dirs = [(1, 0), (-1, 0), (0, 1), (0, -1)];
        int maxStep = Math.Max(1, (int)MathF.Round(0.25f / b.CubeSize)); // up to 25 cm step height (2 cubes at 12.5 cm, 4 at 6.25 cm)

        while (q.Count > 0)
        {
            (int x, int y, int z) = q.Dequeue();
            if (y == toY) return true;

            foreach ((int dx, int dz) in dirs)
            {
                int nx = x + dx, nz = z + dz;
                if ((uint)nx >= (uint)sx || (uint)nz >= (uint)sz) continue;
                for (int dy = -maxStep; dy <= maxStep; dy++)
                {
                    int ny = y + dy;
                    if ((uint)ny >= (uint)sy) continue;
                    int idx = (ny * sz + nz) * sx + nx;
                    if (visited[idx]) continue;
                    if (!Standable(nx, ny, nz)) continue;
                    visited[idx] = true;
                    q.Enqueue((nx, ny, nz));
                }
            }
        }
        return false;
    }
}
