using System.Numerics;
using Chaos.Buildings;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// All distances here are 6.25 cm building cells. A moving piece's transform
// starts at its grid corner, in exactly the space used by the static shell.
internal readonly record struct ShiftPart(ShiftMesh Mesh, Vector3 Corner, Quaternion Turn, Vector3 Scale)
{
    internal Vector3? Support { get; init; }
}

internal sealed partial class ShiftMotion
{
    internal const int Left = -37;
    internal static int Right(CottagePlan plan) => 33 + plan.East;
    internal static int BayX(CottagePlan plan, int bay) =>
        bay == 0 ? Left : Right(plan) - (plan.MachineBays - 1 - bay) * 40;
    internal static int PumpX(CottagePlan plan, int side) => side < 0 ? Left - 10 : Right(plan) + 10;

    private static readonly ShiftMesh wheel = ShiftMesh.Wheel(), beam = ShiftMesh.Beam(),
        cage = ShiftMesh.Cage(), flywheel = ShiftMesh.Flywheel();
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
                case "pump" or "pumphall": Drainage(home, (float)(seconds % 4 * Math.Tau / 4)); break;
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
            if (home.OrchardRoom) OrchardFitting(home.RoomLayout!, seconds);
            if (home.Railway && home.RoomLayout is { } layout) RailwayFitting(layout, seconds);
            if (home.HasVeranda) VerandaFitting(home, seconds);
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

    // Link a moving fitting to its own architectural cell. All its pieces
    // disappear together when the support is broken.
    private void SupportedFrom(int first, Vector3 support)
    {
        for (int i = first; i < parts.Count; i++)
            parts[i] = parts[i] with { Support = support + shift };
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

    // The rear crank is visible from the operator aisle. The bearing
    // and the kerb keep the sweep outside the walkable floor.
    private void Drive(int x, float angle)
    {
        Place(flywheel, new(x, 25, -51), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle), Vector3.One);
        Block(CastIron, new(x, 25, -42), new(3, 3, 16));
        Place(BlockMesh(Copper), new(x, 25, -35), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle), new(14, 2, 2));
        for (int side = -1; side <= 1; side += 2)
            Block(Copper, new(x + 6 * side * MathF.Cos(angle), 25 + 6 * side * MathF.Sin(angle), -33), new(2, 2, 4));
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
            int x = s < 0 ? Left : Right(plan);
            float height = 25 + s * stroke;
            float pin = mid + s * halfSpan * MathF.Cos(angle);
            Drive(x, s * t);
            Block(Copper, new(pin, height + 34.5f, -60), new(1.8f, 69, 1.8f));
            Block(CastIron, new(pin, 94 + s * stroke, -60), new(4, 4, 5));
            // A second yoke links the two street flywheels to the ends of
            // the beam. Its horizontal slot takes the crank's lateral motion.
            Block(Copper, new(x + 3.8f * MathF.Cos(t), height, -57), new(2, 2, 9));
            Block(CastIron, new(x + 3.8f * MathF.Cos(t), height, -62), new(3, 3, 1));
            foreach (float dy in (ReadOnlySpan<float>)[-1.5f, 1.5f])
                Block(Copper, new(x + s * 2.5f, height + dy, -60), new(16, 1, 2));
            Block(CastIron, new(pin, height, -60), new(3, 4, 3));
            Current(-2 + s * 45 + plan.East * .5f, 64, -18, 23, t + s * 1.7f);
        }
        for (int bay = 1; bay < plan.MachineBays - 1; bay++)
        {
            int x = BayX(plan, bay);
            float phase = t + bay * MathF.PI;
            Drive(x, phase);
            Block(Copper, new(x + 10 * MathF.Cos(phase), 25 + 10 * MathF.Sin(phase), -55), new(3, 3, 4));
        }
        if (plan.EngineWing != 0)
        {
            // Both pins travel in parallel, half a turn apart. The shared
            // belt runs above and below the drums across the whole wing.
            float start = BayX(plan, 1), end = Right(plan);
            foreach (float y in (ReadOnlySpan<float>)[9, 41])
                Block(Pitch, new((start + end) / 2, y, -51), new(end - start, 1, 3));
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
            Place(wheel, new(x, 124, -63), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, travel / 12), Vector3.One);
            float bottom = s < 0 ? 92 - travel : platform + 36;
            Block(Copper, new(x + 12 * s, (124 + bottom) / 2, -63), new(1, 124 - bottom, 1));
            Block(CastIron, new(x + 12 * s, bottom, s < 0 ? -54 : -59), new(2, 2, s < 0 ? 19 : 9));
        }
        Block(Copper, new((Left + right) / 2, 136, -63), new(right - Left, 1, 1));
        Block(CastIron, new(Left, 88.5f - travel, -43), new(29, 7, 9));
        Block(Patina, new(Left, 88.5f - travel, -47), new(27, 5, 2));
        Block(Copper, new(Left, 88.5f - travel, -48), new(23, 1, 1));
        Drive(Left, travel / 5.8f);
        Current(-2, 101, -42, 31, t * 3);
    }

    private void Exchange(CottagePlan plan, float t)
    {
        // Two paired distributors and their paper reels. Telegraph pulses
        // travel through the relay bank independently of the rotating shafts.
        for (int s = -1; s <= 1; s += 2)
        {
            int x = s < 0 ? Left : Right(plan);
            for (int side = -1; side <= 1; side += 2)
            {
                int centre = x + side * 8;
                float phase = t * 2 + side * 1.3f + s * .77f;
                Block(CastIron, new(centre, 24, -45), new(2, 2, 20));
                Place(wheel, new(centre, 24, -55), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, phase * side),
                    new Vector3(.57f));
                float stroke = 3 * MathF.Sin(phase);
                Block(Copper, new(centre, 24 + stroke, -59), new(9, 1, 1));
                Block(Copper, new(centre + 3 * MathF.Cos(phase), 24 + stroke, -57), new(1, 1, 5));
                Block(Enamel, new(centre, 17 + stroke * .5f, -59), new(1, 14 + stroke, 1));
                Block(Phosphor, new(centre, 35, -54), new(1 + 3 * MathF.Max(0, MathF.Sin(phase * 3)), 1, 1));
            }
        }
        for (int x = Left; x <= Right(plan); x += 21) Current(x, 55, -17, 21, t * 2 + x * .07f);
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
