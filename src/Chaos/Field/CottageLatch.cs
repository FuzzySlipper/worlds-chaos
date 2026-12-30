using System.Numerics;
using Chaos.Voxels;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

/// <summary>The spring latch, hinge and hand share one action timeline. Up to
/// the click we can withdraw. After it the door has its own momentum.</summary>
internal sealed class CottageLatch(ChaosVoxelCountry country)
{
    // The country renderer also has an inert latch. Only an active
    // cottage study requests its obstacles, handle or hinge.
    private ChaosCottage Cottage => country.Cottage!;
    private const float Cell = ChaosCottage.VoxelSize;
    private const float Width = ChaosCottage.DoorWidth * Cell;
    private const float Swing = 1.47f;
    internal const float Click = 1.24f;
    internal const float Released = 1.57f;
    internal const float Regrip = 2.52f;
    internal int ObstacleCount => Cottage.Plan switch
    {
        { OrchardRoom: true } => 10 + Cottage.SiteBounds.Count,
        { HasVeranda: true, RoomLayout: not null } => 18 + Cottage.SiteBounds.Count,
        { RoomLayout: not null } => 12 + Cottage.StreetSteps + Cottage.SiteBounds.Count
            + (Cottage.ShopWalk is { } row ? 3 + row.Lamps.Length : 0),
        { Heights: true } or { Caravan: true } => 19 + Cottage.StreetSteps + Cottage.SiteBounds.Count,
        { HasVeranda: true } => 25,
        { IsUrban: true } plan => 19 + Cottage.StreetSteps + (plan.Form.Urban == "warehouse" ? 1 : 0)
            + (Cottage.ShopWalk is { } walk ? 3 + walk.Lamps.Length : 0),
        { Form.Turret: true } => 19,
        _ => 17
    };
    private const float ShutAt = 4.8f;
    private const float End = 6.1f;
    private float spring;
    private float retreat;
    private float leverAtRelease;
    internal float Time { get; private set; }
    internal bool Active { get; private set; }
    internal bool Returning { get; private set; }
    internal float ReturnBlend => Smooth(0, .49f, retreat);
    internal float Angle => Swing * Smooth(Click, 2.48f, spring) * (1 - Smooth(ShutAt, End, spring));
    private float Press => Returning ? leverAtRelease * (1 - Smooth(0, .22f, retreat))
        : Smooth(1.00f, Click, Time) * (1 - Smooth(1.40f, 1.80f, Time));
    internal Transform Leaf => Cottage.DoorPose(country.OriginX, country.OriginZ, Angle);
    private Vector3 Hinge => Cottage.HingeWorld - new Vector3(country.OriginX, 0, country.OriginZ);
    internal Vector3 Approach => Hinge + new Vector3(.77f, 0, -.97f);

    internal Transform Lever
    {
        get
        {
            Transform leaf = Leaf;
            return new(leaf.Translation + Vector3.Transform(new Vector3(15 * Cell, 19.5f * Cell, 0), leaf.Rotation),
                leaf.Rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -.35f * Press), Vector3.One);
        }
    }

    internal Vector3 Handle
    {
        get
        {
            Transform lever = Lever;
            return lever.Translation + Vector3.Transform(new Vector3(0, -.123f, -.094f), lever.Rotation);
        }
    }

    internal bool InReach(Vector3 eye, Vector3 forward, bool following = false)
    {
        Vector3 to = Handle - eye;
        float depth = Vector3.Dot(to, forward);
        float distance = to.Length();
        return eye.Z < Hinge.Z - .21f && depth > .15f &&
            distance < (following ? 1.42f : 1.12f) &&
            depth > (following ? .55f : .78f) * distance;
    }

    internal bool Begin(Vector3 eyes, Vector3 forward)
    {
        if (Active || spring != 0 || !InReach(eyes, forward)) return false;
        Active = true;
        Time = 0;
        return true;
    }

    internal void Cancel()
    {
        if (!Active || Returning || Time >= Released) return;
        leverAtRelease = Press;
        Returning = true;
    }

    internal void Reset()
    {
        Active = Returning = false;
        Time = spring = retreat = 0;
    }

    internal void Step(float seconds, Vector3 feet)
    {
        if (spring > 0)
        {
            // There is a latch only on the outside. Wait until the player
            // is back on the porch and clear of the threshold.
            bool clear = feet.Z < Hinge.Z - .55f;
            if (spring < ShutAt || clear) spring += seconds;
            // Reopen if the traveller steps back into the sweep as it shuts.
            else if (spring > ShutAt) spring = Math.Max(ShutAt, spring - seconds);
            if (spring >= End) spring = 0;
        }
        if (!Active) return;
        if (Returning)
        {
            retreat += seconds;
            if (retreat < .49f) return;
        }
        else
        {
            float previous = Time;
            Time += seconds;
            if (previous < Click && Time >= Click) spring = Time;
            if (Time < Regrip) return;
        }
        Active = Returning = false;
        Time = retreat = 0;
    }

    private static (int Reach, int Side) CaravanPorch(string? form) => form switch
    {
        "sailmill" or "wheelwright" => (-56, 55),
        "council" => (-65, 39), "silkyard" => (-64, 57),
        _ => (-54, 21)
    };

    private static (int Reach, int Side) HeightsPorch(string? form) => form switch
    {
        "cacao" => (-61, 56), "raincourt" => (-56, 56), _ => (-54, 21)
    };

    // Player motion uses the country's terrain session. Include the porch
    // and threshold from the finer cottage grid in the same obstacle list.
    internal void Place(Span<CharacterObstacle> boxes)
    {
        Vector3 origin = Hinge;
        CharacterObstacle Block(ulong id, Vector3 min, Vector3 max) =>
            new(ChaosCottage.DoorId + id, new(origin, Quaternion.Identity, Vector3.One),
                min * Cell, max * Cell, true, Vector3.Zero, Vector3.Zero);
        boxes[0] = DoorObstacle();
        // Landing and the two steps down to the path.
        boxes[1] = Block(11, new(-11, -32, -23), new(30, 0, 0));
        int depth = Cottage.WalkDepth;
        boxes[2] = Block(12, new(-4, -32, -26-depth), new(23, -2, -23-depth));
        boxes[3] = Block(13, new(-4, -32, -29-depth), new(23, -4, -26-depth));
        // Floor and the five wall spans either side of the opening.
        var plan = Cottage.Plan;
        boxes[4] = Block(14, new(-40, -32, 0), new(61 + plan.East, -1, 75 + plan.Rear));
        boxes[5] = Block(15, new(-45, -4, -5), new(0, 37, 0));
        boxes[6] = Block(16, new(ChaosCottage.DoorWidth, -4, -5), new(66 + plan.East, 37, 0));
        boxes[7] = Block(17, new(-45, -4, 0), new(-40, 37, 75 + plan.Rear));
        boxes[8] = Block(18, new(61 + plan.East, -4, 0), new(66 + plan.East, 37, 75 + plan.Rear));
        boxes[9] = Block(19, new(-45, -4, 75 + plan.Rear), new(66 + plan.East, 37, 80 + plan.Rear));

        // Furnishings are measured in the builder's cells, relative to
        // the floor grid. The hinged leaf starts at (-11, 3, -37) there.
        Vector3 hinge = new(-11, 3, -37);
        CharacterObstacle Furniture(ulong id, Vector3 low, Vector3 high, Vector3 shift = default) =>
            Block(id, low + shift - hinge, high + shift - hinge);
        if (Cottage.ShopWalk is { } walk)
        {
            boxes[^3] = Furniture(29, new(walk.Left,-32,-60-depth), new(walk.Right,3,-60));
            // The two runs of neighbouring counters are closed studies.
            boxes[^2] = Furniture(30, new(walk.Left,-30,-61), new(-56,40,-42));
            boxes[^1] = Furniture(31, new(55+plan.East,-30,-61), new(walk.Right,40,-42));
            for (int i = 0; i < walk.Lamps.Length; i++)
            {
                int x = walk.Lamps[i];
                boxes[boxes.Length - 3 - walk.Lamps.Length + i] = Furniture((ulong)(32+i),
                    new(x-3, 3, -62-depth), new(x+4, 48, -56-depth));
            }
        }
        if (plan.OrchardRoom)
        {
            int i = 10;
            foreach (var b in Cottage.SiteBounds)
            {
                boxes[i] = Furniture((ulong)(200 + i), b.Min, b.Max);
                i++;
            }
            return;
        }
        if (plan.HasVeranda)
        {
            int first = plan.RoomLayout == null ? 17 : 10;
            // The gallery replaces the short stone landing. Keep the centre
            // open all the way to the steps and the side decks accessible.
            const int left = ChaosCottage.VerandaLeft, front = ChaosCottage.VerandaFront;
            int right = ChaosCottage.VerandaRight + plan.East, back = plan.BackWall + 6;
            boxes[1] = Furniture(11, new(left,-28,front), new(right,3,-37));
            boxes[2] = Furniture(12, new(-16,-20,front-4), new(13,1,front));
            boxes[3] = Furniture(13, new(-17,-20,front-8), new(14,-1,front-4));
            boxes[first] = Furniture(27, new(-18,-20,front-12), new(15,-3,front-8));
            boxes[first + 1] = Furniture(28, new(left,-28,-37), new(-56,3,back));
            boxes[first + 2] = Furniture(29, new(55+plan.East,-28,-37), new(right,3,back));
            boxes[first + 3] = Furniture(30, new(left,3,front), new(-14,36,front+7));
            boxes[first + 4] = Furniture(31, new(12,3,front), new(right,36,front+7));
            boxes[first + 5] = Furniture(32, new(left,3,front+7), new(left+7,36,back));
            boxes[first + 6] = Furniture(33, new(right-7,3,front+7), new(right,36,back));
            boxes[first + 7] = Furniture(34, new(-81,3,-57), new(-57,21,-47));
            if (plan.RoomLayout != null)
            {
                int i = 18;
                foreach (var b in Cottage.SiteBounds)
                {
                    boxes[i] = Furniture((ulong)(200 + i), b.Min, b.Max);
                    i++;
                }
                return;
            }
        }
        if (plan.RoomLayout != null)
        {
            if (plan.Railway)
            {
                boxes[10] = Furniture(27, new(-19,3,-60), new(-17,19,-42));
                boxes[11] = Furniture(28, new(15,3,-60), new(17,19,-42));
            }
            else if (plan.Caravan)
            {
                var (reach, side) = CaravanPorch(plan.Form.Urban);
                boxes[10] = Furniture(27, new(-side, -30, reach), new(-18, 38, -42));
                boxes[11] = Furniture(28, new(15, -30, reach), new(side + plan.East, 38, -42));
            }
            else if (plan.Celestial)
            {
                bool gallery = plan.Form.Urban == "lodge";
                boxes[10] = Furniture(27, new(gallery ? -59 : -30,-28,-61), new(-18,42,-42));
                boxes[11] = Furniture(28, new(15,-28,-61), new(gallery ? 58+plan.East : 27,42,-42));
            }
            else if (plan.DeadLabour)
            {
                int left = ShiftMotion.Left, right = ShiftMotion.Right(plan);
                boxes[10] = Furniture(27, new(left-19,-28,-68), new(left+20,42,-42));
                boxes[11] = Furniture(28, new(right-plan.EngineWing-19,-28,-68), new(right+20,42,-42));
            }
            else if (plan.Heights)
            {
                var (reach, side) = HeightsPorch(plan.Form.Urban);
                boxes[10] = Furniture(27, new(-side, -30, reach), new(-13, 38, -42));
                boxes[11] = Furniture(28, new(10, -30, reach), new(side + plan.East, 38, -42));
            }
            else if (plan.Canal)
            {
                boxes[10] = Furniture(27, new(-57,-28,-61), new(-17,40,-42));
                boxes[11] = Furniture(28, new(14,-28,-61), new(56+plan.East,40,-42));
            }
            else
            {
                (int front, int width) = plan.Form.Urban switch
                {
                    "customs" => (-64,54), "packet" => (-66,56),
                    "baths" => (-57,47), "yali" => (-47,52),
                    _ => (-54,21)
                };
                boxes[10] = Furniture(27, new(-width,-30,front), new(-12,38,-42));
                boxes[11] = Furniture(28, new(9,-30,front), new(width+plan.East,38,-42));
            }
            int next = 12;
            foreach (var b in Cottage.SiteBounds)
            {
                boxes[next] = Furniture((ulong)(200 + next), b.Min, b.Max);
                next++;
            }
            for (int i=0; i<Cottage.StreetSteps; i++)
            {
                var (top, back) = Cottage.StreetTread(i);
                boxes[next++] = Furniture((ulong)(40+i), new(-15,top-12,back-4), new(12,top,back));
            }
            return;
        }
        boxes[10] = Furniture(20, new(-8, 2, 5), new(22, 14, 23), plan.Desk);    // table
        boxes[11] = Furniture(21, new(11, 2, -5), new(20, 10, 4), plan.Desk);    // seat
        boxes[12] = Furniture(22, new(11, 10, -5), new(20, 18, -4), plan.Desk);  // chair back
        boxes[13] = Furniture(23, new(-39, 2, 26), new(-11, 13, 35), plan.Seat); // settle
        boxes[14] = Furniture(24, new(-51, 2, -6), new(-37, 25, 22)); // hearth
        boxes[15] = Furniture(25, new(-51, 2, -35), new(-40, 15, -8));
        boxes[16] = Furniture(26, new(40, 2, 0), new(50, 36, 34), plan.Dresser);
        if (plan.IsUrban)
        {
            if (plan.Heights || plan.Caravan)
            {
                var (reach, side) = plan.Heights ? HeightsPorch(plan.Form.Urban) : CaravanPorch(plan.Form.Urban);
                int cut = plan.Caravan ? 18 : 13;
                boxes[17] = Furniture(27, new(-side, -30, reach), new(-cut, 38, -42));
                boxes[18] = Furniture(28, new(cut - 3, -30, reach), new(side + plan.East, 38, -42));
                int k = 0;
                foreach (var b in Cottage.SiteBounds)
                {
                    boxes[19 + k] = Furniture((ulong)(200 + k), b.Min, b.Max);
                    k++;
                }
            }
            else if (plan.Canal)
            {
                boxes[17] = Furniture(27, new(-57,-28,-61), new(-17,40,-42));
                boxes[18] = Furniture(28, new(14,-28,-61), new(56+plan.East,40,-42));
            }
            else if (plan.Celestial)
            {
                bool gallery = plan.Form.Urban == "lodge";
                boxes[17] = Furniture(27, new(gallery ? -59 : -30,-28,-61), new(-18,42,-42));
                boxes[18] = Furniture(28, new(15,-28,-61), new(gallery ? 58+plan.East : 27,42,-42));
            }
            else
            {
                boxes[17] = Furniture(27, new(-19,3,-60), new(-17,19,-42));
                boxes[18] = Furniture(28, new(15,3,-60), new(17,19,-42));
            }
            for (int i=0; i<Cottage.StreetSteps; i++)
            {
                var (top, back) = Cottage.StreetTread(i);
                boxes[19+i] = Furniture((ulong)(40+i), new(-15,top-12,back-4), new(12,top,back));
            }
            if (plan.Form.Urban == "warehouse")
                boxes[^1] = Furniture(29, new(21+plan.East,-25,-63), new(55+plan.East,25,-42));
            return;
        }
        // The round tower occupies the front corner.
        if (!plan.Form.Turret) return;
        boxes[17] = Furniture(27, new(28, 2, -37), new(50, 42, -17), plan.Tower);
        boxes[18] = Furniture(28, new(35, 2, -17), new(50, 42, -7), plan.Tower);
    }

    // CharacterObstacle expects world-aligned bounds relative to its
    // translation. Project the width and thickness onto the two ground axes.
    internal CharacterObstacle DoorObstacle()
    {
        (float sin, float cos) = MathF.SinCos(Angle);
        const float depth = 2 * Cell;
        return new(ChaosCottage.DoorId, new(Hinge, Quaternion.Identity, Vector3.One),
            new(0, 0, -depth * cos), new(Width * cos + depth * sin, ChaosCottage.DoorHeight * Cell, Width * sin),
            true, Vector3.Zero, Vector3.Zero);
    }
}
