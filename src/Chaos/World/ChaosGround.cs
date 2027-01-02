using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Walking;

namespace Chaos.World;

/// <summary>
/// Tracks loaded ground in the single world: one live streaming 12.5 cm cube <see cref="Stretch"/> + moving
/// <see cref="WalkGrid"/> following the player across the whole valley, plus on-demand <see cref="Piece"/>s
/// for <c>Apart</c> interiors behind doors (the Watchhouse).
/// </summary>
internal sealed class ChaosGround(ChaosValleyLayout layout, BoxWorld boxes, Grounds grounds, Atlas atlas, WalkGround walk, ShutDoors shutDoors, ChaosLiving living, Action<Part> onLoaded, Func<Things> things)
{
    private const ulong CubeGridId = 100;
    private const uint CubeGridSupportsPerColumn = 6;
    private static readonly ulong[] CubeGrids = [CubeGridId];

    /// <summary>Keep one full chunk of detailed terrain beyond the 76 m live circle for actors and shots.</summary>
    internal const float CubeStretchRadius = ChaosVoxelCountry.NearRadiusMetres - ChaosVoxelCountry.NearChunkMetres;

    /// <summary>How far around the player colliders must be installed before walking can continue.</summary>
    internal const double CubeCarryRadius = 8.0;

    /// <summary>How far around a signpost arrival point colliders must be installed before letting go of a crossing (covers waking townsfolk up to 14 m away plus the 8 m carry cushion).</summary>
    internal const double ArrivalCarryRadius = 24.0;

    /// <summary>How far around an arrival point mid-ring (50 cm) ground must be drawn before letting go of a map/road crossing (reaches past 150 m so FarRing's 148 m inner hole and low coastal banks have no ocean gap).</summary>
    internal const double ArrivalMidDrawRadius = 152.0;

    /// <summary>How far around the firing point colliders must be installed on the 32 m firing range (east &amp; diagonal lanes).</summary>
    internal const double RangeCarryRadius = 34.0;

    /// <summary>Following WalkGrid box around the player on 12.5 cm cube ground (matches Crossroads IslandScene).</summary>
    internal static readonly GridReach CubeGridReach = new(Across: 28, Below: 16, Above: 16, Slack: 12, MoveDistance: 8);

    private readonly List<Piece> pieces = [];
    private Stretch? cubeStretch;
    private WalkGrid? cubeGrid;
    private Wayfinder? cubeWays;
    private ChaosVoxelCountry? cubeCountry;
    private Vector3 cubeStretchCentre;
    private bool hasCubeStretchCentre;
    private bool cubeGridDirty;
    private bool cubeGridSyncDerive;

    internal ChaosVoxelCountry? Country => cubeCountry;

    /// <summary>The active <c>Apart</c> interior piece (e.g. Watchhouse) when indoors, or null while on live cube ground.</summary>
    internal Piece? Here { get; private set; }

    /// <summary>Whether the valley is currently backed by live 12.5 cm cube ground.</summary>
    internal bool IsCubeGroundActive => cubeStretch is not null;

    /// <summary>Whether the live cube stretch around the player has all colliders installed (CollisionRevision caught up).</summary>
    internal bool CubeGroundReady => cubeStretch is { Ready: true };

    /// <summary>Diagnostic snapshot of all three voxel rings (in-flight count, age, and progress).</summary>
    internal string CubeRingsDebugState() => cubeCountry is null
        ? "no-cube-country"
        : $"{cubeCountry.NearRing.DebugSettledState()} | {cubeCountry.MidRing.DebugSettledState()} | {cubeCountry.FarRing.DebugSettledState()}";

    /// <summary>Active moving WalkGrid on live cube ground (exposed for tests/inspection).</summary>
    internal WalkGrid? CubeWalkGrid => cubeGrid;

    /// <summary>Active Wayfinder on live cube ground (exposed for tests/inspection).</summary>
    internal Wayfinder? CubeWayfinder => cubeWays;

    /// <summary>Active cube grid IDs.</summary>
    internal ulong[] CubeGridIds => CubeGrids;

    /// <summary>Whether Redgate's 12.5 cm cube ground is currently loaded and ready.</summary>
    internal bool IsRedgateLoaded =>
        cubeStretch is { Ready: true } && grounds.GroundAt(layout.PlayerStart) == Ground.Ready;

    /// <summary>How many updates an <c>Apart</c> room or signpost crossing waits while loading (tests can raise this to exercise held-world loading).</summary>
    internal int LoadsIn { get; set; } = 1;

    /// <summary>Opens the moving cube <see cref="Stretch"/> on Valley before 12.5 cm voxel chunks are admitted into the shared session.</summary>
    internal void BeginCubeStretch(Roster roster)
    {
        if (cubeStretch is not null)
        {
            cubeStretch.LetGo(roster, things());
            cubeGrid?.Clear();
            cubeStretch = null;
            cubeGrid = null;
            cubeWays = null;
            cubeCountry = null;
            cubeGridDirty = false;
            cubeGridSyncDerive = false;
        }
        cubeStretch = grounds.Load(atlas[ChaosMap.Valley], boxes.Session);
        cubeStretch.Ready = false;
    }

    /// <summary>Attaches the filled <see cref="ChaosVoxelCountry"/> and following <see cref="WalkGrid"/> to the active cube stretch.</summary>
    internal void AttachCubeCountry(ChaosVoxelCountry country)
    {
        cubeCountry = country;
        cubeGrid ??= boxes.WaysOf(CubeGridId, .5f, CubeGridSupportsPerColumn, shutDoors, living.CostsFor(ChaosMap.Valley));
        cubeWays ??= new Wayfinder(walk, new WalkRules
        {
            MayStep = living.Zones.MayStep,
            Footing = new Footing(walk, [cubeGrid], new(6, 1), within: 1, againAfter: 600),
        });
        cubeGridDirty = true;
        cubeGridSyncDerive = true;
    }

    /// <summary>Whether a Valley world position lies within the circular ready reach of the active cube stretch (equal due east and diagonally).</summary>
    internal bool IsWithinCubeReadyCircle(Vector3 valleyWorldFeet)
    {
        if (!hasCubeStretchCentre) return true;
        float dx = valleyWorldFeet.X - cubeStretchCentre.X;
        float dz = valleyWorldFeet.Z - cubeStretchCentre.Z;
        return dx * dx + dz * dz <= CubeStretchRadius * CubeStretchRadius;
    }

    /// <summary>Updates the live cube stretch centre, readiness (from Voxel CollisionRevision), and following WalkGrid.</summary>
    internal bool UpdateCubeGround(Vector3 playerSceneFeet, bool allowDeferredGrid = true, bool requireRangeColliders = false)
    {
        if (cubeStretch is null || cubeCountry is null || cubeGrid is null) return false;
        (double wx, double wy, double wz) = cubeCountry.WorldFromLocal(playerSceneFeet);
        cubeStretchCentre = new Vector3((float)wx, (float)wy, (float)wz);
        hasCubeStretchCentre = true;
        Spot centre = new(ChaosMap.Valley, cubeStretchCentre);
        cubeStretch.Around(centre, CubeStretchRadius);
        double carryRadius = requireRangeColliders ? RangeCarryRadius : CubeCarryRadius;
        bool ready = cubeCountry.NearRing.CollidersReadyAround(wx, wz, carryRadius);
        cubeStretch.Ready = ready;

        if (ready)
        {
            if (cubeGridDirty || cubeGrid.Left(CubeGridReach, playerSceneFeet))
            {
                bool deferred = allowDeferredGrid && !cubeGridSyncDerive;
                cubeGrid.Derive(CubeGridReach, playerSceneFeet, deferred: deferred);
                cubeGridDirty = false;
                cubeGridSyncDerive = false;
            }
            cubeGrid.Update();
        }
        return ready;
    }

    /// <summary>Marks the following cube WalkGrid for immediate re-derivation after a wall breach or crater blast.</summary>
    internal void InvalidateCubeWalkGrid(bool synchronous = true)
    {
        if (cubeGrid is null) return;
        cubeGridDirty = true;
        if (synchronous) cubeGridSyncDerive = true;
    }

    /// <summary>
    /// Marks the Valley cube stretch not-ready while the player steps into an <c>Apart</c> interior (such as the Watchhouse)
    /// without disposing the stretch or its 12.5 cm chunks, so returning outside is instant and never loads flat Town boxes.
    /// </summary>
    internal void SuspendCubeGround()
    {
        if (cubeStretch is not null) cubeStretch.Ready = false;
    }

    /// <summary>
    /// Prepares the live cube stretch for a Crossing arriving back on Valley (e.g. exiting Watchhouse or using a signpost):
    /// streams/fills chunks if the destination is outside the current ring and reports ready once colliders—and when
    /// <paramref name="requireDrawn"/> is true, near visual meshes—are installed.
    /// </summary>
    internal bool PrepareCubeArrival(Vector3 valleyWorldFeet, bool fillNow = true, double? carryRadius = null, bool requireDrawn = true)
    {
        if (cubeStretch is null || cubeCountry is null) return false;
        double wx = valleyWorldFeet.X, wy = valleyWorldFeet.Y, wz = valleyWorldFeet.Z;
        cubeStretchCentre = new Vector3((float)wx, (float)wy, (float)wz);
        hasCubeStretchCentre = true;
        Spot centre = new(ChaosMap.Valley, cubeStretchCentre);
        cubeStretch.Around(centre, CubeStretchRadius);
        bool ready = cubeCountry.PrepareArrival(wx, wz, carryRadius ?? ArrivalCarryRadius, fillNow, allowRebase: Here is null, requireDrawn: requireDrawn);
        cubeStretch.Ready = ready;
        return ready;
    }

    /// <summary>Notifies <see cref="ChaosVoxelCountry"/> whether the player is inside an <c>Apart</c> interior (such as the Watchhouse).</summary>
    internal void SetIndoors(bool indoors) => cubeCountry?.SetIndoors(indoors);

    /// <summary>Refreshes <see cref="ChaosAtmosphere"/> immediately after an arrival, rest, or roof transition.</summary>
    internal void SyncAtmosphere(Vector3 localViewer, bool forceRefresh = true, bool underRoof = false) =>
        cubeCountry?.Atmosphere.SyncWeather(
            cubeCountry.WeatherSystem,
            localViewer,
            cubeCountry.OriginX,
            cubeCountry.OriginZ,
            cubeCountry.Clock.Now,
            cubeCountry.Clock.Pace,
            0,
            forceRefresh: forceRefresh,
            underRoofNow: underRoof);

    /// <summary>Releases any active <c>Apart</c> interior piece (e.g. Watchhouse) when returning to live cube ground.</summary>
    internal void LeaveApart(Roster roster)
    {
        if (Here is null) return;
        Piece apart = Here;
        Here = null;
        LetGo(apart, roster);
    }

    /// <summary>Requests a piece to load if not already loaded or loading.</summary>
    internal Piece Need(Part part)
    {
        Piece? piece = pieces.Find(one => one.Part == part);
        if (piece is null)
        {
            Stretch stretch = grounds.Load(atlas[part.Zero.Place], boxes.Session);
            stretch.Around(part.Zero with { Feet = part.Zero.Feet + part.Middle }, part.Reach);
            WalkGrid grid = boxes.WaysOf(part.Id, .25f, shutDoors, living.CostsFor(part.Zero.Place));
            Wayfinder ways = new(walk, new WalkRules
            {
                MayStep = living.Zones.MayStep,
                Footing = new Footing(walk, [grid], new(6, 1), within: 1, againAfter: 600),
            });
            pieces.Add(piece = new Piece(part, stretch, grid, ways) { Left = Math.Max(1, LoadsIn) });
        }
        piece.Needed++;
        return piece;
    }

    /// <summary>Advances loading by one update; returns true when geometry and navigation grid are ready.</summary>
    internal bool GoOn(Piece piece)
    {
        if (piece.Stretch.Ready) return true;
        piece.Left--;
        Vector3 zero = Zero(piece.Part);
        if (piece.Left <= LoadsIn / 2) piece.Solid ??= boxes.Add(piece.Part.Boxes, zero);
        if (piece.Left > 0) return false;
        piece.Grid.Derive(zero + piece.Part.Least, zero + piece.Part.Most);
        piece.Stretch.Ready = true;
        onLoaded(piece.Part);
        return true;
    }

    /// <summary>Switches the active piece to <paramref name="piece"/> and releases the previous one.</summary>
    internal void Stand(Piece piece, Roster roster)
    {
        Piece? before = Here;
        Here = piece;
        if (before is not null && before != piece) LetGo(before, roster);
    }

    /// <summary>Applies any gate/door changes to all ready navigation grids.</summary>
    internal void Step()
    {
        foreach (Piece piece in pieces) if (piece.Stretch.Ready) piece.Grid.Update();
        if (cubeStretch is { Ready: true }) cubeGrid?.Update();
    }

    /// <summary>Returns the loaded <c>Apart</c> interior piece containing <paramref name="spot"/>, or null if not ready.</summary>
    internal Piece? Under(in Spot spot)
    {
        if (atlas.Together(spot.Place, ChaosMap.Valley)) return null;
        Part part = layout.ApartPartOf(atlas, spot);
        foreach (Piece piece in pieces) if (piece.Part == part && piece.Stretch.Ready) return piece;
        return null;
    }

    /// <summary>Returns the active Wayfinder and navigation grid IDs covering <paramref name="spot"/> (live cube ground on Valley, or Watchhouse interior).</summary>
    internal (Wayfinder Ways, ulong[] Grids)? GetWalkFor(in Spot spot)
    {
        if (cubeStretch is { Ready: true } && cubeWays is not null && atlas.Together(spot.Place, ChaosMap.Valley))
            return (cubeWays, CubeGrids);
        return Under(spot) is Piece piece ? (piece.Ways, piece.Grids) : null;
    }

    /// <summary>Decrements usage count and disposes the piece once nobody holds it.</summary>
    internal void LetGo(Piece piece, Roster roster)
    {
        if (--piece.Needed > 0) return;
        pieces.Remove(piece);
        piece.Stretch.LetGo(roster, things());
        piece.Solid?.Dispose();
        piece.Grid.Clear();
    }

    /// <summary>Scene-space origin of a part.</summary>
    internal Vector3 Zero(Part part) => grounds.InScene(part.Zero);

    /// <summary>Whether a spot's waist lies inside a solid wall or structure box.</summary>
    internal bool InABox(in Spot at)
    {
        if (atlas.Together(at.Place, ChaosMap.Valley))
        {
            Vector3 v = atlas.In(ChaosMap.Valley, at).Feet;
            double wy = v.Y + 0.5;
            if (layout.Land.Structures.SampleAt(v.X, wy, v.Z) == 0) return false;
            int vx = (int)Math.Floor(v.X / ChaosVoxelPitch.Medium);
            int vy = (int)Math.Floor(wy / ChaosVoxelPitch.Medium);
            int vz = (int)Math.Floor(v.Z / ChaosVoxelPitch.Medium);
            return !layout.Land.IsVoxelCleared(vx, vy, vz);
        }
        Part part = layout.ApartPartOf(atlas, at);
        return part.InABox(atlas.In(part.Zero.Place, at).Feet - part.Zero.Feet + Vector3.UnitY * .5f);
    }

    /// <summary>Shifts all navigation grids and wayfinders when the scene origin rebases.</summary>
    internal void MoveOrigin(Vector3 by)
    {
        foreach (Piece piece in pieces)
        {
            piece.Grid.MoveOrigin(by);
            piece.Ways.MoveOrigin(by);
        }
        cubeGrid?.MoveOrigin(by);
        cubeWays?.MoveOrigin(by);
    }

    internal sealed class Piece(Part part, Stretch stretch, WalkGrid grid, Wayfinder ways)
    {
        internal Part Part => part;
        internal Stretch Stretch => stretch;
        internal WalkGrid Grid => grid;
        internal Wayfinder Ways => ways;
        internal ulong[] Grids { get; } = [part.Id];
        internal IDisposable? Solid { get; set; }
        internal int Left { get; set; }
        internal int Needed { get; set; }
    }
}
