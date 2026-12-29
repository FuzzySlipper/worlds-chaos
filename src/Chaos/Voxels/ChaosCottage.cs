using System.Diagnostics;
using System.Numerics;
using Chaos.Land;
using Chaos.Buildings;
using Rusty.Engine;
using RustyWorlds.Land;

namespace Chaos.Voxels;

/// <summary>Snapshot of the wilderness cottage placement and build metrics.</summary>
internal readonly record struct ChaosCottageReadout(
    double WorldX,
    double FloorY,
    double WorldZ,
    int Chunks,
    ulong SolidVoxels,
    int ReliefMaterials,
    double BuildMs);

/// <summary>
/// Exploratory 3D VGA pixel-art wilderness cottage situated inside <see cref="ChaosVoxelCountry"/>.
/// Built in its own 6.25 cm (<c>0.0625 m</c>) <c>GreedyCubes</c> <see cref="SpatialSession"/> with
/// 3.125 cm half-cube surface relief (<see cref="ChaosCottagePalette"/>): round coursed fieldstone turret
/// with conical shingle spire, jettied half-timbered upper storey with inset plaster bays, overhanging
/// shingled gable roof with front dormer, stepped stone &amp; brick chimney, covered porch with recessed
/// paneled door &amp; flickering wrought-iron lantern, winding flagstone path, roofed wishing well,
/// fenced kitchen garden, woodpile, barrel, and climbing ivy.
/// </summary>
internal sealed partial class ChaosCottage : IDisposable
{
    internal const float VoxelSize = 0.0625f; // 6.25 cm (16 cubes per metre; 3.125 cm half-cube relief)
    internal const int PerMetre = 16;
    internal const int ChunkEdge = 32;        // 2.0 m chunks (divides 64 m RebaseQuantum cleanly)
    internal const int ChunkVolume = ChunkEdge * ChunkEdge * ChunkEdge;
    internal const ulong DoorId = 90_100;
    internal const int DoorWidth = 19;
    internal const int DoorHeight = 33;
    internal const int DoorDepth = 3;
    internal const int TurretX = 54, TurretZ = -32, TurretRadius = 26;
    internal const int WellX = -76, WellZ = -98, WellRadius = 14;
    private const int DormerX = -26;
    private const int DormerHalfWidth = 14;
    private const int TileCourse = 3;

    /// <summary>Radius around the cottage anchor kept clear of generated forest trees so oaks frame the yard cleanly.</summary>
    internal const double TreeClearRadiusMetres = 14.5;

    private readonly record struct PointLightSpec(ulong Id, Vector3 WorldPosition, Vector3 Color, float Intensity, float Radius, bool CastsShadows);

    private readonly IEngineContext engine;
    private readonly ChaosLand land;
    private readonly ChaosCottagePalette palette;
    private readonly SpatialSession session;
    private readonly VoxelScenePresentation presentation;
    private readonly List<IDisposable> owned = [];
    private readonly List<(Light Handle, PointLightSpec Spec)> lights = [];
    private readonly List<(Vector3 WorldMin, Vector3 WorldMax)> scatterExclusionWorldBoxes = [];

    private readonly int originVx;
    private readonly int floorVy;
    private readonly int originVz;
    private readonly int chunkCount;
    private bool disposed;

    private readonly CottageComparison? comparison;

    internal ChaosCottage(IEngineContext engine, ChaosLand land, long initialOriginX, long initialOriginZ,
        CottagePlan? plan = null, CottageComparison? comparison = null)
    {
        this.engine = engine;
        this.land = land;
        Plan = plan ?? CottageRules.Load(ChaosBuildingLibrary.Default.RootDirectory).Pick(land.Seed);

        long started = Stopwatch.GetTimestamp();
        (double cx, double cy, double cz) = comparison?.Harbour is { } port
            ? (port.X, port.Floor, port.Z) : FindWildernessClearing(land);
        this.comparison = comparison;
        WorldX = cx - (comparison?.CentreOffset ?? 0);
        FloorY = cy + (IsFort ? HeightsPlan.Lift : 0);
        WorldZ = cz + (IsFort ? HeightsPlan.Side : 0);
        originVx = (int)Math.Round(WorldX * PerMetre);
        floorVy = (int)Math.Round(FloorY * PerMetre);
        originVz = (int)Math.Round(WorldZ * PerMetre);
        if (comparison?.Camp == true)
            this.comparison = comparison = GroundCamp(comparison);

        // Approach along the garden path looking south (+Z, yaw 180).
        double approach = comparison?.Approach ?? 14.5;
        Site = new ChaosSite("cottage", Plan.Form.Name, ChaosSiteKind.Outpost, 0, cx - 0.5, cz - approach, land.HeightAt(cx - 0.5, cz - approach), 1.0);
        ApproachYawDegrees = comparison == null ? 178f : 180f;

        palette = Keep(new ChaosCottagePalette(engine, originVx, floorVy, originVz, Plan, comparison));
        session = Keep(engine.Spatial.CreateSession(new SpatialSessionConfig(VoxelSize, ChunkEdge, VoxelSurfaceMode.GreedyCubes)));
        engine.Voxel.ConfigureVertexOcclusion(new VoxelVertexOcclusionRequest(session, ChaosCottagePalette.CornerShade));
        engine.Voxel.ConfigureMaterialOcclusion(new VoxelMaterialOcclusionRequest(session, ChaosCottagePalette.Occlusion));
        presentation = Keep(engine.VoxelScenePresentation.ProjectScene(new(session, palette.Bindings)));

        // Rebase before admission so local coordinates match ChaosVoxelCountry immediately.
        ApplyOriginInternal(initialOriginX, initialOriginZ, updateLights: false);

        CubeCanvas canvas = new(originVx, floorVy, originVz, Plan, GroundLocalY);
        BuildCottageAndYard(canvas);
        PrepareShift();
        chunkCount = AdmitCanvas(canvas);
        PlantFlowers();
        engine.VoxelScenePresentation.RefreshScene(presentation);

        // Create warm cottage point lights (porch lantern + window spills).
        CreatePointLights(initialOriginX, initialOriginZ);

        // Build world-space grass scatter exclusion boxes (cottage footprint, turret, porch, well, path slabs).
        BuildScatterExclusions();

        BuildMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    internal CottagePlan Plan { get; }
    internal ChaosSite Site { get; }
    internal float ApproachYawDegrees { get; }
    internal double WorldX { get; }
    internal double FloorY { get; }
    internal double WorldZ { get; }
    internal double BuildMilliseconds { get; }
    internal SpatialSession Session => session;
    internal VoxelScenePresentation Presentation => presentation;
    internal Appearance FrontDoor { get; private set; } = null!;
    internal Vector3 HingeWorld { get; private set; }

    // The hinge is on the interior corner. The grid includes the straps
    // on the front face, so its origin swings around that corner as well.
    internal Transform DoorPose(long originX, long originZ, float angle)
    {
        Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -angle);
        Vector3 hinge = HingeWorld - new Vector3(originX, 0, originZ);
        return new(hinge + Vector3.Transform(new Vector3(0, 0, -DoorDepth * VoxelSize), turn), turn, Vector3.One);
    }

    internal AppearanceFact ClosedDoorFact(long originX, long originZ) =>
        new(DoorId, false, 0, DoorPose(originX, originZ, 0), FrontDoor, true, RenderLayer.Scene);

    internal void ShowClosedDoor(long originX, long originZ) =>
        engine.Graphics.PublishSnapshot([ClosedDoorFact(originX, originZ)]);

    internal bool HasStreetClearing => comparison?.Neighbours.Length > 1;
    internal bool IsFort => comparison?.Fort != null;
    internal bool IsCamp => comparison?.Camp == true;
    internal PorteLanding? Harbour => comparison?.Harbour;
    internal bool HasWideClearing => IsFort || IsCamp || Harbour != null;
    internal List<(Vector3 Min, Vector3 Max)> SiteBounds { get; } = [];
    internal double ClearingZ => WorldZ - (IsFort ? HeightsPlan.Side : 0);
    internal double ClearingX => WorldX + (comparison?.CentreOffset ?? 0);
    internal const double StreetHalfWidth = 19, StreetFront = -20, StreetBack = 8;

    /// <summary>Keep the clearing and approach free of trees when the frontage changes.</summary>
    internal bool ExcludesTree(double wx, double wz)
    {
        double dx = wx - ClearingX;
        double dz = wz - ClearingZ;
        if (HasWideClearing && Math.Abs(dx) < 36 && dz is > -54 and < 36) return true;
        if (HasStreetClearing && dz is > StreetFront and < StreetBack && Math.Abs(dx) < StreetHalfWidth) return true;
        if (dx * dx + dz * dz < TreeClearRadiusMetres * TreeClearRadiusMetres) return true;
        // Keep the front meadow approach path open for an unobstructed establishing view of the cottage.
        if (dz < -6.0 && dz > -24.0 && Math.Abs(dx) < 7.5) return true;
        return false;
    }

    /// <summary>Returns axis-aligned scatter exclusion boxes in the current local origin space so meadow grass hugs the stone foundation without poking through floors.</summary>
    internal VoxelSceneScatterExclusion[] LocalScatterExclusions(long originX, long originZ)
    {
        VoxelSceneScatterExclusion[] boxes = new VoxelSceneScatterExclusion[scatterExclusionWorldBoxes.Count];
        for (int i = 0; i < scatterExclusionWorldBoxes.Count; i++)
        {
            (Vector3 wMin, Vector3 wMax) = scatterExclusionWorldBoxes[i];
            boxes[i] = new VoxelSceneScatterExclusion(
                new Vector3(wMin.X - originX, wMin.Y, wMin.Z - originZ),
                new Vector3(wMax.X - originX, wMax.Y, wMax.Z - originZ));
        }
        return boxes;
    }

    /// <summary>Rebases the cottage session and its warm point lights in lockstep with <see cref="ChaosVoxelCountry"/>.</summary>
    internal void RebaseOrigin(long originX, long originZ, bool refresh = true)
    {
        if (disposed) return;
        ApplyOriginInternal(originX, originZ, updateLights: true, refreshPresentation: refresh);
    }

    internal ChaosCottageReadout Readout()
    {
        VoxelSceneReadout r = engine.Voxel.ReadScene(new VoxelSceneReadRequest(session));
        return new ChaosCottageReadout(WorldX, FloorY, WorldZ, chunkCount, r.SolidVoxelCount, palette.ReliefMaterialCount, BuildMilliseconds);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (uint slot in plantedSlots)
            engine.VoxelScenePresentation.RemoveScatter(new(presentation, slot));
        for (int i = owned.Count - 1; i >= 0; i--) owned[i].Dispose();
    }

    private void ApplyOriginInternal(long originX, long originZ, bool updateLights, bool refreshPresentation = true)
    {
        using WorldOriginPrepared prepared = engine.WorldOrigin.Prepare(
            new WorldOriginPrepareRequest(session, originX, 0, originZ, ReadOnlyMemory<WorldOriginEntityRow>.Empty));
        engine.WorldOrigin.Commit(new WorldOriginCommitRequest(prepared));
        if (refreshPresentation) engine.VoxelScenePresentation.RefreshScene(presentation);

        if (!updateLights) return;
        foreach ((Light handle, PointLightSpec spec) in lights)
        {
            engine.Graphics.UpdateLight(new LightUpdateRequest(handle, BuildPointLight(spec, originX, originZ)));
        }
    }

    private void CreatePointLights(long originX, long originZ)
    {
        PointLightSpec[] specs =
        [
            // Hanging porch lantern right beside the recessed oak front door: warm cozy candle wash without blowing out stonework.
            Plan.HasVeranda
                ? new(5201, WorldFromLocalCube(-2, 32, -64), new(1f, .58f, .23f), .18f, 1.7f, CastsShadows: false)
                : new(5201, WorldFromLocalCube(15f, 29f, -55f), new(1f, .68f, .28f), 2.1f, 6.5f, CastsShadows: true),
            // Gentle amber window spill kissing the sill, shutters, and flower box.
            new(5202, WorldFromLocalCube(-34f, 22f, -49f), new Vector3(1.00f, 0.64f, 0.24f), 0.85f, 4.5f, CastsShadows: false),
            // Subtle turret lancet glow on the curved stonework & ivy.
            new(5203, WorldFromLocalCube(58f + Plan.East, 24f, -64f), new Vector3(1.00f, 0.66f, 0.26f), 0.75f, 4.2f, CastsShadows: false),
            // Soft upper dormer candle spill.
            new(5204, WorldFromLocalCube(-26f, 68f, -44f), new Vector3(1.00f, 0.66f, 0.26f), 0.55f, 4.0f, CastsShadows: false),
            new(5205, WorldFromLocalCube(-39, 10, 8), new(1f, .36f, .095f), 3.6f, 3.2f, CastsShadows: true),
        ];

        foreach (PointLightSpec spec in specs)
        {
            if ((spec.Id == 5202 && Plan.Form.IsStudy)
                || (spec.Id == 5203 && !Plan.Form.Turret) || (spec.Id == 5204 && !Plan.Form.Dormer)
                || (spec.Id == 5201 && !Plan.Form.Porch)) continue;
            Light handle = Keep(engine.Graphics.CreateLight(BuildPointLight(spec, originX, originZ)));
            lights.Add((handle, spec));
        }
        ulong id = 5220;
        LightBays(Plan, 0);
        foreach (var n in comparison?.Neighbours ?? []) LightBays(n.Home, n.X);
        if (ShopWalk is { } walk)
            foreach (int x in walk.Lamps)
            {
                var pos = WorldFromLocalCube(x, 35, -51 - WalkDepth);
                PointLightSpec spec = new(id++, pos, new(1f,.59f,.25f), .58f, 2.9f, false);
                lights.Add((Keep(engine.Graphics.CreateLight(BuildPointLight(spec, originX, originZ))), spec));
            }

        void LightBays(CottagePlan home, int offset)
        {
            if (home.Form.Urban == "ember")
            {
                var pos = WorldFromLocalCube(offset - 1 + home.East / 2, 99, home.Rear / 2);
                PointLightSpec spec = new(id++, pos, new(1f, .32f, .07f), .43f, 2.1f, false);
                lights.Add((Keep(engine.Graphics.CreateLight(BuildPointLight(spec, originX, originZ))), spec));
            }
            if (!home.DeadLabour) return;
            for (int i = 0; i < home.MachineBays; i++)
            {
                int x = ShiftMotion.BayX(home, i);
                PointLightSpec spec = new(id++, WorldFromLocalCube(offset + x, 31, -55),
                    new(.52f, .69f, .62f), .17f, 2.1f, false);
                lights.Add((Keep(engine.Graphics.CreateLight(BuildPointLight(spec, originX, originZ))), spec));
            }
        }
    }

    private static LightRequest BuildPointLight(PointLightSpec spec, long originX, long originZ)
    {
        Vector3 localPos = new(spec.WorldPosition.X - originX, spec.WorldPosition.Y, spec.WorldPosition.Z - originZ);
        return new LightRequest(
            spec.Id, false, 0,
            new LightDescriptor(
                LightKind.Point, spec.Color, spec.Intensity, true,
                localPos, Vector3.UnitY, false, spec.Radius, 0, 0, 0,
                spec.CastsShadows ? LightShadowIntent.Requested : default) with
            {
                ShadowResolution = 1024,
                ShadowSoft = true,
            });
    }

    private void BuildScatterExclusions()
    {
        if (IsCamp)
        {
            AddExclusionBox(-4.4f, -4, -4.6f, 4.6f, 12, 4.8f);
            foreach (var n in comparison!.Neighbours)
            {
                float x = n.X * VoxelSize, z = n.Z * VoxelSize;
                AddExclusionBox(x-4, -9, z-4, x+4, 10, z+4);
            }
            return;
        }
        if (Harbour != null)
        {
            AddExclusionBox(-34, -15, -12, 34, 18, 21);
            return;
        }
        if (IsFort)
        {
            AddExclusionBox(-31, -30, -46, 31, 25, 19);
            return;
        }
        if (ShopWalk is { } walk)
            AddExclusionBox(walk.Left * VoxelSize, -3, (-61-WalkDepth)*VoxelSize, walk.Right*VoxelSize, 4, -3.5f);
        void ClearFrontage(CottagePlan home, float dx)
        {
            float front = home.DeadLabour || home.Canal ? -4.32f : home.Celestial ? -4.05f : -2.95f;
            AddExclusionBox(dx - 3.7f, -3, front, dx + 3.65f + home.East * VoxelSize, 10, 2.84f + home.Rear * VoxelSize);
        }
        // Main cottage + porch + chimney + woodpile footprint.
        if (Plan.IsUrban) ClearFrontage(Plan, 0);
        else
            AddExclusionBox(-6.0f, -3.0f, -4.4f, 6.4f + Plan.East * VoxelSize, 8.0f, 3.6f + Plan.Rear * VoxelSize);
        foreach (var next in comparison?.Neighbours ?? [])
        {
            float dx = next.X * VoxelSize;
            if (next.Home.HasVeranda) AddExclusionBox(dx - 5.65f, -3, -5.1f, dx + 5.6f, 10, 4.2f);
            else if (next.Home.IsUrban) ClearFrontage(next.Home, dx);
            else AddExclusionBox(dx - 4.2f, -3, -4.3f, dx + 5.1f, 8, 3.4f);
        }
        if (Plan.Form.Turret) AddExclusionBox(1.8f, -3.0f, -4.6f, 5.8f + Plan.East * VoxelSize, 8.0f, -0.4f);
        if (Plan.HasVeranda)
            AddExclusionBox(-5.65f, -3, -5.05f, 5.6f + Plan.East * VoxelSize, 8, 3.1f + Plan.Rear * VoxelSize);
        else if (!Plan.IsUrban)
        {
            // Wishing well curb and kitchen garden.
            AddExclusionBox(-6.0f, -3.0f, -7.4f, -3.5f, 4.0f, -5.0f);
            AddExclusionBox(1.8f, -3.0f, -10.0f, 6.8f, 3.0f, -5.2f);
        }
        // Winding flagstone path corridor.
        for (int step = 0; step < 12; step++)
        {
            float zMetres = -4.2f - step * 0.85f;
            float xMetres = PathCenterXMetres(zMetres);
            AddExclusionBox(xMetres - 0.85f, -3.0f, zMetres - 0.55f, xMetres + 0.85f, 3.0f, zMetres + 0.55f);
        }
    }

    private void AddExclusionBox(float minLx, float minLy, float minLz, float maxLx, float maxLy, float maxLz)
    {
        scatterExclusionWorldBoxes.Add((
            new Vector3((float)WorldX + minLx, (float)FloorY + minLy, (float)WorldZ + minLz),
            new Vector3((float)WorldX + maxLx, (float)FloorY + maxLy, (float)WorldZ + maxLz)));
    }

    private Vector3 WorldFromLocalCube(float lx, float ly, float lz) =>
        new((originVx + lx) * VoxelSize, (floorVy + ly) * VoxelSize, (originVz + lz) * VoxelSize);

    private int GroundLocalY(int lx, int lz)
    {
        double wx = (originVx + lx + 0.5) * VoxelSize;
        double wz = (originVz + lz + 0.5) * VoxelSize;
        double ground = ChaosVoxelPitch.Snap(land.HeightAt(wx, wz), ChaosVoxelPitch.Medium);
        return (int)Math.Round(ground * PerMetre) - floorVy;
    }

    private static float PathCenterXMetres(float zMetres)
    {
        float t = Math.Clamp((-zMetres - 3.8f) / 10.5f, 0f, 1f);
        return -0.25f + MathF.Sin(t * 2.6f) * 0.85f - t * 0.35f;
    }

    // =========================================================================
    // ARCHITECTURAL CONSTRUCTION (6.25 cm cubes; front faces -Z toward viewer)
    // =========================================================================

    private static uint[] BuildHouse(CubeCanvas c, bool winter = false)
    {
        var plan = c.Plan;
        if (plan.Shop) return BuildPorteShop(c, winter);
        if (plan.Porte) return BuildPorteHouse(c, winter);
        if (plan.Caravan) return BuildCaravanHouse(c);
        if (plan.Heights) return BuildHeightsHouse(c);
        if (plan.Canal) return BuildCanalShop(c);
        if (plan.Celestial) return BuildCourtHouse(c);
        if (plan.DeadLabour) return BuildMunicipalWorks(c);
        if (plan.IsUrban) return BuildQuayHouse(c);
        if (plan.HasVeranda) return BuildVerandaHouse(c);
        const int x0 = -56, z0 = -42;
        int x1 = TurretX + plan.East, z1 = plan.BackWall;
        const int wallThick = 5;    // 31.25 cm solid stone & timber walls
        const int groundTop = 40;   // 2.50 m ground floor height
        const int upperTop = 66;    // 4.125 m eaves plate height
        int ridgeY = 114 + plan.Rear / 2;

        // 1. Deep stone foundation & ground-floor fieldstone walls (with battered plinth & quoins).
        BuildFoundationAndGroundWalls(c, x0, x1, z0, z1, wallThick, groundTop);

        // 2. Jettied timber-framed upper storey with recessed inset plaster panels & diagonal braces.
        BuildUpperTimberStorey(c, x0, x1, z0, z1, wallThick, groundTop, upperTop, ridgeY);

        // 3. Steep overhanging shingled roof, exposed rafter tails, scalloped bargeboards & mossy ridge.
        BuildPitchedRoof(c, x0, x1, z0, z1, upperTop, ridgeY);

        // 4. Front roof dormer poking out over the right-hand bay.
        if (plan.Form.Dormer) BuildFrontDormer(c, centerX: DormerX, baseZ: z0 - 2, baseY: upperTop - 4);

        // 5. Recessed mullioned bay windows with stone sills, oak lintels, sage shutters & flower boxes.
        // Ground-floor front windows look straight into the furnished room through see-through leaded glass.
        BuildInsetWindow(c, centerX: -34, baseY: 14, wallZ: z0, halfW: 11, height: 18, inwardDirZ: +1, withShutters: plan.Form.Shutters, withFlowerBox: plan.Form.FlowerBox, clearGlass: true);
        if (!plan.Form.Turret)
            BuildInsetWindow(c, 32 + plan.East, 14, z0, 9, 16, +1, plan.Form.Shutters, false, clearGlass: true);
        // Back wall windows (+Z).
        BuildInsetWindow(c, centerX: -24, baseY: 14, wallZ: z1, halfW: 9, height: 16, inwardDirZ: -1, withShutters: plan.Form.Shutters, withFlowerBox: false);
        BuildInsetWindow(c, centerX: plan.EastWindow, baseY: 14, wallZ: z1, halfW: 9, height: 16, inwardDirZ: -1, withShutters: plan.Form.Shutters, withFlowerBox: false);
        // Right gable (-X) upper attic window.
        BuildSideInsetWindow(c, wallX: x0 - 2, centerZ: -16, baseY: 46, halfW: 7, height: 14, inwardDirX: +1);
        // Left gable (+X) upper window behind turret.
        BuildSideInsetWindow(c, wallX: x1 + 2, centerZ: 14, baseY: 46, halfW: 7, height: 14, inwardDirX: -1);

        // 6. Covered timber porch, recessed paneled oak front door, stone steps & hanging wrought-iron lantern.
        uint[] door = BuildPorchAndDoorway(c, centerX: -2, wallZ: z0);

        // 7. Round fieldstone turret on the front-left (+X, -Z) with uneven coursed stones, arched lancets & conical spire.
        if (plan.Form.Turret) BuildStoneTurret(c, x1, TurretZ, TurretRadius, wallTop: 76, spireTop: 144);

        // 8. Tall stepped stone & Flemish-brick chimney on the right gable (-X).
        BuildSteppedChimney(c, wallX: x0, centerZ: 8, topY: 132 + plan.Rear / 2);

        // 9. Furnish the ground floor inside the existing shell.
        BuildRoom(c);
        return door;
    }

    private void BuildCottageAndYard(CubeCanvas c)
    {
        uint[] cells = BuildHouse(c, Harbour?.Frozen == true);
        SiteBounds.AddRange(c.RoomBounds);
        HingeWorld = WorldFromLocalCube(-11, 3, -37);
        MeshResource doorMesh = Keep(engine.Graphics.CreateCubeMesh(new CubeMeshRequest(
            new(DoorWidth, DoorHeight, DoorDepth), VoxelSize, default, cells, palette.Bindings)
            { CornerOcclusion = ChaosCottagePalette.CornerShade, SeeThroughSlots = ChaosCottagePalette.SeeThroughSlots, Relief = true }));
        FrontDoor = Keep(engine.Graphics.CreateMeshAppearance(doorMesh));

        // 10. Living wilderness yard: winding flagstones, roofed stone well, fenced kitchen garden, firewood shelter, barrel, bench & climbing ivy!
        if (Harbour is { } port) BuildPorteQuay(c, port);
        else if (IsCamp) PitchCamp(c);
        else if (comparison?.Fort != null) BuildFort(c, comparison.Fort);
        else BuildFlagstonePath(c);
        if (Plan.Caravan) RoundRoomBounds();
        bool sharedWalk = Plan.Canal && comparison?.Neighbours is { Length: > 0 } row && row.All(n => n.Home.Canal);
        foreach (var next in comparison?.Neighbours ?? []) Neighbour(next);
        if (sharedWalk) ShopWalk = PaveStreet(c, comparison!.Neighbours);
        if (Plan.IsUrban && !IsFort && Harbour == null) StreetSteps = ExtendSteps(c);
        if (!Plan.Form.IsStudy)
        {
            BuildWishingWell(c, WellX, WellZ);
            BuildKitchenGardenAndFence(c, xStart: 28, xEnd: 108, zNear: -80, zFar: -156);
            BuildFirewoodAndBarrel(c, wallX: -56, wallZ: -42);
            BuildGardenBench(c, cx: -42, cz: -96);
            if (Plan.Ivy) BuildClimbingIvy(c);
        }
        BuildRoomDetails();
        RegisterDetails();

        void Neighbour(CottageNeighbour next)
        {
            var neighbour = next.Home;
            int dx = next.X;
            var other = new CubeCanvas(originVx + dx, floorVy + next.Y, originVz + next.Z, neighbour,
                (x, z) => IsFort || Harbour != null ? 0 : GroundLocalY(x + dx, z + next.Z) - next.Y) { Chunks = c.Chunks };
            uint[] leaf = BuildHouse(other, Harbour?.Frozen == true);
            // Only the visited house has a live latch. The neighbouring
            // facades include their closed leaves on the same cube grid.
            for (int z = 0; z < DoorDepth; z++)
            for (int y = 0; y < DoorHeight; y++)
            for (int x = 0; x < DoorWidth; x++)
            {
                uint slot = leaf[x + DoorWidth * (y + DoorHeight*z)];
                if (slot != 0) other.Set(x-11, y+3, z-40, slot);
            }
            if (sharedWalk || IsFort || Harbour != null) return;
            if (!IsCamp) BuildFlagstonePath(other);
            if (neighbour.IsUrban) ExtendSteps(other);
            if (neighbour.Ivy) BuildClimbingIvy(other, dx);
        }
    }

    private static void BuildFoundationAndGroundWalls(CubeCanvas c, int x0, int x1, int z0, int z1, int thick, int topY)
    {
        // Deep foundation skirt extending 40 cubes (2.5 m) below FloorY so hilly ground never exposes gaps.
        for (int z = z0 - 2; z <= z1 + 2; z++)
        for (int x = x0 - 2; x <= x1 + 2; x++)
        {
            bool outerSkirt = x < x0 || x > x1 || z < z0 || z > z1;
            bool inWallBand = x < x0 + thick || x > x1 - thick || z < z0 + thick || z > z1 - thick;
            if (!inWallBand) continue;

            int groundY = c.Ground(x, z);
            int lowY = Math.Min(-36, groundY - 12);

            if (outerSkirt)
            {
                // Battered stone plinth around the outside, rising to ly = 6.
                for (int y = lowY; y <= 6; y++)
                {
                    uint slot = y == 6
                        ? ChaosCottageSlot.StoneQuoin
                        : (y <= groundY + 4 && Hash01(x / 3, y / 2, z / 3, 17) < 0.34f
                            ? ChaosCottageSlot.StoneMoss
                            : ChaosCottageSlot.StoneDark);
                    c.Set(x, y, z, slot);
                }
                continue;
            }

            // Fill stone wall up to topY with coursed block variation and occasional mossy damp near ground.
            for (int y = lowY; y < topY; y++)
            {
                uint slot;
                if (y <= 6)
                {
                    slot = y <= groundY + 3 && Hash01(x / 3, y / 2, z / 3, 23) < 0.32f
                        ? ChaosCottageSlot.StoneMoss
                        : ChaosCottageSlot.StoneDark;
                }
                else
                {
                    int course = y / 5;
                    int block = ((x + z) + (course % 2) * 4) / 7;
                    float h = Hash01(block, course, (x == x0 || x == x1) ? 1 : 2, 31);
                    if (y < groundY + 6 && h < 0.14f) slot = ChaosCottageSlot.StoneMoss;
                    else if (h < 0.12f) slot = ChaosCottageSlot.StoneDark;
                    else if (h > 0.94f) slot = ChaosCottageSlot.StoneQuoin;
                    else slot = ChaosCottageSlot.Stone;
                }
                c.Set(x, y, z, slot);
            }
        }

        // Alternating proud dressed corner quoins on the three non-turret corners.
        (int cx, int cz, int sx, int sz)[] corners =
        [
            (x0, z0, -1, -1),
            (x0, z1, -1, +1),
            (x1, z1, +1, +1),
        ];
        foreach ((int cx, int cz, int sx, int sz) in corners)
        {
            for (int band = 0; band < 6; band++)
            {
                int y0 = 7 + band * 5;
                int y1 = Math.Min(y0 + 5, topY - 1);
                bool longAlongX = band % 2 == 0;
                int lenX = longAlongX ? 8 : 5;
                int lenZ = longAlongX ? 5 : 8;
                // Proud 1-cube outer quoin lip so corners read with crisp architectural masonry steps.
                for (int y = y0; y < y1; y++)
                {
                    for (int i = 0; i < lenX; i++)
                        c.Set(cx - sx * i, y, cz + sz, ChaosCottageSlot.StoneQuoin);
                    for (int j = 0; j < lenZ; j++)
                        c.Set(cx + sx, y, cz - sz * j, ChaosCottageSlot.StoneQuoin);
                    c.Set(cx + sx, y, cz + sz, ChaosCottageSlot.StoneQuoin);
                }
            }
        }
    }

    private static void BuildUpperTimberStorey(CubeCanvas c, int x0, int x1, int z0, int z1, int thick, int groundTop, int upperTop, int ridgeY)
    {
        // Projecting oak bressummer jetty (2 cubes = 12.5 cm proud of ground stone walls on front, back & sides).
        int jx0 = x0 - 2, jx1 = x1 + 2;
        int jz0 = z0 - 2, jz1 = z1 + 2;

        // Carved oak corbel brackets tucked beneath the jetty along front (-Z) and back (+Z).
        for (int x = x0 + 2; x <= x1 - 2; x += 14)
        {
            foreach (int zFace in (int[])[z0, z1])
            {
                int dir = zFace == z0 ? -1 : +1;
                c.Box(x, groundTop - 6, zFace + dir, x + 3, groundTop - 3, zFace + dir + 1, ChaosCottageSlot.TimberDark);
                c.Box(x, groundTop - 3, zFace + dir, x + 3, groundTop, zFace + dir * 2 + (dir > 0 ? 1 : 0), ChaosCottageSlot.TimberDark);
            }
        }

        // Continuous oak jetty sill beam (bressummer) wrapping all 4 walls.
        c.HollowBox(jx0, groundTop - 1, jz0, jx1 + 1, groundTop + 3, jz1 + 1, wallThick: 4, ChaosCottageSlot.TimberDark);

        // Upper storey walls (ly = groundTop + 3 .. upperTop):
        // Plaster sits 1 cube recessed behind the proud oak framing so EVERY plaster bay forms its own
        // isolated flat patch, activating InsetPlasterRelief (3.125 cm border-5 inset panels!).
        int px0 = jx0 + 1, px1 = jx1 - 1;
        int pz0 = jz0 + 1, pz1 = jz1 - 1;
        c.HollowBox(px0, groundTop + 3, pz0, px1 + 1, upperTop, pz1 + 1, wallThick: thick - 1, ChaosCottageSlot.Plaster);

        // Top oak wall plate under the eaves.
        c.HollowBox(jx0, upperTop - 3, jz0, jx1 + 1, upperTop + 1, jz1 + 1, wallThick: 4, ChaosCottageSlot.TimberDark);

        // Vertical timber bay studs on front & back walls (splitting plaster into crisp ~1.25 m bays).
        int[] frontBackStuds = [jx0, -38, -18, 2, 22, 42, .. c.Plan.East >= 16 ? new[] { 58 } : Array.Empty<int>(), jx1 - 2];
        foreach (int sx in frontBackStuds)
        {
            c.Box(sx, groundTop + 2, jz0, sx + 3, upperTop, jz0 + 3, ChaosCottageSlot.Timber);
            c.Box(sx, groundTop + 2, jz1 - 2, sx + 3, upperTop, jz1 + 1, ChaosCottageSlot.Timber);
        }

        // Mid-height horizontal oak timber rail on front & back (subdivides bays into upper/lower inset plaster panels!).
        c.Box(jx0, groundTop + 13, jz0, jx1 + 1, groundTop + 15, jz0 + 2, ChaosCottageSlot.Timber);
        c.Box(jx0, groundTop + 13, jz1 - 1, jx1 + 1, groundTop + 15, jz1 + 1, ChaosCottageSlot.Timber);

        // Diagonal 45-degree oak wind braces in corner bays (classic half-timbered silhouette!).
        DrawDiagonalBraceZ(c, jx0 + 2, groundTop + 3, +1, 10, jz0, ChaosCottageSlot.Timber);
        DrawDiagonalBraceZ(c, jx1 - 3, groundTop + 3, -1, 10, jz0, ChaosCottageSlot.Timber);
        DrawDiagonalBraceZ(c, jx0 + 2, groundTop + 3, +1, 10, jz1 - 1, ChaosCottageSlot.Timber);
        DrawDiagonalBraceZ(c, jx1 - 3, groundTop + 3, -1, 10, jz1 - 1, ChaosCottageSlot.Timber);

        // Side vertical studs along west (-X) & east (+X) walls.
        int[] sideStuds = [jz0, -22, 0, 22, .. c.Plan.Rear >= 8 ? new[] { 40 } : Array.Empty<int>(), jz1 - 2];
        foreach (int sz in sideStuds)
        {
            c.Box(jx0, groundTop + 2, sz, jx0 + 3, upperTop, sz + 3, ChaosCottageSlot.Timber);
            c.Box(jx1 - 2, groundTop + 2, sz, jx1 + 1, upperTop, sz + 3, ChaosCottageSlot.Timber);
        }
        c.Box(jx0, groundTop + 13, jz0, jx0 + 2, groundTop + 15, jz1 + 1, ChaosCottageSlot.Timber);
        c.Box(jx1 - 1, groundTop + 13, jz0, jx1 + 1, groundTop + 15, jz1 + 1, ChaosCottageSlot.Timber);

        // Triangular timbered gable walls on west (-X) and east (+X) rising from upperTop to ridgeY.
        int halfSpan = (jz1 - jz0) / 2;
        int zMid = (jz0 + jz1) / 2;
        for (int y = upperTop; y < ridgeY; y++)
        {
            int inset = y - upperTop;
            int minZ = zMid - (halfSpan - inset);
            int maxZ = zMid + (halfSpan - inset);
            if (minZ > maxZ) break;

            for (int z = minZ; z <= maxZ; z++)
            {
                // PlasterWarm inset face with dark oak king-post, collar beam & diagonal gable struts proud by 1 cube!
                bool isCollar = y >= upperTop + 18 && y < upperTop + 21;
                bool isKingPost = Math.Abs(z - zMid) <= 1;
                bool isDiag = Math.Abs(Math.Abs(z - zMid) - (y - upperTop)) <= 1 && y < upperTop + 20;
                bool isGableBeam = isCollar || isKingPost || isDiag;

                foreach (int sideX in (int[])[px0, px1 - 2])
                {
                    c.Box(sideX, y, z, sideX + 3, y + 1, z + 1, ChaosCottageSlot.PlasterWarm);
                }

                if (isGableBeam)
                {
                    c.Box(jx0, y, z, jx0 + 2, y + 1, z + 1, ChaosCottageSlot.Timber);
                    c.Box(jx1 - 1, y, z, jx1 + 1, y + 1, z + 1, ChaosCottageSlot.Timber);
                }
            }
        }
    }

    private static void DrawDiagonalBraceZ(CubeCanvas c, int startX, int startY, int dirX, int length, int z, uint slot)
    {
        for (int i = 0; i < length; i++)
        {
            int x = startX + dirX * i;
            int y = startY + i;
            c.Box(x, y, z, x + 2, y + 2, z + 2, slot);
        }
    }

    // Offset alternate courses. The colour varies by tile, while damp marks
    // cross several courses at the eaves and on the sheltered pitch.
    private static uint RoofTile(CubeCanvas c, int along, int rise, bool sheltered, int seed)
    {
        int course = rise / TileCourse;
        int tile = (int)MathF.Floor((along + (course & 1) * 2) / 4f);
        float kiln = Hash01(tile, course, 0, seed);
        float damp = Hash01((int)MathF.Floor(along / 17f), course / 3, 1, seed);
        float moss = (sheltered ? .19f : .045f) + (course < 2 ? .14f : 0f);
        if (damp < moss * c.Plan.Weathering && kiln < .76f) return ChaosCottageSlot.ShingleMoss;
        return course == 0 || kiln < .16f ? ChaosCottageSlot.ShingleDark : ChaosCottageSlot.Shingle;
    }

    private static void BuildPitchedRoof(CubeCanvas c, int x0, int x1, int z0, int z1, int upperTop, int ridgeY)
    {
        int rx0 = x0 - 10, rx1 = x1 + 10; // generous 62.5 cm gable overhang
        int zMid = (z0 + z1) / 2;
        int halfWallSpan = (z1 - z0) / 2 + 2;
        int eaveReach = halfWallSpan + 11; // generous ~69 cm front/back overhang

        // Exposed dark oak rafter tails tucked under front & back eaves every 12 cubes.
        for (int x = rx0 + 4; x <= rx1 - 4; x += 12)
        {
            for (int r = 0; r < 14; r++)
            {
                int ry = upperTop - 10 + r;
                int dz = eaveReach - r;
                c.Box(x, ry, zMid - dz, x + 2, ry + 2, zMid - dz + 2, ChaosCottageSlot.TimberDark);
                c.Box(x, ry, zMid + dz - 1, x + 2, ry + 2, zMid + dz + 1, ChaosCottageSlot.TimberDark);
            }
        }

        // Four cubes thick. Keep damp tiles in runs where the dormer meets the slope.
        for (int x = rx0; x <= rx1; x++)
        {
            bool isBargeboard = x <= rx0 + 1 || x >= rx1 - 1;
            for (int step = 0; step <= eaveReach; step++)
            {
                int yBase = (upperTop - 10) + step;
                if (yBase > ridgeY + 2) break;

                int zFront = zMid - (eaveReach - step);
                int zBack = zMid + (eaveReach - step);

                // Subtle 1-cube organic eave sag/stagger on non-bargeboard shingles.
                int eaveSkip = (!isBargeboard && step == 0 && Hash01(x / 3, 1, 0, 71) < 0.35f) ? 1 : 0;
                if (eaveSkip != 0) continue;

                foreach (int z in (int[])[zFront, zBack])
                {
                    bool sheltered = z > zMid || (c.Plan.Form.Dormer && Math.Abs(x - DormerX) < DormerHalfWidth + 6 && step < 18);
                    uint tile = RoofTile(c, x, step, sheltered, z > zMid ? 77 : 79);
                    for (int t = 0; t < 4; t++)
                    {
                        bool trim = t == 0 || (isBargeboard && t < 3);
                        c.Set(x, yBase + t, z, trim ? ChaosCottageSlot.TimberDark : tile);
                    }
                }
            }
        }

        // The exposed ridge dries first.
        int capY = (upperTop - 10) + eaveReach;
        for (int x = rx0; x <= rx1; x++)
        {
            uint capSlot = Hash01(x / 6, 0, 0, 83) < .2f ? ChaosCottageSlot.Shingle : ChaosCottageSlot.ShingleDark;
            c.Box(x, capY + 2, zMid - 2, x + 1, capY + 6, zMid + 3, capSlot);
        }
        foreach (int endX in (int[])[rx0, rx1 - 1])
        {
            // Carved oak gable spike finial rising above the ridge peak.
            c.Box(endX, capY + 5, zMid - 1, endX + 2, capY + 14, zMid + 2, ChaosCottageSlot.TimberDark);
            c.Box(endX, capY + 14, zMid, endX + 2, capY + 18, zMid + 1, ChaosCottageSlot.Iron);
        }
    }

    private static void BuildFrontDormer(CubeCanvas c, int centerX, int baseZ, int baseY)
    {
        const int halfW = DormerHalfWidth;
        const int height = 18;
        int zFront = baseZ - 2;
        int zBack = baseZ + 22;

        // Dormer timber cheeks & recessed plaster sides.
        c.Box(centerX - halfW, baseY, zFront, centerX + halfW + 1, baseY + height, zBack, ChaosCottageSlot.PlasterWarm);
        // Timber corner posts & header.
        c.Box(centerX - halfW - 1, baseY, zFront - 1, centerX - halfW + 2, baseY + height + 1, zFront + 2, ChaosCottageSlot.TimberDark);
        c.Box(centerX + halfW - 1, baseY, zFront - 1, centerX + halfW + 2, baseY + height + 1, zFront + 2, ChaosCottageSlot.TimberDark);
        c.Box(centerX - halfW - 1, baseY + height - 2, zFront - 1, centerX + halfW + 2, baseY + height + 1, zFront + 2, ChaosCottageSlot.TimberDark);

        // Recessed leaded glowing dormer window (facing -Z).
        BuildInsetWindow(c, centerX, baseY + 2, zFront, halfW: 8, height: 13, inwardDirZ: +1, withShutters: false, withFlowerBox: c.Plan.Form.FlowerBox);

        // Steep mini-shingled pitched dormer roof + timber gable triangle.
        int roofSpan = halfW + 5;
        for (int z = zFront - 5; z <= zBack + 4; z++)
        {
            bool isTrim = z <= zFront - 4;
            for (int dx = -roofSpan; dx <= roofSpan; dx++)
            {
                int rise = roofSpan - Math.Abs(dx);
                int y = baseY + height - 3 + rise;
                for (int t = 0; t < 3; t++)
                {
                    uint slot = isTrim && t < 2
                        ? ChaosCottageSlot.TimberDark
                        : RoofTile(c, z, rise, dx > 0, 91);
                    c.Set(centerX + dx, y + t, z, slot);
                }
                // Fill recessed plaster gable triangle under the dormer roof.
                if (z == zFront && Math.Abs(dx) < halfW)
                {
                    for (int fy = baseY + height; fy < y; fy++)
                        c.Set(centerX + dx, fy, zFront, Math.Abs(dx) <= 1 ? ChaosCottageSlot.Timber : ChaosCottageSlot.Plaster);
                }
            }
        }
        // Dormer finial.
        c.Box(centerX, baseY + height + roofSpan - 1, zFront - 5, centerX + 1, baseY + height + roofSpan + 6, zFront - 3, ChaosCottageSlot.TimberDark);
    }

    private static void BuildInsetWindow(
        CubeCanvas c, int centerX, int baseY, int wallZ, int halfW, int height, int inwardDirZ,
        bool withShutters, bool withFlowerBox, bool clearGlass = false)
    {
        int outZ = -inwardDirZ; // direction pointing outward from wall

        // 1. Cut deep 3-cube architectural window recess + place either clear reflective glass or backlit WindowGlow behind crossed mullions.
        for (int y = baseY; y < baseY + height; y++)
        for (int x = centerX - halfW; x <= centerX + halfW; x++)
        {
            // Clear 2 outer cubes of recess.
            c.Set(x, y, wallZ, 0);
            c.Set(x, y, wallZ + inwardDirZ, 0);

            bool isOuterFrame = x == centerX - halfW || x == centerX + halfW || y == baseY || y == baseY + height - 1;
            bool isMidBarX = clearGlass
                ? Math.Abs(x - centerX) is 0 or 5
                : Math.Abs(x - centerX) == 0 || (Math.Abs(Math.Abs(x - centerX) - halfW / 2) == 0 && halfW >= 10);
            bool isMidBarY = clearGlass
                ? (y == baseY + 6 || y == baseY + 9 || y == baseY + 12)
                : y == baseY + height / 2 || (height >= 16 && (y == baseY + height / 3 || y == baseY + (2 * height) / 3));

            if (isOuterFrame)
            {
                c.Set(x, y, wallZ + inwardDirZ, ChaosCottageSlot.TimberDark);
                c.Set(x, y, wallZ + inwardDirZ * 2, ChaosCottageSlot.TimberDark);
            }
            else
            {
                // Leaded muntin grid proud by 1 cube in front of the glass!
                if (isMidBarX || isMidBarY)
                    c.Set(x, y, wallZ + inwardDirZ * 2, ChaosCottageSlot.WindowLead);
                else
                    c.Set(x, y, wallZ + inwardDirZ * 2, 0);

                if (clearGlass)
                {
                    c.Set(x, y, wallZ + inwardDirZ * 3, ChaosCottageSlot.ClearGlass);
                    c.Set(x, y, wallZ + inwardDirZ * 4, 0);
                }
                else
                {
                    // Keep the window head in shade and the firelight down near the sill.
                    // The short dormer has just one visible row from the path.
                    bool upper = height >= 16 && y > baseY + 2 * height / 3;
                    c.Set(x, y, wallZ + inwardDirZ * 3, upper ? ChaosCottageSlot.UpperGlass : ChaosCottageSlot.WindowGlow);
                    c.Set(x, y, wallZ + inwardDirZ * 4, ChaosCottageSlot.TimberDark);
                }
            }
        }

        // 2. Proud chamfered dressed-stone sill & heavy oak lintel.
        for (int x = centerX - halfW - 3; x <= centerX + halfW + 3; x++)
        {
            // Splayed stone sill projecting 3 cubes outward.
            for (int d = 0; d <= 3; d++)
                c.Set(x, baseY - 1, wallZ + outZ * d, ChaosCottageSlot.StoneQuoin);
            for (int d = 0; d <= 2; d++)
                c.Set(x, baseY - 2, wallZ + outZ * d, ChaosCottageSlot.StoneQuoin);

            // Heavy dark oak lintel header projecting 2 cubes outward.
            for (int y = baseY + height; y < baseY + height + 3; y++)
            for (int d = 0; d <= 2; d++)
                c.Set(x, y, wallZ + outZ * d, ChaosCottageSlot.TimberDark);
        }

        // 3. Flanking sage-green louvered shutters (each 7 cubes wide, 2 cubes thick, with wrought-iron hinges!).
        if (withShutters)
        {
            const int shutterW = 7;
            foreach (int side in (int[])[-1, +1])
            {
                int sx0 = side < 0 ? centerX - halfW - 1 - shutterW : centerX + halfW + 2;
                int sx1 = sx0 + shutterW;
                for (int y = baseY; y < baseY + height; y++)
                for (int x = sx0; x < sx1; x++)
                {
                    c.Set(x, y, wallZ + outZ, ChaosCottageSlot.ShutterGreen);
                    c.Set(x, y, wallZ + outZ * 2, ChaosCottageSlot.ShutterGreen);
                }
                // Wrought-iron hinge straps tying shutter to window frame.
                foreach (int hy in (int[])[baseY + 3, baseY + height - 4])
                {
                    int hx = side < 0 ? sx1 - 2 : sx0;
                    c.Box(hx, hy, Math.Min(wallZ + outZ, wallZ + outZ * 2), hx + 2, hy + 1, Math.Max(wallZ + outZ, wallZ + outZ * 2) + 1, ChaosCottageSlot.Iron);
                }
            }
        }

        // 4. Leave a solid rim around the two rows of planted earth.
        if (withFlowerBox)
        {
            int bx0 = centerX - halfW + 1;
            int bx1 = centerX + halfW - 1;
            int zBox1 = wallZ + outZ * 2;
            int zBox2 = wallZ + outZ * 5;
            int zMin = Math.Min(zBox1, zBox2), zMax = Math.Max(zBox1, zBox2);
            c.Box(bx0, baseY - 4, zMin, bx1 + 1, baseY, zMax + 1, ChaosCottageSlot.Timber);
            for (int x = bx0 + 1; x < bx1; x++)
            for (int d = 3; d <= 4; d++)
                c.Set(x, baseY - 1, wallZ + outZ * d, ChaosCottageSlot.WindowBoxSoil);
        }
    }

    private static void BuildSideInsetWindow(CubeCanvas c, int wallX, int centerZ, int baseY, int halfW, int height, int inwardDirX)
    {
        int outX = -inwardDirX;
        for (int y = baseY; y < baseY + height; y++)
        for (int z = centerZ - halfW; z <= centerZ + halfW; z++)
        {
            c.Set(wallX, y, z, 0);
            c.Set(wallX + inwardDirX, y, z, 0);
            bool frame = z == centerZ - halfW || z == centerZ + halfW || y == baseY || y == baseY + height - 1;
            if (frame)
            {
                c.Set(wallX + inwardDirX, y, z, ChaosCottageSlot.TimberDark);
                c.Set(wallX + inwardDirX * 2, y, z, ChaosCottageSlot.TimberDark);
            }
            else
            {
                bool bar = z == centerZ || y == baseY + height / 2;
                c.Set(wallX + inwardDirX * 2, y, z, bar ? ChaosCottageSlot.WindowLead : 0);
                c.Set(wallX + inwardDirX * 3, y, z, y > baseY + height / 2 ? ChaosCottageSlot.UpperGlass : ChaosCottageSlot.WindowGlow);
            }
        }
        // Timber sill & header.
        for (int z = centerZ - halfW - 2; z <= centerZ + halfW + 2; z++)
        {
            c.Set(wallX + outX, baseY - 1, z, ChaosCottageSlot.TimberDark);
            c.Set(wallX + outX * 2, baseY - 1, z, ChaosCottageSlot.TimberDark);
            c.Set(wallX + outX, baseY + height, z, ChaosCottageSlot.TimberDark);
            c.Set(wallX + outX, baseY + height + 1, z, ChaosCottageSlot.TimberDark);
        }
    }

    private static uint[] BuildPorchAndDoorway(CubeCanvas c, int centerX, int wallZ)
    {
        const int doorHalfW = DoorWidth / 2;
        const int doorH = DoorHeight - 1;
        const int porchHalfW = 18;
        int porchFrontZ = wallZ - (c.Plan.Shop ? 10 : 18);

        // 1. Stone porch platform & front steps adapting to real ground height.
        for (int z = porchFrontZ - 6; z <= wallZ; z++)
        for (int x = centerX - porchHalfW - 2; x <= centerX + porchHalfW + 2; x++)
        {
            int groundY = c.Ground(x, z);
            int topStep = z >= porchFrontZ ? 2 : (z >= porchFrontZ - 3 ? 0 : -2);
            if (z < porchFrontZ && Math.Abs(x - centerX) > 13) continue;
            for (int y = Math.Min(-24, groundY - 8); y <= topStep; y++)
            {
                uint slot = y == topStep ? ChaosCottageSlot.Flagstone : ChaosCottageSlot.StoneDark;
                c.Set(x, y, z, slot);
            }
        }

        // The same cubes and material relief as the wall, with the leaf
        // in its own mesh so the entrance is really clear when it swings.
        uint[] cells = new uint[DoorWidth * DoorHeight * DoorDepth];
        void Leaf(int x, int y, int z, uint slot) =>
            cells[x - centerX + doorHalfW + DoorWidth * (y - 3 + DoorHeight * z)] = slot;
        for (int y = 3; y <= 3 + doorH; y++)
        for (int x = centerX - doorHalfW - 2; x <= centerX + doorHalfW + 2; x++)
        {
            int dx = Math.Abs(x - centerX);
            int archDrop = dx > 4 ? ((dx - 4) * (dx - 4)) / 10 : 0;
            int archTop = 3 + doorH - archDrop;
            if (y > archTop + 2) continue;

            bool isSurround = dx > doorHalfW || y > archTop;
            if (isSurround)
            {
                c.Set(x, y, wallZ - 1, ChaosCottageSlot.StoneQuoin);
                c.Set(x, y, wallZ, ChaosCottageSlot.StoneQuoin);
                c.Set(x, y, wallZ + 1, ChaosCottageSlot.StoneQuoin);
                continue;
            }

            for (int z = wallZ - 2; z < wallZ + 5; z++) c.Set(x, y, z, 0);
            bool isSpyGlass = y >= 24 && y <= 29 && dx <= 3;
            bool isSpyCross = isSpyGlass && (dx == 0 || y == 26);
            uint face = isSpyGlass ? ChaosCottageSlot.WindowGlow : ChaosCottageSlot.DoorWood;
            Leaf(x, y, 1, isSpyCross ? ChaosCottageSlot.WindowLead : face);
            Leaf(x, y, 2, isSpyGlass ? face : ChaosRoomSlot.Walnut);
        }

        // Forged straps and latch backplate.
        foreach (int hy in (int[])[10, 26])
        for (int y = hy; y < hy + 2; y++)
        for (int x = 0; x < (hy == 10 ? 7 : 5); x++)
            Leaf(centerX - doorHalfW + x, y, 0, ChaosCottageSlot.Iron);
        for (int y = 19; y <= 23; y++)
        for (int x = 14; x <= 15; x++)
            Leaf(centerX - doorHalfW + x, y, 0, ChaosCottageSlot.Iron);
        if (!c.Plan.Form.Porch) return cells;

        // 3. Porch oak columns on stone plinth bases + curved knee-braces.
        foreach (int side in (int[])[-1, +1])
        {
            int px = centerX + side * (porchHalfW - 2);
            // Stone base plinth.
            c.Box(px - 1, 2, porchFrontZ - 1, px + 3, 9, porchFrontZ + 3, ChaosCottageSlot.StoneQuoin);
            // Oak post.
            c.Box(px, 9, porchFrontZ, px + 2, 38, porchFrontZ + 2, ChaosCottageSlot.TimberDark);
            // Curved knee-brace inward along X & back along Z.
            for (int i = 0; i < 6; i++)
            {
                c.Box(px - side * i, 31 + i, porchFrontZ, px - side * i + 2, 33 + i, porchFrontZ + 2, ChaosCottageSlot.Timber);
                c.Box(px, 31 + i, porchFrontZ + i, px + 2, 33 + i, porchFrontZ + i + 2, ChaosCottageSlot.Timber);
            }
        }

        // Porch tie beams & lintel.
        c.Box(centerX - porchHalfW, 37, porchFrontZ - 1, centerX + porchHalfW + 1, 40, porchFrontZ + 3, ChaosCottageSlot.TimberDark);
        c.Box(centerX - porchHalfW, 37, porchFrontZ, centerX - porchHalfW + 3, 40, wallZ + 1, ChaosCottageSlot.TimberDark);
        c.Box(centerX + porchHalfW - 2, 37, porchFrontZ, centerX + porchHalfW + 1, 40, wallZ + 1, ChaosCottageSlot.TimberDark);

        // 4. Steep mini-shingled porch gable hood!
        int roofW = porchHalfW + 4;
        for (int z = porchFrontZ - 5; z <= wallZ + 2; z++)
        {
            bool isTrim = z <= porchFrontZ - 4;
            for (int dx = -roofW; dx <= roofW; dx++)
            {
                int rise = (roofW - Math.Abs(dx)) * 9 / 10;
                int y = 37 + rise;
                for (int t = 0; t < 3; t++)
                {
                    uint slot = isTrim && t < 2
                        ? ChaosCottageSlot.TimberDark
                        : RoofTile(c, z, rise, dx > 0, 131);
                    c.Set(centerX + dx, y + t, z, slot);
                }
                // Fill gable triangle on porch front with recessed inset PlasterWarm + king-post.
                if (z == porchFrontZ && Math.Abs(dx) < porchHalfW - 1)
                {
                    for (int fy = 40; fy < y; fy++)
                        c.Set(centerX + dx, fy, porchFrontZ, Math.Abs(dx) <= 1 ? ChaosCottageSlot.TimberDark : ChaosCottageSlot.PlasterWarm);
                }
            }
        }

        // 5. Hanging wrought-iron lantern right beside the doorway (glowing flickering LanternGlow!).
        int lx = centerX + 17;
        int lz = porchFrontZ + 6;
        // Bracket arm from post/wall.
        c.Box(lx - 4, 34, lz, lx + 2, 35, lz + 1, ChaosCottageSlot.Iron);
        c.Box(lx, 33, lz, lx + 1, 37, lz + 1, ChaosCottageSlot.Iron);
        // Lantern roof cap, glowing glass core & base.
        c.Box(lx - 2, 32, lz - 2, lx + 3, 33, lz + 3, ChaosCottageSlot.Iron);
        c.Box(lx - 1, 28, lz - 1, lx + 2, 32, lz + 2, ChaosCottageSlot.LanternGlow);
        // Corner iron cage bars.
        foreach ((int ox, int oz) in ((int, int)[])[(-1, -1), (1, -1), (-1, 1), (1, 1)])
            c.Box(lx + ox, 28, lz + oz, lx + ox + 1, 32, lz + oz + 1, ChaosCottageSlot.Iron);
        c.Box(lx - 2, 27, lz - 2, lx + 3, 28, lz + 3, ChaosCottageSlot.Iron);
        return cells;
    }

    private static void BuildStoneTurret(CubeCanvas c, int cx, int cz, int radius, int wallTop, int spireTop)
    {
        // 1. Coursed fieldstone cylindrical tower with uneven hand-laid block protrusion & deep foundation.
        int reach = radius + 4;
        for (int dz = -reach; dz <= reach; dz++)
        for (int dx = -reach; dx <= reach; dx++)
        {
            float dist = MathF.Sqrt(dx * dx + dz * dz);
            if (dist > radius + 3) continue;

            int x = cx + dx, z = cz + dz;
            int groundY = c.Ground(x, z);
            int lowY = Math.Min(-36, groundY - 12);
            float angle = MathF.Atan2(dz, dx);

            for (int y = lowY; y <= wallTop; y++)
            {
                // Gentle batter flare at plinth (y <= 8) and subtle taper near eaves.
                float flare = y <= 8 ? (8 - y) * 0.22f : 0f;
                int course = (y + 100) / 5;
                int block = (int)MathF.Floor((angle + MathF.PI) * 3.8f + (course % 2) * 0.5f);
                float h = Hash01(block, course, 17, 151);
                float blockProud = y <= 8 ? 0.5f : (h > 0.78f ? 0.85f : (h < 0.18f ? -0.45f : 0f));

                float outerR = radius + flare + blockProud;
                float innerR = radius - 5.5f;

                if (dist > outerR) continue;

                // Solid floor at base & hollow interior above y = 3.
                if (y > 3 && dist < innerR)
                {
                    c.Set(x, y, z, 0);
                    continue;
                }

                uint slot;
                if (y == 8) slot = ChaosCottageSlot.StoneQuoin;
                else if (y <= groundY + 5 && Hash01(x / 3, y / 2, z / 3, 157) < 0.30f) slot = ChaosCottageSlot.StoneMoss;
                else if (h < .12f || (y <= 7 && h < .75f)) slot = ChaosCottageSlot.StoneDark;
                else if (h > .94f) slot = ChaosCottageSlot.StoneQuoin;
                else slot = ChaosCottageSlot.Stone;

                c.Set(x, y, z, slot);
            }
        }

        // 2. Corbeled stone & dark oak eaves ring beneath the conical spire.
        for (int y = wallTop - 3; y <= wallTop + 2; y++)
        {
            float rOut = radius + (y >= wallTop ? 2.5f : 1.2f);
            for (int dz = -(int)rOut - 1; dz <= (int)rOut + 1; dz++)
            for (int dx = -(int)rOut - 1; dx <= (int)rOut + 1; dx++)
            {
                float dist = MathF.Sqrt(dx * dx + dz * dz);
                if (dist >= radius - 4 && dist <= rOut)
                    c.Set(cx + dx, y, cz + dz, y >= wallTop ? ChaosCottageSlot.TimberDark : ChaosCottageSlot.StoneQuoin);
            }
        }

        // 3. Recessed arched turret lancet windows facing front (-Z) and front-left (+X/-Z).
        CarveTurretLancet(c, cx, cz, radius, angleDeg: -90f, baseY: 16, height: 18); // straight front (-Z)
        CarveTurretLancet(c, cx, cz, radius, angleDeg: -42f, baseY: 46, height: 18); // upper front-left (+X, -Z)
        CarveTurretLancet(c, cx, cz, radius, angleDeg: -135f, baseY: 46, height: 16); // upper front-right

        // 4. Steep conical shingled witch-hat spire roof + wrought-iron finial!
        int spireBaseY = wallTop + 1;
        int spireHeight = spireTop - spireBaseY;
        float eaveR = radius + 6.5f;
        for (int y = spireBaseY; y <= spireTop; y++)
        {
            float t = (y - spireBaseY) / (float)spireHeight;
            // Subtle concave bell-cast eaves flare (classic storybook fantasy spire curve!).
            float curve = MathF.Pow(1f - t, 1.18f);
            float outerR = eaveR * curve + 0.8f;
            float innerR = MathF.Max(0f, outerR - 3.6f);
            int span = (int)MathF.Ceiling(outerR) + 1;
            // Use the radius at the foot of each course around the narrowing cone.
            int rise = y - spireBaseY;
            float rowT = (rise - rise % TileCourse) / (float)spireHeight;
            float courseRadius = eaveR * MathF.Pow(1 - rowT, 1.18f);

            for (int dz = -span; dz <= span; dz++)
            for (int dx = -span; dx <= span; dx++)
            {
                float dist = MathF.Sqrt(dx * dx + dz * dz);
                if (dist > outerR || dist < innerR) continue;
                // Organic staggered shingle eaves at the bottom row.
                if (y == spireBaseY && dist > outerR - .7f && Hash01(dx / 2, dz / 2, 0, 163) < 0.35f) continue;

                int along = (int)MathF.Round(MathF.Atan2(dz, dx) * courseRadius);
                uint slot = dist < outerR - 2.3f ? ChaosCottageSlot.TimberDark
                    : RoofTile(c, along, rise, dz > 4, 167);
                c.Set(cx + dx, y, cz + dz, slot);
            }
        }

        // Wrought-iron finial spike & cross-bar topping the spire!
        c.Box(cx - 1, spireTop, cz - 1, cx + 2, spireTop + 3, cz + 2, ChaosCottageSlot.Iron);
        c.Box(cx, spireTop + 3, cz, cx + 1, spireTop + 14, cz + 1, ChaosCottageSlot.Iron);
        c.Box(cx - 3, spireTop + 8, cz, cx + 4, spireTop + 9, cz + 1, ChaosCottageSlot.Iron);
    }

    private static void CarveTurretLancet(CubeCanvas c, int cx, int cz, int radius, float angleDeg, int baseY, int height)
    {
        float rad = angleDeg * (MathF.PI / 180f);
        float nx = MathF.Cos(rad), nz = MathF.Sin(rad);
        float tx = -nz, tz = nx;

        const int halfW = 5;
        // Sample each grid cell once in the frame of the window. Rounding
        // a rotated row of points leaves loose diagonal stones in the jambs.
        for (int dx = -radius - 3; dx <= radius + 3; dx++)
        for (int dz = -radius - 3; dz <= radius + 3; dz++)
        {
            int u = (int)MathF.Round(tx * dx + tz * dz);
            int rOff = (int)MathF.Round(nx * dx + nz * dz) - radius;
            if (Math.Abs(u) > halfW + 2 || rOff < -4 || rOff > 2) continue;
            int archDrop = Math.Abs(u) > 2 ? (Math.Abs(u) - 2) * (Math.Abs(u) - 2) / 3 : 0;
            int top = height - archDrop;
            int x = cx + dx, z = cz + dz;
            for (int dy = -2; dy <= height + 2; dy++)
            {
                bool isSill = dy < 0;
                bool isSurround = Math.Abs(u) > halfW || dy > top;
                int y = baseY + dy;

                if (isSill)
                {
                    if (rOff >= -2 && rOff <= 2 && Math.Abs(u) <= halfW + 1)
                        c.Set(x, y, z, ChaosCottageSlot.StoneQuoin);
                    continue;
                }

                if (isSurround)
                {
                    if (dy <= top + 3 && rOff >= -3 && rOff <= 1 && (rOff < 1 || Math.Abs(u) <= halfW + 1))
                        c.Set(x, y, z, ChaosCottageSlot.StoneQuoin);
                    continue;
                }

                // Clear outer recess, place dark mullions + warm candlelit amber glass inside!
                if (rOff >= -1) c.Set(x, y, z, 0);
                else if (rOff == -2)
                {
                    bool bar = u == 0 || dy == height / 2;
                    c.Set(x, y, z, bar ? ChaosCottageSlot.WindowLead : 0);
                }
                else if (rOff == -3)
                {
                    c.Set(x, y, z, dy > height / 2 ? ChaosCottageSlot.UpperGlass : ChaosCottageSlot.WindowGlow);
                }
                else
                {
                    c.Set(x, y, z, ChaosCottageSlot.TimberDark);
                }
            }
        }
    }

    private static void BuildSteppedChimney(CubeCanvas c, int wallX, int centerZ, int topY)
    {
        // Broad stone hearth base tapering via two drip-ledges into a Flemish-bond red-brick flue!
        for (int y = -36; y <= topY; y++)
        {
            int halfZ = y < 44 ? 14 : (y < 76 ? 10 : 8);
            int widthX = y < 44 ? 14 : (y < 76 ? 11 : 9);
            bool isShoulder = y == 44 || y == 45 || y == 76 || y == 77;
            bool isCrown = y >= topY - 4 && y <= topY - 2;
            int extra = isCrown ? 2 : (isShoulder ? 1 : 0);

            for (int z = centerZ - halfZ - extra; z <= centerZ + halfZ + extra; z++)
            for (int x = wallX - widthX - extra; x <= wallX + 3; x++)
            {
                bool isFlueVoid = y > topY - 8 && x > wallX - widthX + 2 && x < wallX && Math.Abs(z - centerZ) < halfZ - 2;
                if (isFlueVoid)
                {
                    c.Set(x, y, z, 0);
                    continue;
                }

                uint slot;
                if (isCrown || isShoulder) slot = ChaosCottageSlot.ChimneyCap;
                else if (y < 46)
                {
                    int groundY = c.Ground(x, z);
                    slot = y <= groundY + 4 && Hash01(x / 3, y / 2, z / 3, 181) < 0.30f
                        ? ChaosCottageSlot.StoneMoss
                        : (Hash01(x / 4, y / 4, z / 4, 183) < 0.25f ? ChaosCottageSlot.StoneDark : ChaosCottageSlot.Stone);
                }
                else
                {
                    slot = ChaosCottageSlot.ChimneyBrick;
                }
                c.Set(x, y, z, slot);
            }
        }

        // Twin clay chimney pots atop the stone crown!
        foreach (int pz in (int[])[centerZ - 4, centerZ + 4])
        {
            int px = wallX - 4;
            for (int y = topY + 1; y <= topY + 9; y++)
            for (int dz = -2; dz <= 2; dz++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int r2 = dx * dx + dz * dz;
                if (r2 <= 5 && (r2 >= 2 || y <= topY + 1))
                    c.Set(px + dx, y, pz + dz, y == topY + 9 ? ChaosCottageSlot.ChimneyCap : ChaosCottageSlot.ChimneyBrick);
            }
        }

        // Wrought-iron S-shaped chimney anchor tie on the front (-Z) brick face.
        int tieZ = centerZ - 11;
        c.Box(wallX - 8, 56, tieZ, wallX - 2, 57, tieZ + 1, ChaosCottageSlot.Iron);
        c.Box(wallX - 6, 52, tieZ, wallX - 4, 61, tieZ + 1, ChaosCottageSlot.Iron);
    }

    private static void BuildFlagstonePath(CubeCanvas c)
    {
        // Winding irregular stepping flagstones leading from porch steps (z = -62) out into the meadow (z = -224).
        for (int step = c.Plan.HasVeranda ? 3 : 0; step < 19; step++)
        {
            int cz = -66 - step * 8;
            float cxMetres = PathCenterXMetres(cz * VoxelSize);
            int cx = (int)Math.Round(cxMetres * PerMetre);

            // Lay 2-3 slightly irregular chamfered flagstones across each stepping row.
            int slabs = (step % 2 == 0) ? 2 : 3;
            for (int s = 0; s < slabs; s++)
            {
                int offset = slabs == 2 ? (s == 0 ? -6 : 6) : (s - 1) * 8;
                int sx = cx + offset + (int)Math.Round((Hash01(step, s, 1, 211) - 0.5f) * 3f);
                int sz = cz + (int)Math.Round((Hash01(step, s, 2, 211) - 0.5f) * 2f);
                int rx = 3 + (Hash01(step, s, 3, 211) > 0.45f ? 1 : 0);
                int rz = 3;

                int gy = c.Ground(sx, sz);
                uint stone = Hash01(step, s, 0, 213) < .32f ? ChaosCottageSlot.SlateFlag : ChaosCottageSlot.Flagstone;
                for (int dz = -rz; dz <= rz; dz++)
                for (int dx = -rx; dx <= rx; dx++)
                {
                    // Soft chamfered corners so each stone looks hand-quarried, never a rigid rectangle.
                    if (Math.Abs(dx) == rx && Math.Abs(dz) == rz) continue;
                    int x = sx + dx, z = sz + dz;
                    int localG = c.Ground(x, z);
                    int topY = Math.Max(gy, localG) + 1;
                    for (int y = localG - 2; y <= topY; y++)
                        c.Set(x, y, z, y == topY ? stone : ChaosCottageSlot.StoneDark);
                }
            }
        }
    }

    private void BuildWishingWell(CubeCanvas c, int cx, int cz)
    {
        int baseY = GroundLocalY(cx, cz);

        // Circular stone curb with recessed interior and coping rim.
        for (int dz = -WellRadius - 1; dz <= WellRadius + 1; dz++)
        for (int dx = -WellRadius - 1; dx <= WellRadius + 1; dx++)
        {
            float dist = MathF.Sqrt(dx * dx + dz * dz);
            if (dist > WellRadius + .5f) continue;

            int x = cx + dx, z = cz + dz;
            int localG = GroundLocalY(x, z);
            int lowY = Math.Min(baseY - 10, localG - 6);

            if (dist <= 9.5f)
            {
                // Dark hollow shaft inside the well.
                for (int y = lowY; y <= baseY + 14; y++)
                    c.Set(x, y, z, y <= baseY - 2 ? ChaosCottageSlot.StoneDark : 0);
                continue;
            }

            for (int y = lowY; y <= baseY + 14; y++)
            {
                uint slot = y >= baseY + 13
                    ? ChaosCottageSlot.StoneQuoin
                    : (y <= localG + 3 && Hash01(x / 2, y / 2, z / 2, 223) < 0.35f
                        ? ChaosCottageSlot.StoneMoss
                        : (Hash01(x / 3, y / 3, z / 3, 227) < 0.28f ? ChaosCottageSlot.StoneDark : ChaosCottageSlot.Stone));
                c.Set(x, y, z, slot);
            }
        }

        // Twin oak roof posts + horizontal windlass axle + wrought-iron crank + hanging wooden bucket!
        foreach (int side in (int[])[-12, +10])
            c.Box(cx + side, baseY + 13, cz - 1, cx + side + 3, baseY + 40, cz + 2, ChaosCottageSlot.TimberDark);
        // Windlass bar & iron crank handle.
        c.Box(cx - 10, baseY + 29, cz, cx + 11, baseY + 31, cz + 2, ChaosCottageSlot.Planks);
        c.Box(cx + 13, baseY + 29, cz, cx + 16, baseY + 30, cz + 1, ChaosCottageSlot.Iron);
        c.Box(cx + 15, baseY + 25, cz, cx + 16, baseY + 30, cz + 1, ChaosCottageSlot.Iron);
        c.Box(cx + 15, baseY + 25, cz, cx + 18, baseY + 26, cz + 1, ChaosCottageSlot.Iron);
        // Rope & wooden bucket suspended over the shaft.
        c.Box(cx, baseY + 21, cz, cx + 1, baseY + 30, cz + 1, ChaosCottageSlot.Timber);
        c.Box(cx - 2, baseY + 16, cz - 2, cx + 3, baseY + 21, cz + 3, ChaosCottageSlot.Planks);
        c.Box(cx - 2, baseY + 18, cz - 2, cx + 3, baseY + 19, cz + 3, ChaosCottageSlot.Iron);

        // Pitched shingled A-frame well roof!
        for (int x = cx - 18; x <= cx + 18; x++)
        {
            bool isTrim = x <= cx - 17 || x >= cx + 17;
            for (int dz = -17; dz <= 17; dz++)
            {
                int rise = 17 - Math.Abs(dz);
                int y = baseY + 36 + rise;
                for (int t = 0; t < 2; t++)
                {
                    uint slot = isTrim && t == 0
                        ? ChaosCottageSlot.TimberDark
                        : RoofTile(c, x, rise, dz > 0, 229);
                    c.Set(x, y + t, cz + dz, slot);
                }
            }
        }
    }

    private void BuildKitchenGardenAndFence(CubeCanvas c, int xStart, int xEnd, int zNear, int zFar)
    {
        // Split-rail timber fence enclosing the kitchen garden on 4 sides (with an opening toward the path).
        DrawSplitRailFence(c, xStart, zNear, xEnd, zNear);
        DrawSplitRailFence(c, xStart, zFar, xEnd, zFar);
        DrawSplitRailFence(c, xEnd, zFar, xEnd, zNear);
        DrawSplitRailFence(c, xStart, zFar, xStart, zNear - 24); // leave open garden gate gap near the house

        // Three raised beds. Leave some bare earth between irregular groups of flowers.
        for (int bed = 0; bed < 3; bed++)
        {
            int bz0 = zFar + 10 + bed * 22;
            int bz1 = bz0 + 13;
            for (int z = bz0; z <= bz1; z++)
            for (int x = xStart + 8; x <= xEnd - 8; x++)
            {
                int gy = GroundLocalY(x, z);
                bool isEdging = x == xStart + 8 || x == xEnd - 8 || z == bz0 || z == bz1;
                if (isEdging)
                {
                    c.Box(x, gy - 2, z, x + 1, gy + 4, z + 1, ChaosCottageSlot.Timber);
                }
                else
                {
                    int mound = 2 + (int)(Hash01(x / 3, z / 3, bed, 241) * 2f);
                    int top = gy + mound - 1;
                    c.Box(x, gy - 2, z, x + 1, top + 1, z + 1, ChaosCottageSlot.GardenSoil);
                    // The low leaves spread up to four cubes from the root.
                    if (bed == 0 || x < xStart + 12 || x > xEnd - 12 || z < bz0 + 4 || z > bz1 - 4) continue;

                    // Stagger the planting centres. Only tag the top layer, so
                    // removing the root also removes the spray from that spot.
                    int along = x - xStart - 9;
                    int drift = along / 12;
                    int across = z - bz0 - (drift % 2 == 0 ? 6 : 7);
                    int dx = along % 12 - 5;
                    if (dx * dx + 2 * across * across > 35) continue;
                    uint planting = (drift + bed) % 3 == 0
                        ? ChaosCottageSlot.CalendulaSoil
                        : bed == 1 ? ChaosCottageSlot.LavenderSoil : ChaosCottageSlot.GeraniumSoil;
                    c.Set(x, top, z, planting);
                }
            }

            if (bed == 0)
            {
                int z = (bz0 + bz1) / 2;
                for (int x = xStart + 14; x <= xEnd - 14; x += 12)
                    BuildPumpkin(c, x, GroundLocalY(x, z) + 3, z, radius: 3);
            }
        }
    }

    private void DrawSplitRailFence(CubeCanvas c, int x0, int z0, int x1, int z1)
    {
        int minX = Math.Min(x0, x1), maxX = Math.Max(x0, x1);
        int minZ = Math.Min(z0, z1), maxZ = Math.Max(z0, z1);
        bool alongX = (maxX - minX) >= (maxZ - minZ);
        int length = alongX ? (maxX - minX) : (maxZ - minZ);

        for (int s = 0; s <= length; s++)
        {
            int x = alongX ? minX + s : x0;
            int z = alongX ? z0 : minZ + s;
            int gy = GroundLocalY(x, z);
            int span = s / 16;

            // Fence post every 16 cubes (1.0 m).
            if (s % 16 < 3)
            {
                int postH = 14 + (int)(Hash01(span, x0, z0, 251) * 4f);
                c.Box(x, gy - 4, z, x + (alongX ? 1 : 3), gy + postH, z + (alongX ? 3 : 1), ChaosCottageSlot.TimberDark);
            }

            // Double rustic rails with gentle sag.
            foreach (int railY in (int[])[5, 11])
            {
                int sag = (s % 16 >= 5 && s % 16 <= 11 && Hash01(span, railY, x0, 257) < 0.5f) ? -1 : 0;
                c.Box(x + (alongX ? 0 : 1), gy + railY + sag, z + (alongX ? 1 : 0),
                    x + (alongX ? 1 : 2), gy + railY + 2 + sag, z + (alongX ? 2 : 1), ChaosCottageSlot.Planks);
            }
        }
    }

    private static void BuildPumpkin(CubeCanvas c, int cx, int y, int cz, int radius)
    {
        for (int dz = -radius; dz <= radius; dz++)
        for (int dy = 0; dy <= radius + 1; dy++)
        for (int dx = -radius; dx <= radius; dx++)
        {
            float d2 = dx * dx + dz * dz + (dy - radius * 0.65f) * (dy - radius * 0.65f) * 1.45f;
            if (d2 <= radius * radius + 0.5f)
                c.Set(cx + dx, y + dy, cz + dz, ChaosCottageSlot.Pumpkin);
        }
        c.Set(cx, y + radius + 2, cz, ChaosCottageSlot.IvyDark);
        c.Set(cx + 1, y + radius + 2, cz, ChaosCottageSlot.IvyLeaf);
    }

    private void BuildFirewoodAndBarrel(CubeCanvas c, int wallX, int wallZ)
    {
        // Stacked split firewood shelter tucked neatly beside the right stone wall (-X, front of chimney).
        int wx0 = wallX - 11, wx1 = wallX - 1;
        int wz0 = wallZ + 4, wz1 = wallZ + 28;
        int baseY = GroundLocalY(wx0 + 4, wz0 + 12);

        // Timber rack posts + tiny slanted shingle lean-to roof.
        c.Box(wx0, baseY - 4, wz0, wx0 + 2, baseY + 20, wz0 + 2, ChaosCottageSlot.TimberDark);
        c.Box(wx0, baseY - 4, wz1 - 2, wx0 + 2, baseY + 20, wz1, ChaosCottageSlot.TimberDark);
        for (int z = wz0 - 2; z <= wz1 + 2; z++)
        for (int dx = 0; dx <= 12; dx++)
        {
            int ry = baseY + 20 + (dx / 2);
            c.Box(wx0 - 1 + dx, ry, z, wx0 + dx, ry + 2, z + 1, ChaosCottageSlot.ShingleDark);
        }
        // Stacked split firewood logs!
        for (int y = baseY + 1; y < baseY + 16; y++)
        for (int z = wz0 + 2; z < wz1 - 2; z++)
        for (int x = wx0 + 2; x < wx1; x++)
        {
            if (y > baseY + 12 && Hash01(x / 2, y, z / 2, 271) < 0.45f) continue;
            c.Set(x, y, z, ChaosCottageSlot.Firewood);
        }

        // Staved oak rain barrel with forged iron hoops near the front-right corner!
        int bx = wallX - 9, bz = wallZ - 6;
        int by = GroundLocalY(bx, bz);
        for (int y = by - 2; y <= by + 13; y++)
        {
            float swell = 1f - MathF.Abs((y - (by + 6f)) / 9f) * 0.22f;
            float r = 5.4f * swell;
            for (int dz = -6; dz <= 6; dz++)
            for (int dx = -6; dx <= 6; dx++)
            {
                float d = MathF.Sqrt(dx * dx + dz * dz);
                if (d > r || (y == by + 13 && d < r - 1.5f)) continue;
                bool isHoop = y == by + 3 || y == by + 10;
                c.Set(bx + dx, y, bz + dz, isHoop ? ChaosCottageSlot.Iron : ChaosCottageSlot.Planks);
            }
        }
    }

    private void BuildGardenBench(CubeCanvas c, int cx, int cz)
    {
        int gy = GroundLocalY(cx, cz);
        // Legs.
        c.Box(cx - 10, gy - 3, cz - 3, cx - 7, gy + 7, cz + 4, ChaosCottageSlot.TimberDark);
        c.Box(cx + 8, gy - 3, cz - 3, cx + 11, gy + 7, cz + 4, ChaosCottageSlot.TimberDark);
        // Seat planks & rustic backrest.
        c.Box(cx - 13, gy + 7, cz - 4, cx + 14, gy + 9, cz + 5, ChaosCottageSlot.Planks);
        c.Box(cx - 10, gy + 9, cz + 3, cx - 8, gy + 18, cz + 5, ChaosCottageSlot.TimberDark);
        c.Box(cx + 9, gy + 9, cz + 3, cx + 11, gy + 18, cz + 5, ChaosCottageSlot.TimberDark);
        c.Box(cx - 12, gy + 13, cz + 3, cx + 13, gy + 17, cz + 4, ChaosCottageSlot.Planks);
    }

    // =========================================================================
    // CHUNK ADMISSION & SITE FINDER
    // =========================================================================

    private int AdmitCanvas(CubeCanvas canvas)
    {
        List<((int X, int Y, int Z) Key, uint[] Cells)> all = new(canvas.Chunks.Count);
        foreach (((int cx, int cy, int cz) key, uint[] cells) in canvas.Chunks)
            all.Add((key, cells));

        // Admit in bounded batches of 64 chunks so memory stays tidy and responsive.
        const int batchSize = 64;
        for (int i = 0; i < all.Count; i += batchSize)
        {
            int count = Math.Min(batchSize, all.Count - i);
            VoxelResidencyOperation[] ops = new VoxelResidencyOperation[count];
            uint[] materials = new uint[count * ChunkVolume];
            for (int j = 0; j < count; j++)
            {
                ((int cx, int cy, int cz), uint[] cells) = all[i + j];
                uint offset = (uint)(j * ChunkVolume);
                cells.CopyTo(materials, (int)offset);
                ops[j] = new VoxelResidencyOperation(
                    VoxelResidencyOperationKind.Admit,
                    new VoxelChunkIdentity(cx, cy, cz),
                    offset,
                    ChunkVolume);
            }
            engine.Voxel.ApplyResidency(new VoxelResidencyTransaction(
                ReadOnlyMemory<uint>.Empty,
                session,
                ops,
                materials,
                ReadOnlyMemory<float>.Empty,
                false));
        }

        return all.Count;
    }

    /// <summary>
    /// Deterministically locates a scenic, gently sloped woodland-edge meadow clearing in <see cref="ChaosLand"/>
    /// well outside existing towns and roads, with trees framing the background and open golden-hour sun on the front.
    /// </summary>
    private static (double X, double FloorY, double Z) FindWildernessClearing(ChaosLand land)
    {
        double bestX = land.Redgate.X + 240.0;
        double bestZ = land.Redgate.Z + 180.0;
        double bestElev = land.HeightAt(bestX, bestZ);
        double bestScore = double.NegativeInfinity;

        for (int z = -2200; z <= 2200; z += 40)
        for (int x = -2200; x <= 2200; x += 40)
        {
            ChaosColumn c = land.ColumnAt(x, z);
            if (!c.IsDryLand || c.IsOnSitePad || c.IsOnRoad) continue;
            if (c.SurfaceY < land.SeaLevel + 6.0 || c.SurfaceY > land.SeaLevel + 45.0) continue;
            if (c.Slope > 0.14) continue;
            if (c.TopMaterial is not (ChaosTerrainMaterial.Grass or ChaosTerrainMaterial.Meadow or ChaosTerrainMaterial.ForestFloor)) continue;

            // Keep well clear of settlements so it genuinely feels like a wilderness cottage.
            bool tooClose = false;
            foreach (ChaosSite site in land.Sites)
            {
                double dx = site.X - x, dz = site.Z - z;
                if (dx * dx + dz * dz < 180.0 * 180.0) { tooClose = true; break; }
            }
            if (tooClose) continue;

            // Verify gentle elevation variance across the cottage + front yard footprint (-10..+10 m, z -18..+8 m).
            double minH = double.PositiveInfinity, maxH = double.NegativeInfinity;
            bool dryYard = true;
            for (int pz = -16; pz <= 8; pz += 6)
            for (int px = -8; px <= 8; px += 8)
            {
                ChaosColumn probe = land.ColumnAt(x + px, z + pz);
                if (!probe.IsDryLand || probe.IsOnRoad || probe.IsOnSitePad) { dryYard = false; break; }
                minH = Math.Min(minH, probe.SurfaceY);
                maxH = Math.Max(maxH, probe.SurfaceY);
            }
            if (!dryYard || maxH - minH > 2.2) continue;

            // Score scenic woodland backdrop: prefer forest/woodland behind (+Z) and beside (±X), open meadow in front (-Z).
            int woodBackdrop = 0;
            ReadOnlySpan<(int dx, int dz)> backProbes = [(-22, 18), (0, 22), (22, 18), (-24, -2), (24, -2), (-26, -14), (26, -14)];
            foreach ((int dx, int dz) in backProbes)
            {
                ChaosColumn bp = land.ColumnAt(x + dx, z + dz);
                if (bp.IsDryLand && bp.Biome is Biome.TemperateForest or Biome.BorealForest or Biome.Rainforest) woodBackdrop++;
            }

            double frontOpenBonus = land.ColumnAt(x, z - 18).Biome is Biome.Grassland or Biome.Shrubland ? 8.0 : 3.0;
            double flatnessBonus = (2.2 - (maxH - minH)) * 10.0;
            double meadowBonus = c.TopMaterial is ChaosTerrainMaterial.Meadow or ChaosTerrainMaterial.Grass ? 6.0 : 0.0;
            double score = woodBackdrop * 7.5 + flatnessBonus + frontOpenBonus + meadowBonus;

            if (score > bestScore)
            {
                bestScore = score;
                bestX = x;
                bestZ = z;
                // Anchor FloorY cleanly to the upper end of the footprint slope so the cottage sits proudly on its stone plinth.
                bestElev = ChaosVoxelPitch.Snap(maxH + 0.125, ChaosVoxelPitch.Medium);
            }
        }

        return (bestX, bestElev, bestZ);
    }

    private static float Hash01(int x, int y, int z, int seed)
    {
        uint h = (uint)x * 0x9E3779B1u ^ (uint)y * 0x85EBCA77u ^ (uint)z * 0xC2B2AE3Du ^ (uint)seed * 0x27D4EB2Du;
        h = (h ^ (h >> 15)) * 0x2C1B3C6Du;
        h = (h ^ (h >> 12)) * 0x297A2D39u;
        return ((h ^ (h >> 15)) & 0xFFFFFFu) / 16777216f;
    }

    private T Keep<T>(T resource) where T : IDisposable
    {
        owned.Add(resource);
        return resource;
    }

    /// <summary>Sparse global-voxel chunk canvas anchored at (originVx, floorVy, originVz) in 6.25 cm cubes.</summary>
    private sealed class CubeCanvas(int originVx, int floorVy, int originVz, CottagePlan plan,
        Func<int, int, int> ground)
    {
        internal CottagePlan Plan => plan;
        internal List<(Vector3 Min, Vector3 Max)> RoomBounds { get; } = [];
        internal int Ground(int x, int z) => ground(x, z);
        internal Dictionary<(int X, int Y, int Z), uint[]> Chunks { get; init; } = [];
        internal CubeCanvas Shift(int dx, int dz, int dy = 0) =>
            new(originVx + dx, floorVy + dy, originVz + dz, plan, ground) { Chunks = Chunks };

        internal void Set(int lx, int ly, int lz, uint slot)
        {
            int gx = originVx + lx;
            int gy = floorVy + ly;
            int gz = originVz + lz;

            int cx = FloorDiv(gx, ChunkEdge);
            int cy = FloorDiv(gy, ChunkEdge);
            int cz = FloorDiv(gz, ChunkEdge);
            int ix = gx - cx * ChunkEdge;
            int iy = gy - cy * ChunkEdge;
            int iz = gz - cz * ChunkEdge;

            (int, int, int) key = (cx, cy, cz);
            if (!Chunks.TryGetValue(key, out uint[]? cells))
            {
                if (slot == 0) return;
                cells = new uint[ChunkVolume];
                Chunks[key] = cells;
            }
            cells[ix + ChunkEdge * (iy + ChunkEdge * iz)] = slot;
        }

        internal uint Get(int lx, int ly, int lz)
        {
            int gx = originVx + lx;
            int gy = floorVy + ly;
            int gz = originVz + lz;

            int cx = FloorDiv(gx, ChunkEdge);
            int cy = FloorDiv(gy, ChunkEdge);
            int cz = FloorDiv(gz, ChunkEdge);
            if (!Chunks.TryGetValue((cx, cy, cz), out uint[]? cells)) return 0;

            int ix = gx - cx * ChunkEdge;
            int iy = gy - cy * ChunkEdge;
            int iz = gz - cz * ChunkEdge;
            return cells[ix + ChunkEdge * (iy + ChunkEdge * iz)];
        }

        internal void Box(int x0, int y0, int z0, int x1, int y1, int z1, uint slot)
        {
            for (int z = z0; z < z1; z++)
            for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
                Set(x, y, z, slot);
        }

        internal void HollowBox(int x0, int y0, int z0, int x1, int y1, int z1, int wallThick, uint slot)
        {
            for (int z = z0; z < z1; z++)
            for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                if (x < x0 + wallThick || x >= x1 - wallThick || z < z0 + wallThick || z >= z1 - wallThick)
                    Set(x, y, z, slot);
            }
        }

        private static int FloorDiv(int value, int divisor) =>
            value >= 0 ? value / divisor : (value - divisor + 1) / divisor;
    }
}
