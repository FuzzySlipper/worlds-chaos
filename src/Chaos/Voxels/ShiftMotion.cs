using System.Numerics;
using Chaos.Buildings;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// All distances here are 6.25 cm building cells. A moving piece's transform
// starts at its grid corner, in exactly the space used by the static shell.
internal readonly record struct ShiftPart(ShiftMesh Mesh, Vector3 Corner, Quaternion Turn, Vector3 Scale);

internal sealed partial class ShiftMotion
{
    internal const int Left = -37;
    internal static int Right(CottagePlan plan) => 33 + plan.East;
    internal static int PumpX(CottagePlan plan, int side) => side < 0 ? Left - 10 : Right(plan) + 10;

    private static readonly ShiftMesh head = ShiftMesh.Head(), chest = ShiftMesh.Chest(),
        longBone = ShiftMesh.Limb(false), paired = ShiftMesh.Limb(true), boot = ShiftMesh.Boot(), fist = ShiftMesh.Fist(),
        wheel = ShiftMesh.Wheel(), beam = ShiftMesh.Beam(), cage = ShiftMesh.Cage();
    private readonly Dictionary<uint, ShiftMesh> blocks = [];
    private readonly List<ShiftPart> parts = new(224);
    private readonly (CottagePlan Home, Vector3 Offset)[] sites;
    private readonly bool fort;
    private readonly PorteLanding? harbour;
    private readonly Vector3? chimeBeam;
    private Vector3 shift;

    // A working harbour has its own pier origin. The signal arms and
    // standards travel with their houses when the street shifts.
    internal ShiftMotion(PorteLanding landing)
    {
        harbour = landing;
        sites = [];
    }

    internal ShiftMotion(CottagePlan plan, CottageComparison? comparison = null, Vector3? chimeBeam = null)
    {
        this.chimeBeam = chimeBeam;
        fort = comparison?.Fort != null;
        harbour = comparison?.Harbour;
        List<(CottagePlan Home, Vector3 Offset)> row = [];
        if (plan.HasMotion) row.Add((plan, Vector3.Zero));
        foreach (var n in comparison?.Neighbours ?? [])
            if (n.Home.HasMotion) row.Add((n.Home, new(n.X, n.Y, n.Z)));
        sites = row.ToArray();
    }

    internal IReadOnlyList<ShiftPart> Pose(double seconds)
    {
        parts.Clear();
        if (harbour != null)
        {
            shift = Vector3.Zero;
            if (harbour.Frozen) FreightSledge(seconds);
            else Ferry(seconds);
        }
        if (chimeBeam is { } pin)
        {
            shift = Vector3.Zero;
            Chimes(pin, (float)(seconds % 12 * Math.Tau/12));
        }
        if (fort)
        {
            shift = Vector3.Zero;
            WallGuns();
            FreightCar((float)(seconds % 14 / 14));
        }
        foreach (var (home, offset) in sites)
        {
            shift = offset;
            switch (home.Form.Urban)
            {
                case "pump": Drainage(home, (float)(seconds % 4 * Math.Tau / 4)); break;
                case "lift": Hoist(home, (float)(seconds % 10 * Math.Tau / 10)); break;
                case "exchange": Exchange(home, (float)(seconds % 5 * Math.Tau / 5)); break;
                case "astrolabe": Orrery(home, (float)(seconds % 16 * Math.Tau / 16)); break;
                case "lodge": WindLamps(home, (float)(seconds % 6 * Math.Tau / 6)); break;
                case "ember": FloatingFire(home, (float)(seconds % 4 * Math.Tau / 4)); break;
                case "post": LetterCarrier(home, (float)(seconds % 8 / 8)); break;
                case "cistern": LiftWater(home, (float)(seconds % 5 / 5)); break;
                case "teahouse": PourTea((float)(seconds % 9 / 9)); break;
                case "silk": Weave(home, (float)(seconds % 3 / 3)); break;
                case "signal": SignalArms(home, (float)(seconds % 12)); break;
                case "customs": CustomsSilk(home, (float)(seconds % 8 * Math.Tau/8)); break;
                case "packet": PacketSignal(home, (float)(seconds % 8 * Math.Tau/8)); break;
                case "sailmill":
                    TurnSails(home,(float)(seconds % 18 * Math.Tau/18));
                    break;
            }
            if(home.Caravan) WindCords(home,(float)(seconds % 6 * Math.Tau/6));
        }
        return parts;
    }

    private void Place(ShiftMesh mesh, Vector3 at, Quaternion turn, Vector3 scale)
    {
        Vector3 corner = at - Vector3.Transform(mesh.Foot * mesh.PitchCells * scale, turn);
        corner += shift;
        parts.Add(new(mesh, corner, turn, scale));
    }

    private void Place(ShiftMesh mesh, Vector3 at) => Place(mesh, at, Quaternion.Identity, Vector3.One);

    private ShiftMesh BlockMesh(uint slot)
    {
        if (!blocks.TryGetValue(slot, out var mesh))
        {
            mesh = new(2, 2, 2, 1, 1, 1, .5f);
            mesh.Fill(-1, -1, -1, 2, 2, 2, slot);
            blocks.Add(slot, mesh);
        }
        return mesh;
    }

    private void Block(uint slot, Vector3 at, Vector3 size) =>
        Place(BlockMesh(slot), at, Quaternion.Identity, size);

    private static Quaternion Swing(Vector3 axis)
    {
        var direction = Vector3.Normalize(axis);
        return direction.Y < -.99999f ? new Quaternion(1, 0, 0, 0) :
            Quaternion.Normalize(new Quaternion(direction.Z, 0, -direction.X, 1 + direction.Y));
    }

    private void Joint(ShiftMesh piece, Vector3 start, Vector3 end, float thickness = 1)
    {
        Vector3 axis = end - start;
        Place(piece, start, Swing(axis), new(thickness, axis.Length() / 6f, thickness));
    }

    // Link a wrist to an actual machine handle. Solve the elbow in the
    // outward/downward plane rather than stretching the forearm to the target.
    private void Arm(Vector3 shoulder, Vector3 grip, int side)
    {
        Vector3 span = grip - shoulder;
        var axis = Vector3.Normalize(span);
        var guide = new Vector3(.56f * side, -1, .38f);
        var bend = Vector3.Normalize(guide - axis * Vector3.Dot(axis, guide));
        const float upper = 5.25f, lower = 4.9f;
        float along = (upper * upper - lower * lower + span.LengthSquared()) / (2 * span.Length());
        var elbow = shoulder + along * axis + bend * MathF.Sqrt(Math.Max(0, upper * upper - along * along));
        Joint(longBone, shoulder, elbow);
        Joint(paired, elbow, grip, .86f);
        Place(fist, grip);
    }

    private void Worker(Vector3 feet, float lean, float glance, Vector3 a, Vector3 b, float cycle, bool seated = false)
    {
        Vector3 hip = feet + new Vector3(0, seated ? 8.8f : 15, 0);
        var pitch = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -lean);
        var look = Quaternion.CreateFromYawPitchRoll(glance, -.12f - lean * .75f, 0);
        Place(chest, hip, pitch, Vector3.One);
        Vector3 neck = hip + Vector3.Transform(new Vector3(0, 9.6f, 0), pitch);
        Place(head, neck, look, Vector3.One);
        // A short flexible feed from the wall to the brass connector beside
        // the skull. Keep both contacts fixed as the worker bends and rises.
        Vector3 end = neck + Vector3.Transform(new Vector3(2, 2, 0), look);
        Vector3 socket = feet + new Vector3(5, seated ? 26 : 29, -45.5f - feet.Z);
        Block(Copper, socket, new(2.5f, 2.5f, 3));
        Feed(socket, end, cycle);
        if (!seated)
        {
            Block(TimberDark, hip + new Vector3(0, -1, -1.2f), new(5, 3.8f, .54f));
            Block(CastIron, hip + new Vector3(0, -2.3f, -1.5f), new(4.7f, 1, .38f));
            Block(Copper, hip + new Vector3(-1.9f, -1.6f, -1.57f), new(.62f, 1.8f, .32f));
        }
        for (int s = -1; s <= 1; s += 2)
        {
            var ankle = feet + new Vector3(2.4f * s, 1.25f, seated ? -6 : s * 1.4f);
            var knee = feet + new Vector3(2.1f * s, seated ? 9 : 8.25f, seated ? -7.25f : -1.2f + s * .72f);
            Joint(longBone, hip + new Vector3(1.55f * s, 0, 0), knee, 1.13f);
            Joint(paired, knee, ankle, 1.08f);
            Place(boot, ankle);
            var shoulder = hip + Vector3.Transform(new Vector3(2.9f * s, 8, 0), pitch);
            Arm(shoulder, s < 0 ? a : b, s);
        }
    }

    private void Feed(Vector3 socket, Vector3 end, float phase)
    {
        var control = Vector3.Lerp(socket, end, .52f) + new Vector3(4, 3, 0);
        Vector3 At(float u) => Vector3.Lerp(Vector3.Lerp(socket, control, u), Vector3.Lerp(control, end, u), u);
        var previous = socket;
        for (int i = 1; i <= 7; i++)
        {
            var next = At(i / 7f);
            Vector3 axis = next - previous;
            uint slot = i is 1 or 7 ? Copper : Charge;
            Place(BlockMesh(slot), (next + previous) / 2, Swing(axis), new(.51f, axis.Length() + .25f, .51f));
            previous = next;
        }
        Block(Phosphor, At(phase - MathF.Floor(phase)), new(.91f, .91f, .91f));
    }

    private void Drainage(CottagePlan plan, float t)
    {
        float halfSpan = 45 + plan.East * .5f, mid = -2 + plan.East * .5f;
        float stroke = MathF.Sin(t) * 3.8f;
        float angle = MathF.Asin(stroke / halfSpan);
        Place(beam, new(mid, 94, -58), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle), new(halfSpan / 45, 1, 1));
        Block(Copper, new(mid, 94, -61), new(6, 6, 3));
        Place(wheel, new(mid, 74, -53), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, t), Vector3.One);
        // A slotted yoke on the rising rod takes the vertical component
        // of the wheel's crank pin. The two slides meet at both dead centres.
        float crank = mid + MathF.Cos(t) * 3.8f;
        Block(Copper, new(crank, 74 + stroke, -57), new(2, 2, 8));
        Block(CastIron, new(crank, 74 + stroke, -61), new(2.5f, 2.5f, 1));
        Block(CastIron, new(mid + (halfSpan + 5) / 2, 74 + stroke, -59), new(halfSpan - 5, 1.8f, 2));
        Block(Copper, new(mid - 5.5f, 74 + stroke, -59), new(1, 4, 2));
        Block(Copper, new(mid + 5.5f, 74 + stroke, -59), new(1, 4, 2));
        foreach (float dy in (ReadOnlySpan<float>)[-1.5f, 1.5f])
            Block(Copper, new(mid, 74 + stroke + dy, -59), new(11, 1, 2));
        for (int s = -1; s <= 1; s += 2)
        {
            float worker = s < 0 ? Left : Right(plan);
            float height = 26 + s * stroke;
            float pin = mid + s * halfSpan * MathF.Cos(angle);
            Block(Copper, new(pin, height + 34, -60), new(1.8f, 68, 1.8f));
            Block(CastIron, new(pin, 94 + s * stroke, -60), new(4, 4, 5));
            Block(Phosphor, new(pin, 94 + s * stroke, -63), new(2, 2, 1));
            Block(Enamel, new(worker + 3 * s, height, -60), new(17, 1.4f, 1.5f));
            Block(Copper, new(pin, height, -60), new(3, 3, 3));
            Worker(new(worker, 7, -52), .34f - .065f * s * stroke, -s * .17f,
                new(worker - 3.4f, height, -60), new(worker + 3.4f, height, -60), t / MathF.PI + s * .25f);
            Current(-2 + s * 45 + plan.East * .5f, 64, -18, 23, t + s * 1.7f);
        }
    }

    private void Hoist(CottagePlan plan, float t)
    {
        // The cage and counterweight share one travel, including the short
        // dwell at both landings. The wheels roll the paid-out rope length.
        float q = .5f - .5f * MathF.Cos(t);
        float travel = 46 * q * q * (3 - 2 * q);
        float right = Right(plan), platform = 7 + travel;
        Place(cage, new(right, platform, -55));
        for (int s = -1; s <= 1; s += 2)
        {
            int x = s < 0 ? Left : Right(plan);
            Place(wheel, new(x, 124, -69), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, travel / 12), Vector3.One);
            float bottom = s < 0 ? 92 - travel : platform + 36;
            Block(Copper, new(x + 12 * s, (124 + bottom) / 2, -68), new(1, 124 - bottom, 1));
            Block(CastIron, new(x + 12 * s, bottom, -62), new(2, 2, 13));
        }
        Block(Copper, new((Left + right) / 2, 136, -68), new(right - Left, 1, 1));
        // The low stop clears the capstan operator and its supply cable.
        Block(CastIron, new(Left, 88.5f - travel, -50), new(29, 7, 9));
        Block(Patina, new(Left, 88.5f - travel, -55), new(27, 5, 2));
        Block(Copper, new(Left, 88.5f - travel, -56), new(23, 1, 1));
        Block(CastIron, new(Left - 12, 92 - travel, -54), new(2, 2, 7));
        Block(Copper, new(right - 6, platform + 18, -61), new(12, 1, 1));
        Worker(new(right - 6, platform + 3, -55), .2f, -.30f + .14f * MathF.Sin(t),
            new(right - 10, platform + 18, -61), new(right - 2, platform + 18, -61), t * 5 / MathF.Tau);
        // The operator drives the capstan, the porter steadies the cargo.
        float turn = travel / 5.8f;
        Block(CastIron, new(Left, 15.5f, -63), new(3, 17, 3));
        Block(Copper, new(Left, 24, -62), new(2, 2, 6));
        Block(Patina, new(Left, 8, -63), new(9, 2, 5));
        Place(wheel, new(Left, 24, -60), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, turn), new Vector3(.46f));
        float dx = MathF.Cos(turn) * 3.6f, dy = MathF.Sin(turn) * 3.6f;
        var handle = new Vector3(Left + dx, 24 + dy, -58);
        Block(Copper, handle, new(7, 1, 1.5f));
        Worker(new(Left, 7, -51), .44f - .057f * dy, .15f, handle - new Vector3(2.7f, 0, 0), handle + new Vector3(2.7f, 0, 0), t * 6 / MathF.Tau);
        Current(-2, 101, -42, 31, t * 3);
    }

    private void Exchange(CottagePlan plan, float t)
    {
        int n = 0;
        for (int s = -1; s <= 1; s += 2)
        {
            int centre = s < 0 ? Left : Right(plan);
            Block(Timber, new(centre, 18, -62), new(30, 2, 8));
            Block(Copper, new(centre, 17, -66), new(30, 1, 1));
            foreach (int side in (ReadOnlySpan<int>)[-1, 1])
            {
                int x = centre + 8 * side;
                float phase = t * 4 + n * 1.43f;
                float key = MathF.Max(0, MathF.Sin(phase));
                float reply = MathF.Max(0, MathF.Cos(phase * 1.5f));
                Block(CastIron, new(x, 12, -62), new(2, 10, 3));
                Block(TimberDark, new(x, 14, -51), new(10, 2, 7));
                Block(CastIron, new(x, 10, -51), new(3, 6, 4));
                Block(Porcelain, new(x, 19.5f, -62), new(11, 1, 6));
                Key(x - 3, key);
                Key(x + 3, reply);
                Block(Charge, new(x, 21, -64), new(2, 2, 2));
                Block(Phosphor, new(x, 21.5f + key, -65), new(1, 1 + key, 1));
                Block(Copper, new(x, 18, -66.5f), new(7, 2, 1));
                Block(Bone, new(x, 19.8f, -65.6f), new(1.7f, .55f, 3.5f));
                Block(Bone, new(x, 17.25f, -67.25f), new(1.7f, 5.2f, .42f));
                for (int mark = 0; mark < 5; mark++)
                    Block(Pitch, new(x, 18.8f - mark * .8f, -67.48f), new((mark+n)%3 == 0 ? 1f : .42f, .25f, .16f));
                Worker(new(x, 7, -52), .38f - .14f * key, .17f * MathF.Sin(phase / 4),
                    new(x - 3, 21.5f + 1.5f * key, -61), new(x + 3, 21.5f + 1.5f * reply, -61), t * 3 / MathF.Tau + n * .25f, true);
                n++;
            }
        }
        for (int x = Left; x <= Right(plan); x += 21) Current(x, 55, -17, 21, t * 2 + x * .07f);

        void Key(int x, float press)
        {
            Block(Patina, new(x, 20, -64), new(2.5f, 2, 2));
            Vector3 arm = new(0, 1.5f * press, 3);
            Place(BlockMesh(Copper), new Vector3(x, 20.5f, -64) + arm * .5f, Swing(arm), new(.9f, arm.Length(), .8f));
            Block(CastIron, new(x, 20.65f + 1.5f * press, -61), new(2.4f, .9f, 1.9f));
        }
    }

    private void Current(float x, float y, float z, float height, float phase)
    {
        // Small charges circulate up the face of the cylinder, visible
        // between the two standards. No independent clock or random rolls.
        for (int i = 0; i < 3; i++)
        {
            float a = phase + i * MathF.Tau / 3;
            float r = (i == 0 ? 2.35f : 1.35f) + .4f * MathF.Sin(a);
            Block(i == 0 ? Core : Phosphor, new(x + MathF.Cos(a) * 1.8f, y + height / 2 + MathF.Sin(a) * (height / 2 - 6), z - 5.5f), new(r, r, r));
        }
    }
}
