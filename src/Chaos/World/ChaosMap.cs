using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Roads;

namespace Chaos.World;

/// <summary>A piece of ground that loads and unloads together.</summary>
internal sealed record Part(ulong Id, string Name, Spot Zero, Vector3 Middle, float Reach, Box[] Boxes, Vector3 Least, Vector3 Most)
{
    /// <summary>Whether a point lies inside any solid box of this piece.</summary>
    internal bool InABox(Vector3 point) =>
        Array.Exists(Boxes, box => Vector3.Abs(point - box.Centre) is Vector3 off && off.X < box.Size.X / 2 && off.Y < box.Size.Y / 2 && off.Z < box.Size.Z / 2);
}

/// <summary>One side of a door or road signpost leading between places.</summary>
internal sealed record DoorSide(string Id, Spot At, string Verb, string Words, bool IsSignpost = false);

/// <summary>
/// Static geography of the valley slice:
/// - Redgate (Crown garrison town, joined on the valley) with a joined Granary, an apart Watchhouse behind a door,
///   a controllable West Gate, and a grain bin inside the Granary.
/// - Open valley ground outside Redgate's west gate so walking out crosses place and law boundaries seamlessly.
/// - Northbank (Guild river town, joined on the valley 1.2 km north), linked to Redgate by road signposts and
///   a continuous 1,266.5 m grain road.
/// </summary>
internal static class ChaosMap
{
    internal const string Valley = "valley", Redgate = "redgate", Granary = "granary", Watchhouse = "watchhouse", Northbank = "northbank";
    internal const string GrainWagonId = "grain-wagon", WestGateId = "west-gate", WestGateLeverId = "west-gate-lever", GranaryBinId = "granary-bin";
    internal const string GrainRoadName = "northbank-to-redgate";
    internal const string GrainRoadReturnName = "redgate-to-northbank";

    /// <summary>Side length of one valley memory square, in metres.</summary>
    internal const int SquareSide = 32;

    /// <summary>Distance north on the valley to Northbank, in metres.</summary>
    internal static readonly Vector3 NorthbankOrigin = new(0, 0, -1200);

    /// <summary>Apart coordinate base for the Watchhouse so it never overlaps Redgate in the shared physics scene.</summary>
    internal static readonly Vector3 WatchhouseOffset = new(0, 0, -400);

    /// <summary>Where the player begins, in Redgate's market square facing north.</summary>
    internal static readonly Spot PlayerStart = new(Redgate, new(-2, 0, 2), 0);

    /// <summary>
    /// Axis-aligned road from Northbank's depot yard down the valley, through Redgate's West Gate (at 1,237 m),
    /// and up to Redgate Granary's doorway (total length 1,266.5 m).
    /// </summary>
    internal const double WestGateMetres = 1237;
    internal static readonly Road GrainRoad = new(
        GrainRoadName,
        Valley,
        [
            new(0, 0, -1206),
            new(0, 0, -1176),
            new(0, 0, -32),
            new(-26, 0, -32),
            new(-26, 0, 0),
            new(4.5f, 0, 0),
            new(4.5f, 0, -4),
        ],
        new Gate(WestGateId, WestGateMetres));

    /// <summary>
    /// Reverse of <see cref="GrainRoad"/> for the empty wagon's return from Redgate Granary back to Northbank depot,
    /// halting 1 m east of Redgate's West Gate (at x = -19, 27.5 m along the return road) if the gate is shut.
    /// </summary>
    internal const double WestGateReturnMetres = 27.5;
    internal static readonly Road GrainRoadReturn = new(
        GrainRoadReturnName,
        Valley,
        [
            new(4.5f, 0, -4),
            new(4.5f, 0, 0),
            new(-26, 0, 0),
            new(-26, 0, -32),
            new(0, 0, -32),
            new(0, 0, -1176),
            new(0, 0, -1206),
        ],
        new Gate(WestGateId, WestGateReturnMetres));

    internal static readonly Question<string> Called = new("what it is called", "");
    internal static readonly Question<string?> Law = new("whose law holds", null);
    internal static readonly Question<bool> Roof = new("a roof", false);
    internal static readonly Question<float> Dark = new("how dark it is", 0);
    internal static readonly Question<bool> Camp = new("whether you may camp", true);
    internal static readonly Question<bool> Open = new("open ground", false);

    private const float Wall = .35f, TownWall = 3.2f, GranaryHigh = 3.2f, WatchHigh = 3.0f;
    internal const float WestGateX = -20;

    internal static readonly Color
        Grass = new(.29f, .38f, .22f, 1),
        RoadDirt = new(.44f, .38f, .29f, 1),
        Cobble = new(.47f, .45f, .41f, 1),
        Stone = new(.40f, .39f, .38f, 1),
        Plaster = new(.66f, .60f, .49f, 1),
        Timber = new(.40f, .28f, .17f, 1),
        PaleTimber = new(.58f, .45f, .29f, 1),
        Slate = new(.30f, .33f, .37f, 1),
        Iron = new(.22f, .23f, .26f, 1),
        GrainGold = new(.82f, .70f, .36f, 1),
        Crate = new(.64f, .52f, .30f, 1),
        Water = new(.20f, .34f, .44f, 1),
        Brick = new(.52f, .32f, .26f, 1);

    /// <summary>Redgate's West Gate leaf across x = -20, z in [-2.8, 2.8], swinging inward (east) around its south hinge.</summary>
    internal static readonly Box WestGateLeaf = Solid(new(WestGateX - .08f, 0, -2.8f), new(WestGateX + .08f, 2.4f, 2.8f), Timber);
    internal static readonly Vector3 WestGateHinge = new(WestGateX, 0, 2.8f);
    internal static readonly Box WestGateLeverBox = Solid(new(-19.55f, .9f, 3.15f), new(-19.15f, 1.55f, 3.45f), Iron);
    internal static readonly Box GranaryBinBox = Solid(new(11.6f, 0, -7.8f), new(13.8f, 1.0f, -5.8f), Plaster);

    internal static (Box Box, float Yaw) WestGateLeafAt(float openFraction)
    {
        float yaw = -openFraction * MathF.PI / 2;
        (float sin, float cos) = MathF.SinCos(yaw);
        Vector3 off = WestGateLeaf.Centre - WestGateHinge;
        return (WestGateLeaf with { Centre = WestGateHinge + new Vector3(off.X * cos - off.Z * sin, off.Y, off.X * sin + off.Z * cos) }, yaw);
    }

    internal static Box WestGateHandleAt(bool shut) =>
        Solid(new(-19.40f + (shut ? .12f : -.12f), 1.35f, 3.22f), new(-19.30f + (shut ? .12f : -.12f), 1.75f, 3.38f), PaleTimber);

    private static readonly Box[] RedgateBoxes =
    [
        // Valley approach west of Redgate (including NW road apron to z = -26) and cobblestone market square.
        Solid(new(-34, -1, -20), new(-20, 0, 20), Grass),
        Solid(new(-30, -1, -26), new(-22, 0, -20), Grass),
        Solid(new(-20, -1, -20), new(20, 0, 20), Cobble),

        // Dirt road strips marking the convoy's approach through the West Gate to the Granary.
        Solid(new(-27.4f, -.2f, -26), new(-24.6f, .02f, 1.4f), RoadDirt),
        Solid(new(-24.6f, -.2f, -1.4f), new(5.4f, .02f, 1.4f), RoadDirt),
        Solid(new(3.1f, -.2f, -4.8f), new(5.4f, .02f, -1.4f), RoadDirt),

        // Outer valley edge parapet west of the gate (open road gap at x in [-29, -23] on z = -20).
        Solid(new(-34.6f, -1, -20.6f), new(-34, 2.2f, 20.6f), Stone),
        Solid(new(-34, -1, -20.6f), new(-29, 2.2f, -20), Stone),
        Solid(new(-23, -1, -20.6f), new(-20, 2.2f, -20), Stone),
        Solid(new(-34, -1, 20), new(-20, 2.2f, 20.6f), Stone),

        // Redgate west curtain wall with a 6 m wide West Gate at z in [-3, 3].
        Solid(new(-20.3f, 0, -20), new(-19.7f, TownWall, -3), Stone),
        Solid(new(-20.3f, 0, 3), new(-19.7f, TownWall, 20), Stone),
        Solid(new(-20.3f, 2.8f, -3), new(-19.7f, TownWall + .4f, 3), Stone),

        // Redgate north curtain wall with the North Road arch at x in [-3, 3] and a backstop behind the signpost.
        Solid(new(-20, 0, -20.3f), new(-3, TownWall, -19.7f), Stone),
        Solid(new(3, 0, -20.3f), new(20, TownWall, -19.7f), Stone),
        Solid(new(-3, 2.8f, -20.3f), new(3, TownWall + .4f, -19.7f), Stone),
        Solid(new(-3.2f, 0, -20.5f), new(3.2f, 2.8f, -20.2f), Timber),

        // East and south town walls.
        Solid(new(19.7f, 0, -20), new(20.3f, TownWall, 20), Stone),
        Solid(new(-20, 0, 19.7f), new(20, TownWall, 20.3f), Stone),

        // Joined Redgate Granary at x in [6, 15], z in [-9, 1], open west doorway z in [-5.5, -2.5].
        Solid(new(6, 0, -9), new(6 + Wall, GranaryHigh, -5.5f), Plaster),
        Solid(new(6, 0, -2.5f), new(6 + Wall, GranaryHigh, 1), Plaster),
        Solid(new(6, 2.4f, -5.5f), new(6 + Wall, GranaryHigh, -2.5f), Plaster),
        Solid(new(6 + Wall, 0, -9), new(15, GranaryHigh, -9 + Wall), Plaster),
        Solid(new(6 + Wall, 0, 1 - Wall), new(15, GranaryHigh, 1), Plaster),
        Solid(new(15 - Wall, 0, -9 + Wall), new(15, GranaryHigh, 1 - Wall), Plaster),
        Solid(new(6, GranaryHigh, -9), new(15, GranaryHigh + .25f, 1), Timber),
        // Granary grain bin and side crates.
        GranaryBinBox,
        Solid(new(13.0f, 0, -2.2f), new(14.3f, 1.1f, -.4f), Crate),

        // Watchhouse exterior block on the south side of the square; its north wall at z = 10 holds watchhouse-door.
        Solid(new(-14, 0, 10), new(-6, 3.6f, 17), Brick),
        Solid(new(-14.2f, 3.6f, 9.8f), new(-5.8f, 3.9f, 17.2f), Slate),

        // Market well / stone plinth in the middle of the square.
        Solid(new(-4.8f, 0, -4.8f), new(-3.2f, .95f, -3.2f), Stone),
    ];

    private static readonly Box[] WatchhouseBoxes =
    [
        Solid(new(-.4f, -1, -.4f), new(8.4f, 0, 7.4f), Stone),
        Solid(new(-.4f, 0, -.4f), new(0, WatchHigh, 7.4f), Stone),
        Solid(new(8, 0, -.4f), new(8.4f, WatchHigh, 7.4f), Stone),
        Solid(new(0, 0, -.4f), new(8, WatchHigh, 0), Stone),
        Solid(new(0, 0, 7), new(8, WatchHigh, 7.4f), Stone),
        Solid(new(-.4f, WatchHigh, -.4f), new(8.4f, WatchHigh + .25f, 7.4f), Timber),
        Solid(new(5.4f, 0, 4.4f), new(7.3f, .9f, 6.2f), Timber),
        Solid(new(.6f, 0, 5.2f), new(1.8f, .7f, 6.4f), Crate),
    ];

    private static readonly Box[] NorthbankBoxes =
    [
        // River port cobble yard plus south road apron to z = 22 for departing wagons.
        Solid(new(-16, -1, -14), new(16, 0, 14), Cobble),
        Solid(new(-4, -1, 14), new(4, 0, 22), Grass),
        Solid(new(-1.5f, -.2f, -7), new(1.5f, .02f, 22), RoadDirt),

        // River strip visible beyond the north quay wall.
        Solid(new(-20, -1.2f, -22), new(20, -.4f, -14), Water),
        // Low stone quay parapet along the north riverfront.
        Solid(new(-16, 0, -14.4f), new(16, 1.0f, -14), Stone),
        // West, east, and south yard walls with an open 6 m road arch at x in [-3, 3].
        Solid(new(-16.4f, 0, -14), new(-16, 2.8f, 14), Stone),
        Solid(new(16, 0, -14), new(16.4f, 2.8f, 14), Stone),
        Solid(new(-16, 0, 14), new(-3, 2.8f, 14.4f), Stone),
        Solid(new(3, 0, 14), new(16, 2.8f, 14.4f), Stone),
        Solid(new(-3, 2.8f, 14), new(3, 3.2f, 14.4f), Timber),

        // Guild depot warehouse on the east side (open doorway facing west at z in [-3, 1]).
        Solid(new(6, 0, -8), new(6 + Wall, 3.2f, -3), Timber),
        Solid(new(6, 0, 1), new(6 + Wall, 3.2f, 6), Timber),
        Solid(new(6, 2.4f, -3), new(6 + Wall, 3.2f, 1), Timber),
        Solid(new(6 + Wall, 0, -8), new(14, 3.2f, -8 + Wall), Timber),
        Solid(new(6 + Wall, 0, 6 - Wall), new(14, 3.2f, 6), Timber),
        Solid(new(14 - Wall, 0, -8 + Wall), new(14, 3.2f, 6 - Wall), Timber),
        Solid(new(6, 3.2f, -8), new(14, 3.45f, 6), Slate),
        // Stacked trade crates by the wharf.
        Solid(new(-11, 0, -11), new(-8.5f, 1.2f, -9.2f), Crate),
        Solid(new(-7.8f, 0, -11.4f), new(-6.2f, .9f, -9.8f), Crate),
    ];

    internal static readonly Part RedgatePart = new(
        Id: 1,
        Name: Redgate,
        Zero: new(Valley, Vector3.Zero),
        Middle: new(-7, 0, -2),
        Reach: 32,
        Boxes: RedgateBoxes,
        Least: new(-34, -1, -26),
        Most: new(20, 4, 20));

    internal static readonly Part WatchhousePart = new(
        Id: 2,
        Name: Watchhouse,
        Zero: new(Watchhouse, WatchhouseOffset),
        Middle: new(4, 0, 3.5f),
        Reach: 16,
        Boxes: WatchhouseBoxes,
        Least: new(0, -1, 0),
        Most: new(8, 3.5f, 7));

    internal static readonly Part NorthbankPart = new(
        Id: 3,
        Name: Northbank,
        Zero: new(Valley, NorthbankOrigin),
        Middle: new(0, 0, 4),
        Reach: 24,
        Boxes: NorthbankBoxes,
        Least: new(-16, -1, -14),
        Most: new(16, 4, 22));

    /// <summary>Door leading between Redgate's square and the apart Watchhouse interior.</summary>
    internal static readonly DoorSide WatchhouseDoor = new(
        "watchhouse-door",
        new(Redgate, new(-10, 0, 10), 0),
        "enter-watchhouse",
        "Enter the Watchhouse");

    internal static readonly DoorSide WatchhouseExit = new(
        "watchhouse-exit",
        new(Watchhouse, WatchhouseOffset + new Vector3(4, 0, 0), MathF.PI),
        "leave-watchhouse",
        "Leave the Watchhouse");

    /// <summary>Road signposts connecting Redgate and Northbank across 1.2 km of valley.</summary>
    internal static readonly DoorSide NorthbankPost = new(
        "northbank-post",
        new(Redgate, new(0, 0, -19.8f), MathF.PI),
        "travel-northbank",
        "Travel to Northbank (1.2 km)",
        IsSignpost: true);

    internal static readonly DoorSide RedgatePost = new(
        "redgate-post",
        new(Northbank, new(4.2f, 0, 13.8f), 0),
        "travel-redgate",
        "Travel to Redgate (1.2 km)",
        IsSignpost: true);

    internal static readonly (DoorSide Side, DoorSide Other)[] Links =
    [
        (WatchhouseDoor, WatchhouseExit),
        (WatchhouseExit, WatchhouseDoor),
        (NorthbankPost, RedgatePost),
        (RedgatePost, NorthbankPost),
    ];

    /// <summary>Which loadable ground piece holds a given spot.</summary>
    internal static Part PartOf(Atlas atlas, in Spot spot)
    {
        if (!atlas.Together(spot.Place, Valley)) return WatchhousePart;
        return Vector3.Distance(atlas.In(Valley, spot).Feet, NorthbankOrigin) < 100 ? NorthbankPart : RedgatePart;
    }

    /// <summary>Builds the Atlas with joined and apart places and their inherited properties.</summary>
    internal static Atlas BuildAtlas()
    {
        Atlas atlas = new();
        Place valley = atlas.Outermost(Valley, SquareSide)
            .Says(Called, "the valley")
            .Says(Law, null)
            .Says(Open, true)
            .Says(Camp, true);

        Place redgate = atlas.Joined(Redgate, valley, new Bounds(new(-20, -1, -20), new(20, 12, 20)))
            .Says(Called, "Redgate")
            .Says(Law, "the Crown")
            .Says(Camp, false);

        atlas.Joined(Granary, redgate, new Bounds(new(6 + Wall / 2, -1, -9), new(15, GranaryHigh + .3f, 1)))
            .Says(Called, "Redgate Granary")
            .Says(Open, false)
            .Says(Roof, true)
            .Varies(Dark, (_, outside) => MathF.Max(outside, .25f));

        atlas.Apart(Watchhouse, redgate, WatchhouseDoor.At.Feet)
            .Says(Called, "Redgate Watchhouse")
            .Says(Open, false)
            .Says(Roof, true)
            .Says(Dark, .55f);

        atlas.Joined(Northbank, valley, new Bounds(new(-16, -1, -14), new(16, 12, 14)), NorthbankOrigin)
            .Says(Called, "Northbank")
            .Says(Law, "the Guild")
            .Says(Camp, false);

        return atlas;
    }

    private static Box Solid(Vector3 min, Vector3 max, Color color) => new((min + max) / 2, max - min, color);
}
