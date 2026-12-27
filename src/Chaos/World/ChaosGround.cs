using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Walking;

namespace Chaos.World;

/// <summary>
/// Tracks loaded ground: either flat town <see cref="Piece"/>s (Town mode) or one live streaming
/// 12.5 cm cube <see cref="Stretch"/> + moving <see cref="WalkGrid"/> following the player across the whole valley.
/// </summary>
internal sealed class ChaosGround(ChaosValleyLayout layout, BoxWorld boxes, Grounds grounds, Atlas atlas, WalkGround walk, ShutDoors shutDoors, Action<Part> onLoaded, Func<Things> things)
{
    private const ulong CubeGridId = 100;
    private static readonly ulong[] CubeGrids = [CubeGridId];

    /// <summary>How far around the player the cube Stretch covers (wakes nearby residents/things/wagon inside NearRing's 40 m radius).</summary>
    internal const float CubeStretchRadius = 28f;

    /// <summary>How far around the player colliders must be installed before stepping (matches Crossroads SolidFor &lt; SolidTo cushion).</summary>
    internal const double CubeCarryRadius = 16.0;

    /// <summary>Following WalkGrid box around the player on 12.5 cm cube ground (matches Crossroads IslandScene).</summary>
    internal static readonly GridReach CubeGridReach = new(Across: 28, Below: 16, Above: 16, Slack: 12, MoveDistance: 8);

    private readonly List<Piece> pieces = [];
    private Stretch? cubeStretch;
    private WalkGrid? cubeGrid;
    private Wayfinder? cubeWays;
    private ChaosVoxelCountry? cubeCountry;
    private bool cubeGridDirty;
    private bool cubeGridSyncDerive;

    /// <summary>The flat town piece the player is currently standing on (null while on live cube ground).</summary>
    internal Piece? Here { get; private set; }

    /// <summary>Whether the valley is currently backed by live 12.5 cm cube ground.</summary>
    internal bool IsCubeGroundActive => cubeStretch is not null;

    /// <summary>Whether the live cube stretch around the player has all colliders installed (CollisionRevision caught up).</summary>
    internal bool CubeGroundReady => cubeStretch is { Ready: true };

    /// <summary>Active moving WalkGrid on live cube ground (exposed for tests/inspection).</summary>
    internal WalkGrid? CubeWalkGrid => cubeGrid;

    /// <summary>Active Wayfinder on live cube ground (exposed for tests/inspection).</summary>
    internal Wayfinder? CubeWayfinder => cubeWays;

    /// <summary>Active cube grid IDs.</summary>
    internal ulong[] CubeGridIds => CubeGrids;

    /// <summary>Whether Redgate's ground is currently loaded and ready (either flat Town piece or live cube stretch).</summary>
    internal bool IsRedgateLoaded =>
        Here?.Part == layout.RedgatePart || (cubeStretch is { Ready: true } && grounds.GroundAt(layout.PlayerStart) == Ground.Ready);

    /// <summary>How many updates a piece takes to load. Tests can raise this to exercise held-world loading.</summary>
    internal int LoadsIn { get; set; } = 1;

    /// <summary>
    /// Releases any flat Town box pieces on Valley and creates the moving <see cref="Stretch"/> before
    /// 12.5 cm voxel chunks are admitted into the shared session.
    /// </summary>
    internal void BeginCubeStretch(Roster roster)
    {
        EndCubeGround(roster);
        for (int i = pieces.Count - 1; i >= 0; i--)
        {
            Piece p = pieces[i];
            if (!atlas.Together(p.Part.Zero.Place, ChaosMap.Valley)) continue;
            if (Here == p) Here = null;
            pieces.RemoveAt(i);
            p.Stretch.LetGo(roster, things());
            p.Solid?.Dispose();
            p.Grid.Clear();
        }
        cubeStretch = grounds.Load(atlas[ChaosMap.Valley], boxes.Session);
        cubeStretch.Ready = false;
    }

    /// <summary>Attaches the filled <see cref="ChaosVoxelCountry"/> and following <see cref="WalkGrid"/> to the active cube stretch.</summary>
    internal void AttachCubeCountry(ChaosVoxelCountry country)
    {
        cubeCountry = country;
        cubeGrid ??= boxes.WaysOf(CubeGridId, .5f, shutDoors);
        cubeWays ??= new Wayfinder(walk, new WalkRules
        {
            Footing = new Footing(walk, [cubeGrid], new(6, 1), within: 1, againAfter: 600),
        });
        cubeGridDirty = true;
        cubeGridSyncDerive = true;
    }

    /// <summary>Updates the live cube stretch centre, readiness (from Voxel CollisionRevision), and following WalkGrid.</summary>
    internal bool UpdateCubeGround(Vector3 playerSceneFeet, bool allowDeferredGrid = true)
    {
        if (cubeStretch is null || cubeCountry is null || cubeGrid is null) return false;
        (double wx, double wy, double wz) = cubeCountry.WorldFromLocal(playerSceneFeet);
        Spot centre = new(ChaosMap.Valley, new Vector3((float)wx, (float)wy, (float)wz));
        cubeStretch.Around(centre, CubeStretchRadius);
        bool ready = cubeCountry.NearRing.CollidersReadyAround(wx, wz, CubeCarryRadius);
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
    /// streams/fills chunks if the destination is outside the current ring and reports ready once colliders are installed.
    /// </summary>
    internal bool PrepareCubeArrival(Vector3 valleyWorldFeet)
    {
        if (cubeStretch is null || cubeCountry is null) return false;
        double wx = valleyWorldFeet.X, wy = valleyWorldFeet.Y, wz = valleyWorldFeet.Z;
        Spot centre = new(ChaosMap.Valley, new Vector3((float)wx, (float)wy, (float)wz));
        cubeStretch.Around(centre, CubeStretchRadius);
        if (!cubeCountry.NearRing.CollidersReadyAround(wx, wz, CubeCarryRadius))
        {
            // Stream or fill cubes around the destination when arriving across the valley without loading any flat box piece.
            cubeCountry.NearRing.Follow(wx, wz, allowApply: true);
            if (!cubeCountry.NearRing.CollidersReadyAround(wx, wz, CubeCarryRadius))
                cubeCountry.JumpToWorld(wx, wz);
        }
        bool ready = cubeCountry.NearRing.CollidersReadyAround(wx, wz, CubeCarryRadius);
        cubeStretch.Ready = ready;
        return ready;
    }

    /// <summary>Releases any active <c>Apart</c> interior piece (e.g. Watchhouse) when returning to live cube ground.</summary>
    internal void LeaveApart(Roster roster)
    {
        if (Here is null) return;
        Piece apart = Here;
        Here = null;
        LetGo(apart, roster);
    }

    /// <summary>Tears down live cube ground (e.g. when switching back to flat Town mode before Step 5 removes it).</summary>
    internal void EndCubeGround(Roster roster)
    {
        if (cubeStretch is null) return;
        cubeStretch.LetGo(roster, things());
        cubeGrid?.Clear();
        cubeStretch = null;
        cubeGrid = null;
        cubeWays = null;
        cubeCountry = null;
        cubeGridDirty = false;
        cubeGridSyncDerive = false;
    }

    /// <summary>Requests a piece to load if not already loaded or loading.</summary>
    internal Piece Need(Part part)
    {
        Piece? piece = pieces.Find(one => one.Part == part);
        if (piece is null)
        {
            Stretch stretch = grounds.Load(atlas[part.Zero.Place], boxes.Session);
            stretch.Around(part.Zero with { Feet = part.Zero.Feet + part.Middle }, part.Reach);
            WalkGrid grid = boxes.WaysOf(part.Id, shutDoors);
            Wayfinder ways = new(walk, new WalkRules
            {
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

    /// <summary>Returns the loaded piece containing <paramref name="spot"/>, or null if not ready.</summary>
    internal Piece? Under(in Spot spot)
    {
        Part part = layout.PartOf(atlas, spot);
        foreach (Piece piece in pieces) if (piece.Part == part && piece.Stretch.Ready) return piece;
        return null;
    }

    /// <summary>Returns the active Wayfinder and navigation grid IDs covering <paramref name="spot"/> (works for both cube ground and flat town pieces).</summary>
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
        if (cubeStretch is not null && atlas.Together(at.Place, ChaosMap.Valley))
        {
            Vector3 v = atlas.In(ChaosMap.Valley, at).Feet;
            double wy = v.Y + 0.5;
            if (layout.Land.Structures.SampleAt(v.X, wy, v.Z) == 0) return false;
            int vx = (int)Math.Floor(v.X / ChaosVoxelPitch.Medium);
            int vy = (int)Math.Floor(wy / ChaosVoxelPitch.Medium);
            int vz = (int)Math.Floor(v.Z / ChaosVoxelPitch.Medium);
            return !layout.Land.IsVoxelCleared(vx, vy, vz);
        }
        Part part = layout.PartOf(atlas, at);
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
