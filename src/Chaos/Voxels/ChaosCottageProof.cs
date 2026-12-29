using Chaos.Buildings;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// Flat plot for the Buildings tab and headless checks. BuildHouse also runs
// in the clearing. Its buried footings, detached garden and moving door
// are deliberately outside the sculptable, above-grade volume.
internal sealed record CottageProof(ChaosBuilding Model, ChaosBuildingPalette Paint, int ZeroX, int ZeroZ,
    IReadOnlyList<ChaosBuildingProblem> Problems, uint[] Leaf);

internal sealed partial class ChaosCottage
{
    internal static CottageProof Prove(CottagePlan plan)
    {
        CubeCanvas c = new(0, 0, 0, plan, (_, _) => 0);
        uint[] leaf = BuildHouse(c);
        int minX = 0, minZ = 0, maxX = 0, maxZ = 0, maxY = 0;
        SortedSet<uint> slots = [];
        Visit((x, y, z, slot) =>
        {
            minX = Math.Min(minX, x);
            minZ = Math.Min(minZ, z);
            maxX = Math.Max(maxX, x);
            maxZ = Math.Max(maxZ, z);
            maxY = Math.Max(maxY, y);
            slots.Add(slot);
        });
        int sx = maxX - minX + 1, sz = maxZ - minZ + 1, sy = maxY + 1;
        byte[] grid = new byte[sx * sz * sy];
        Dictionary<uint, byte> indices = [];
        Dictionary<string, ChaosRoleMaterial> colours = [];
        foreach (uint slot in slots)
        {
            indices[slot] = (byte)(indices.Count + 1);
            string role = SurfaceRole(slot);
            colours.Add($"{role}_{slot}", new(role, slot, $"#{ChaosCottagePalette.Colour(slot):X6}"));
        }
        Visit((x, y, z, slot) => grid[(y * sz + z - minZ) * sx + x - minX] = indices[slot]);
        int east = plan.East, rear = plan.Rear;
        ChaosSpotSpec Spot(string id, string use, int x, int z, string facing) =>
            new(id, id, use, plan.Household.Trade, "ground", x - minX, 2, z - minZ, facing, true);
        // Keep the crank aisle available for citizens. No actor mesh,
        // animation or population is attached to these positions.
        ChaosSpotSpec Station(string id, int x) => new(id, id, "work", "operator", "ground",
            x - minX, 2, -20 - minZ, "north", true);
        // Preserve the named uses as furniture moves. Each mark is
        // where a person stands, on the accessible side of the fixture.
        ChaosSpotSpec[] spots = plan.RoomLayout switch
        {
            "council" => [Spot("desk", "work", 3, -5, "south"), Spot("settle", "rest", -21, 31, "south"),
                Spot("hearth", "warm", -29, 4, "west"), Spot("dresser", "store", 27, 26, "east")],
            "silkyard" => [Spot("desk", "work", 22, -7, "east"), Spot("settle", "rest", -21, 24, "south"),
                Spot("hearth", "warm", -29, 4, "west"), Spot("dresser", "store", 8, 24, "south")],
            "wheelwright" => [Spot("desk", "work", 8, -12, "east"), Spot("settle", "rest", -20, 22, "south"),
                Spot("hearth", "warm", -29, 4, "west"), Spot("dresser", "store", 11, 11, "east")],
            "sailmill" => [Spot("desk", "work", 7, -13, "east"), Spot("settle", "rest", -20, 22, "south"),
                Spot("hearth", "warm", -29, 4, "west"), Spot("dresser", "store", 6, 23, "south")],
            "stillroom" => [Spot("desk", "work", -27, -8, "north"), Spot("settle", "rest", -20, 26, "south"),
                Spot("hearth", "warm", -27, 7, "west"), Spot("still", "work", 31, 10, "south")],
            "kiln" => [Spot("desk", "work", 9, -5, "south"), Spot("settle", "rest", -20, 19, "south"),
                Spot("hearth", "warm", -27, 6, "west"), Spot("rack", "store", 35, 2, "east")],
            "bindery" => [Spot("desk", "work", -21, -6, "north"), Spot("settle", "rest", -20, 25, "south"),
                Spot("hearth", "warm", -27, 7, "west"), Spot("press", "work", 45, 10, "south")],
            "tollhouse" => [Spot("desk", "work", 26, -4, "south"), Spot("settle", "rest", -10, 33, "west"),
                Spot("hearth", "warm", -28, 1, "west"), Spot("chest", "store", 18, 33, "south")],
            "fieldoffice" => [Spot("desk", "work", 9, 2, "south"), Spot("settle", "rest", -11, -13, "west"),
                Spot("hearth", "warm", -27, 6, "west"), Spot("chart", "work", 56, 15, "south")],
            "station" => [Spot("desk", "work", -26, 14, "south"), Spot("settle", "rest", 21, -12, "east"),
                Spot("tickets", "work", 26, 17, "north"), Spot("mail", "store", 0, 34, "south")],
            "warehouse" => [Spot("desk", "work", 16, -20, "east"), Spot("settle", "rest", -13, -16, "west"),
                Spot("weigh", "work", 0, 21, "south"), Spot("stock", "store", -24, 22, "west")],
            "lodgings" => [Spot("desk", "work", 13, -17, "east"), Spot("settle", "rest", -11, 25, "west"),
                Spot("stove", "warm", -20, -15, "west"), Spot("locker", "store", 1, 27, "south")],
            "works" => [Spot("desk", "work", -32, 16, "south"), Spot("settle", "rest", -25, -22, "west"),
                Spot("press", "work", 26, 7, "south"), Spot("tools", "store", 43, -11, "north")],
            "bungalow" => [Spot("desk", "work", -25, -22, "south"), Spot("settle", "rest", 5, 30, "east"),
                Spot("cabinet", "store", -24, 27, "south"), Spot("press", "work", 19, -18, "east")],
            "portico" => [Spot("desk", "work", -26, -29, "south"), Spot("settle", "rest", 18, -14, "east"),
                Spot("table", "rest", 3, 16, "south"), Spot("dresser", "store", 33, 33, "east")],
            "gallery" => [Spot("desk", "work", -18, 4, "south"), Spot("plans", "store", -22, 33, "south"),
                new("settle", "Settee", "rest", plan.Household.Trade, "upper", -27 - minX, GalleryFloor, 4 - minZ, "west", true),
                new("writing", "Writing desk", "work", plan.Household.Trade, "upper", -12 - minX, GalleryFloor, 25 - minZ, "south", true)],
            "lodge" => [Spot("desk", "work", 32, -16, "north"), Spot("settle", "rest", -26, 23, "south"),
                Spot("hearth", "warm", -23, -13, "west"), Spot("dresser", "store", 55, 21, "east")],
            "astrolabe" => [Spot("desk", "work", -27, -13, "north"), Spot("settle", "rest", 35, -14, "north"),
                Spot("hearth", "warm", 3, 10, "south"), Spot("dresser", "store", -30, 27, "west")],
            "ember" => [Spot("desk", "work", 44, -9, "north"), Spot("settle", "rest", -29, -9, "west"),
                Spot("hearth", "warm", 7, 30, "west"), Spot("dresser", "store", 44, 30, "east")],
            "pump" => [Spot("desk", "work", 16, 12 + rear, "south"), Spot("settle", "rest", 30, 3 + rear, "east"),
                Spot("dresser", "store", -28, 11 + rear, "west")],
            "lift" => [Spot("desk", "work", 21 + east, 11 + rear, "south"), Spot("settle", "rest", -11, 12 + rear, "south"),
                Spot("dresser", "store", -24, 8 + rear, "west")],
            "exchange" => [Spot("desk", "work", -12, 6, "south"), Spot("settle", "rest", 28, 12 + rear, "south"),
                Spot("dresser", "store", 6, 19 + rear, "south")],
            "cacao" => [Spot("desk", "work", -13, 19, "south"), Spot("settle", "rest", -24, -16, "north"),
                Spot("hearth", "warm", -26, 6, "west"), Spot("dresser", "store", 32, 14, "south")],
            "raincourt" => [Spot("desk", "work", 32, 31, "south"), Spot("settle", "rest", -26, -14, "north"),
                Spot("hearth", "warm", -27, 6, "west"), Spot("dresser", "store", -22, 32, "south")],
            "dyeworks" => [Spot("desk", "work", 24, -11, "north"), Spot("settle", "rest", -23, -16, "north"),
                Spot("hearth", "warm", -27, 2, "west"), Spot("dresser", "store", 28, 26, "south")],
            "signal" => [Spot("desk", "work", -12, 26, "south"), Spot("settle", "rest", -29, -13, "north"),
                Spot("hearth", "warm", -27, 6, "west"), Spot("dresser", "store", 32, 19, "east")],
            "teahouse" => [Spot("desk", "work", 26, -19, "east"), Spot("settle", "rest", 21, 27, "south"),
                Spot("hearth", "warm", -27, 10, "west"), Spot("dresser", "store", 37, 17, "east")],
            "post" => [Spot("desk", "work", 9, 5, "south"), Spot("settle", "rest", 32, -19, "east"),
                Spot("hearth", "warm", -28, 8, "west"), Spot("dresser", "store", 28, 39, "east")],
            "silk" => [Spot("desk", "work", 40, 12, "south"), Spot("settle", "rest", -18, -17, "north"),
                Spot("hearth", "warm", -27, 8, "west"), Spot("dresser", "store", -17, 23, "south")],
            "cistern" => [Spot("desk", "work", -25, -10, "north"), Spot("settle", "rest", -17, 25, "south"),
                Spot("hearth", "warm", -27, 8, "west"), Spot("dresser", "store", 27, -8, "east")],
            "customs" => [Spot("desk","work",19,-17,"south"), Spot("settle","rest",22,18+rear,"south"),
                Spot("hearth","warm",-30,8,"west"), Spot("dresser","store",-27,-2,"north")],
            "packet" => [Spot("desk","work",19,6+rear,"south"), Spot("settle","rest",-15,-6,"west"),
                Spot("hearth","warm",-30,8,"west"), Spot("dresser","store",16,-14,"north")],
            "baths" => [Spot("desk","work",-15,-19,"west"), Spot("settle","rest",-22,15+rear,"south"),
                Spot("hearth","warm",-30,8,"west"), Spot("dresser","store",22,16,"south")],
            "yali" => [Spot("desk","work",11,-10,"east"), Spot("settle","rest",-22,11+rear,"south"),
                Spot("hearth","warm",-30,8,"west"), Spot("dresser","store",27+east,12,"east")],
            "coffee" => [Spot("desk","work",22,-8,"east"), Spot("settle","rest",-20,18,"south"),
                Spot("hearth","warm",-30,8,"west"), Spot("dresser","store",22,7,"east")],
            "mercer" => [Spot("desk","work",4,-8,"east"), Spot("settle","rest",-21,18,"south"),
                Spot("hearth","warm",-30,8,"west"), Spot("dresser","store",30,16,"east")],
            "chandler" => [Spot("desk","work",-11,-20,"west"), Spot("settle","rest",16,18,"south"),
                Spot("hearth","warm",-30,8,"west"), Spot("dresser","store",27,1,"east")],
            _ => [Spot("desk", "work", 2 + plan.DeskX, -1 + plan.DeskZ, "south"),
                Spot("settle", "rest", -21, 20 + rear, "south"), Spot("hearth", "warm", -30, 8, "west"),
                Spot("dresser", "store", 31 + east, 14 + plan.DeskZ, "east")]
        };
        if (plan.DeadLabour)
        {
            List<ChaosSpotSpec> floor = [.. spots];
            for (int i = 0; i < plan.MachineBays; i++)
            {
                int x = ShiftMotion.BayX(plan, i);
                floor.Add(Station($"bay_{i}_left", x - 7));
                floor.Add(Station($"bay_{i}_right", x + 7));
            }
            spots = [.. floor];
        }
        ChaosRoomSpec Room(string id, string name, int left, int front, int right, int back) =>
            new(id, name, "ground", left - minX, 2, front - minZ, right - minX, 37, back - minZ);
        int right = 49 + east, back = 37 + rear;
        ChaosRoomSpec[] rooms = plan.Partition is { } wall
            ? [Room("hall", wall.Front, -50, -36, wall.Spine ? wall.At : right, wall.Spine ? back : wall.At),
               Room("inner", wall.Inner, wall.Spine ? wall.Back : -50, wall.Spine ? -36 : wall.Back, right, back)]
            : [Room("hall", plan.RoomLayout == "kiln" ? "Throwing room" : plan.Caravan ? plan.Form.Name : "Hearth room", -50, -36, right, back)];
        ChaosStoreySpec[] storeys = [new("ground", plan.Partition.HasValue ? "Hall and inner room" : "Furnished hall", 2, 37)];
        if (plan.Railway && plan.RoomLayout != null)
        {
            int height = FurnishedRoom.RailwayCeiling(plan.RoomLayout);
            storeys = [new("ground", "Railway premises", 2, height - 2)];
            rooms = rooms.Select(r => r with { MaxY = height }).ToArray();
        }
        if (plan.RoomLayout == "gallery")
        {
            storeys = [new("ground", "Survey office", 2, Storey - 2), new("upper", "Living quarters", GalleryFloor, 43)];
            rooms = [Room("hall", "Drawing office", -50, -36, right, back),
                new("salon", "Upstairs salon", "upper", -50 - minX, GalleryFloor, -36 - minZ,
                    right - minX, 92, back - minZ)];
        }
        const string paintId = "cottage";
        var paint = new ChaosBuildingPalette(paintId, "Cottage", plan.Form.Name, plan.Household.Means, colours);
        var palettes = new ChaosBuildingPaletteSet(paintId, new() { [paintId] = paint });
        var meta = new ChaosBuildingMeta("cottage", plan.Form.Name, sx * VoxelSize, sz * VoxelSize,
            "north", paintId, 16, true, storeys,
            [new("front", "Porch", "door", "north", -11 - minX, 3, -40 - minZ,
                DoorWidth, 30, -2 - minX, 3, -46 - minZ)],
            rooms, spots, null);
        const string alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        var building = new ChaosBuilding(plan.Id, plan.Form.Name, VoxelSize, sx, sy, sz, [.. colours.Keys],
            alphabet[..slots.Count].ToCharArray(), grid, meta);
        List<ChaosBuildingProblem> problems = ChaosBuildingValidator.Check(building, palettes);
        CheckAisles(building, -2 - minX, -32 - minZ, problems);
        if (plan.RoomLayout == "gallery")
            CheckAisles(building, StairCentre + east - minX, 44 - minZ, problems, GalleryFloor);
        return new(building, paint, -minX, -minZ, problems, leaf);

        void Visit(Action<int, int, int, uint> emit)
        {
            foreach (var ((cx, cy, cz), cells) in c.Chunks)
            {
                if (cy < 0) continue;
                for (int i = 0; i < cells.Length; i++)
                {
                    if (cells[i] == 0) continue;
                    emit(cx * ChunkEdge + i % ChunkEdge, cy * ChunkEdge + i / ChunkEdge % ChunkEdge,
                        cz * ChunkEdge + i / (ChunkEdge * ChunkEdge), cells[i]);
                }
            }
        }
    }

    // A clear cell at a chair is useless if the furniture traps it. Erode
    // the walkable floor by a standing person's width, then walk from the door.
    internal static void CheckAisles(ChaosBuilding b, int startX, int startZ, List<ChaosBuildingProblem> problems, int floor = 2)
    {
        bool[,] clear = new bool[b.SizeX, b.SizeZ];
        for (int z = 0; z < b.SizeZ; z++)
        for (int x = 0; x < b.SizeX; x++)
        {
            if (b.At(x, floor - 1, z) == 0) continue;
            int y = floor;
            while (y < floor + 28 && b.At(x, y, z) == 0) y++;
            clear[x, z] = y == floor + 28;
        }
        bool Fits(int x, int z)
        {
            for (int dz = -4; dz <= 4; dz++)
            for (int dx = -4; dx <= 4; dx++)
                if (dx*dx + dz*dz <= 16 && !clear[x + dx, z + dz]) return false;
            return true;
        }
        bool[,] reached = new bool[b.SizeX, b.SizeZ];
        Queue<(int X, int Z)> toVisit = new();
        void Step(int x, int z)
        {
            if (x < 4 || z < 4 || x >= b.SizeX - 4 || z >= b.SizeZ - 4 || reached[x,z] || !Fits(x,z)) return;
            reached[x,z] = true;
            toVisit.Enqueue((x,z));
        }
        Step(startX, startZ);
        while (toVisit.TryDequeue(out var p))
        {
            Step(p.X + 1, p.Z);
            Step(p.X - 1, p.Z);
            Step(p.X, p.Z + 1);
            Step(p.X, p.Z - 1);
        }
        foreach (var spot in b.Meta.Spots)
            if (spot.Y == floor && !reached[spot.X, spot.Z])
                problems.Add(new("error", $"spots.{spot.Id}", "No clear aisle from the entrance or landing."));
    }

    // Voxel Lab snapshots use the ordinary role surfaces. The preview uses
    // the exact cottage swatches, retaining different colours within a role.
    private static string SurfaceRole(uint slot) => slot switch
    {
        StoneQuoin or ChimneyCap or Freestone => "quoin",
        RedStock or PurpleStock or BuffStock or ArchBrick or Clinker => "brick",
        Tile => "wall",
        Patina => "roof_trim",
        Copper or Porcelain => "trim",
        Charge or Phosphor or Core => "window_glass",
        Pitch => "iron",
        BakedClay => "brick",
        Alabaster => "wall_upper",
        Lapis or Peacock or Turquoise => "roof_trim",
        Pearl or Gilt or OchreTile or Garnet or Cobalt => "trim",
        HoneyGlass or Starlight or Flame => "window_glass",
        Night => "window_frame",
        Limewash => "wall_upper",
        RiverBrick => "brick",
        TilePan or TileRoll => "roof",
        Ink => "window_frame",
        Elm => "beam",
        Lacquer or Biscuit or BrassEdge => "trim",
        Paper or Gauze or Signal or GaugeWater => "window_glass",
        Boiler => "iron",
        Dye or Reed => "shutter",
        Limestone or Footing or ShellLime => "wall",
        BlueGreen or Lagoon or Maize or RedEarth or Oxblood or Bronze => "trim",
        Basalt => "roof_trim",
        Ironwood => "beam",
        PitchBlack => "iron",
        SunCloth => "shutter",
        Felt or Fleece or FeltShade => "wall",
        Russet or Woad or Mulberry or IndigoCloth or Saffron or Lake => "roof_trim",
        Larch or SplitAsh or Tar => "beam",
        Buckle or Cord => "trim",
        Dune => "floor",
        Stove => "iron",
        OxbloodBoard or Carmine or SlateBlue or Butter or WharfStone => "wall",
        Pile => "beam",
        Lace or Locket or StoveTile or Ensign => "trim",
        BottleTin => "roof",
        CopperSeam => "roof_trim",
        Jetty or Salt => "floor",
        Cinder => "chimney",
        Bilge => "iron",
        LanternPane or SeaGlass => "window_glass",
        Stone or StoneDark or StoneMoss or Bluestone or ChaosRoomSlot.Fieldstone => "wall",
        Plaster or PlasterWarm or Weatherboard or Sand or OchreWash or ChaosRoomSlot.Lime => "wall_upper",
        Shingle or ShingleDark or ShingleMoss or Zinc or Seam or RoofSlate or RidgeSlate => "roof",
        Timber or TimberDark or ChaosRoomSlot.Joist => "beam",
        DoorWood or Teak or GoodsDoor => "door",
        WindowGlow or LanternGlow or UpperGlass or ClearGlass or Sash or SkyGlass or SmokedGlass or LamplitGlass => "window_glass",
        WindowLead => "window_frame",
        ShutterGreen or Louver or DeepGreen => "shutter",
        ChimneyBrick or ChaosRoomSlot.Brick or ChaosRoomSlot.Soot => "chimney",
        Flagstone or SlateFlag or Deck or TerraceStone or ChaosRoomSlot.Paving or ChaosRoomSlot.Floor or ChaosRoomSlot.Slate => "floor",
        Iron or Ivory or CastIron or Enamel or ClockFace or ChaosRoomSlot.Frame or ChaosRoomSlot.Brass => "trim",
        _ => "crate",
    };
}
