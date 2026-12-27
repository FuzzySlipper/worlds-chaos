using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Walking;

namespace Chaos.World;

/// <summary>
/// Tracks loaded ground pieces, their solid boxes, navigation grids, and wayfinders.
/// Pieces load on demand and unload cleanly when the player leaves them.
/// </summary>
internal sealed class ChaosGround(ChaosValleyLayout layout, BoxWorld boxes, Grounds grounds, Atlas atlas, WalkGround walk, ShutDoors shutDoors, Action<Part> onLoaded, Func<Things> things)
{
    private readonly List<Piece> pieces = [];

    /// <summary>The piece the player is currently standing on.</summary>
    internal Piece? Here { get; private set; }

    /// <summary>How many updates a piece takes to load. Tests can raise this to exercise held-world loading.</summary>
    internal int LoadsIn { get; set; } = 1;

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
    }

    /// <summary>Returns the loaded piece containing <paramref name="spot"/>, or null if not ready.</summary>
    internal Piece? Under(in Spot spot)
    {
        Part part = layout.PartOf(atlas, spot);
        foreach (Piece piece in pieces) if (piece.Part == part && piece.Stretch.Ready) return piece;
        return null;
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

    /// <summary>Whether a spot's waist lies inside a solid box of its part.</summary>
    internal bool InABox(in Spot at)
    {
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
