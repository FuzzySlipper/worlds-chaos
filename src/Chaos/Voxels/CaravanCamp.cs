using Chaos.Buildings;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // A stop along the road, with a space to turn a long vehicle. The
    // same four models also fit a straight frontage in the block editor.
    internal static CottageComparison? CaravanCourt(CottageRules rules, out CottagePlan? hall)
    {
        hall = null;
        foreach (string id in (string[])["council", "wheelwright", "silkyard", "sailmill"])
            if (!rules.Homes.TryGetValue(id, out var home) || home.Urban != id) return null;
        hall = rules.Plan("council");
        return new(0, 45, [
            new(rules.Plan("silkyard"),169){Z=-38},
            new(rules.Plan("wheelwright"),-168){Z=-75},
            new(rules.Plan("sailmill"),-302){Z=59}
        ])
        { Camp = true };
    }

    private CottageComparison GroundCamp(CottageComparison camp)
    {
        // Set each sill just above its own patch of ground. The crest of
        // the meadow can be well above the wheels on the other side.
        return camp with
        {
            Neighbours = camp.Neighbours.Select(n =>
        {
            int level = GroundLocalY(n.X, n.Z);
            foreach (int x in (int[])[-41, 0, 41 + n.Home.East])
                foreach (int z in (int[])[-42, 0, 38 + n.Home.Rear])
                    level = Math.Max(level, GroundLocalY(x + n.X, z + n.Z));
            return n with { Y = level };
        }).ToArray()
        };
    }

    private void RoundRoomBounds()
    {
        // The regular room's flat spans take the middle of each wall.
        // Short returns close the curved corners inside those spans.
        float rx = 52 + Plan.DeskX, rz = 40 + Plan.DeskZ;
        int x0 = Plan.DeskX - 1, z0 = Plan.DeskZ + 2;
        foreach (int sign in (int[])[-1, 1])
        {
            for (int z = 12; z < rz - 4; z += 4)
            {
                int half = (int)(rx * MathF.Sqrt(1 - (z + 2) * (z + 2) / (rz * rz)));
                int front = sign > 0 ? z0 + z : z0 - z - 4;
                SiteBounds.Add((new(-54, 2, front), new(x0 - half, 40, front + 4)));
                SiteBounds.Add((new(x0 + half, 2, front), new(54 + Plan.East, 40, front + 4)));
            }
            int post = x0 + 21 * sign;
            SiteBounds.Add((new(post - 2, 2, Plan.DeskZ - 3), new(post + 3, 44, Plan.DeskZ + 2)));
        }
    }

    private System.Numerics.Vector3? chimeBeam;

    private void PitchCamp(CubeCanvas c)
    {
        foreach (var n in comparison!.Neighbours)
            SiteBounds.Add((new(n.X - 60, n.Y - 40, n.Z - 61), new(n.X + 58 + n.Home.East, n.Y + 60, n.Z + n.Home.BackWall)));

        // Travel tents in the lee of the taller buildings. The cooking
        // and repair space belongs to the group, leaving each tent small.
        Tent(-129, 90, 42, IndigoCloth, Felt);
        Tent(118, 113, 46, Russet, Fleece);
        Tent(257, 90, 39, Woad, FeltShade);
        Tent(-22, 169, 44, Lake, Felt);
        Tent(347, -18, 48, IndigoCloth, FeltShade);
        Tent(-341, -90, 45, Mulberry, Fleece);
        Tent(-371, -217, 39, IndigoCloth, FeltShade);
        Tent(380, -148, 43, Russet, Felt);
        Tent(375, -296, 35, Mulberry, Felt);
        Tent(-257, 206, 36, Lake, Felt);
        Tent(181, 224, 37, Mulberry, FeltShade);
        Tent(-239, -206, 33, Russet, Felt);

        // A felt room travels intact on the tall wheeled platform.
        Wagon(193, -232, true);
        Wagon(-281, -325, false);
        Shade(-143, -249);
        Shade(355, -436);
        Tether(166, -365, 90);
        Tether(-213, -407, 112);
        Tether(-391, -360, 86);
        Tether(262, -144, 92);
        Tether(-296, -170, 94);
        Tether(30, 245, 182);

        int harp = Ground(-65, -167, 15, 12);
        WindHarp(c.Shift(-65, -167, harp));
        chimeBeam = new(-65, harp + 100, -167);
        Bound(-65, -167, harp, 17, 16, 130);
        int cook = Ground(77, -134, 26, 23);
        CookFire(c.Shift(77, -134, cook));
        Bound(77, -134, cook, 29, 26, 38);
        int yard = Ground(-310, -39, 47, 22);
        Repairs(c.Shift(-310, -39, yard));
        Bound(-310, -39, yard, 48, 24, 29);
        int rack = Ground(322, -105, 36, 13);
        DyeRack(c.Shift(322, -105, rack));
        Bound(322, -105, rack, 42, 10, 48);
        rack = Ground(289, -226, 30, 12);
        DyeRack(c.Shift(289, -226, rack));
        Bound(289, -226, rack, 42, 10, 48);
        Tether(-67, -316, 49);
        Tether(64, -312, 54);

        // Pairs of ruts meander along the track. Scuff only where the
        // wheels and the feet of passers-by repeatedly touch the turf.
        for (int z = -585; z < -62; z++)
        {
            int centre = (int)(14 * MathF.Sin((z + 60) * .018f));
            for (int u = -25; u <= 25; u++)
            {
                int x = u + centre;
                float wear = Hash01(x / 4, 0, z / 6, 333);
                float rut = Math.Abs(Math.Abs(u) - 14);
                if (rut > 2 + wear * 4 && (Math.Abs(u) > 12 || wear < .84f)) continue;
                int y = c.Ground(x, z);
                c.Box(x, y - 2, z, x + 1, y + 1, z + 1, rut < 2 ? Dune : Cord);
            }
        }

        int Ground(int x, int z, int w, int d)
        {
            int h = c.Ground(x, z);
            for (int u = -w; u <= w; u += w)
                for (int v = -d; v <= d; v += d) h = Math.Max(h, c.Ground(x + u, z + v));
            return h;
        }
        void Bound(int x, int z, int y, int width, int depth, int h)
        {
            SiteBounds.Add((new(x - width, y - 42, z - depth), new(x + width + 1, y + h, z + depth + 1)));
            AddExclusionBox((x - width) * VoxelSize, -14, (z - depth) * VoxelSize, (x + width) * VoxelSize, 12, (z + depth) * VoxelSize);
        }
        void Tent(int x, int z, int radius, uint trim, uint cloth)
        {
            int y = Ground(x, z, radius - 6, radius - 6), depth = radius - 4;
            var site = c.Shift(x, z, y);
            int eave = radius - 9, high = eave + radius / 2;
            FeltWall(site, radius, depth, eave, cloth, trim);
            FeltRoof(site, radius + 4, depth + 4, eave, high, 8, cloth, trim);
            RoofEye(site, 8, high - 1);
            site.Box(-11, 2, -depth - 1, 12, 30, -depth + 3, Tar);
            site.Box(-8, 4, -depth - 2, 9, 28, -depth + 1, trim);
            site.Box(-1, 4, -depth - 3, 2, 27, -depth - 1, SplitAsh);
            site.Box(-13, 28, -depth - 6, 14, 31, -depth + 2, Larch);
            if (radius % 2 == 0)
            {
                site.Box(10, high - 12, 3, 14, high + 13, 7, Stove);
                site.Box(9, high + 10, 2, 15, high + 12, 8, Tar);
                HangingRug(site, 0, 27, -depth - 5, 14, 24, Mulberry);
            }
            if (radius >= 43)
            {
                for (int j = 0; j <= 22; j++)
                {
                    int h = 33 - j / 3;
                    site.Box(-21, h - 1, -depth - j, 23, h + 1, -depth - j + 1, j > 19 ? Saffron : trim);
                }
                foreach (int side in (int[])[-1, 1])
                    site.Box(side * 20 - 1, -25, -depth - 22, side * 20 + 2, 30, -depth - 19, Tar);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                Spar(site, new(side * radius, eave, 0), new(side * (radius + 11), 1, -14), 1, Cord);
                site.Box(side * (radius + 11) - 1, -19, -15, side * (radius + 11) + 2, 5, -12, Tar);
            }
            Bound(x, z, y, radius, depth, 36);
        }

        void Wagon(int x, int z, bool covered)
        {
            int y = Ground(x, z, 38, 26);
            var site = c.Shift(x, z, y);
            for (int side = -1; side <= 1; side += 2)
            {
                int a = side * 37;
                site.Box(a - 3, 17, -39, a + 4, 24, 40, Tar);
                foreach (int axle in (int[])[-34, 34])
                {
                    SpokedWheel(site, a, 20, axle, 20);
                    // Wedges keep the parked wheel on the local slope.
                    site.Box(a - 8, c.Ground(x + a, z + axle) - y - 4, axle - 4, a + 9, 1, axle + 5, TimberDark);
                    site.Box(a + 6, -1, axle - 3, a + 10, 4, axle + 4, Larch);
                }
                site.Box(-64, 22, side * 24 - 3, 65, 30, side * 24 + 4, Larch);
                Spar(site, new(-42, 26, side * 24), new(-105, 10, side * 13), 4, Tar);
                Spar(site, new(-105, 10, side * 13), new(-128, 16, side * 13), 4, SplitAsh);
                site.Box(-118, -28, side * 13 - 2, -114, 14, side * 13 + 3, Tar);
            }
            site.Box(-121, 12, -24, -116, 17, 25, Larch);
            site.Box(-120, 13, -25, -117, 15, 26, Buckle);
            site.Box(-64, 29, -31, 65, 33, 32, Tar);
            site.Box(-61, 32, -31, 62, 36, 32, SplitAsh);
            for (int a = -56; a <= 56; a += 14)
                site.Box(a, 29, -32, a + 3, 36, -30, Stove);
            if (covered)
            {
                var ger = c.Shift(x + 9, z, y + 36);
                FeltWall(ger, 41, 31, 33, Felt, Woad, footing: 0);
                FeltRoof(ger, 46, 36, 33, 55, 9, Felt, IndigoCloth);
                RoofEye(ger, 9, 54);
                HangingRug(ger, 0, 25, -34, 22, 24, Mulberry);
            }
            for (int a = -48; a <= 48; a += 24)
            {
                if (covered && a > -36) continue;
                int h = covered ? 15 : 26 + (a + 48) % 19;
                site.Box(a - 10, 36, -28, a + 11, 36 + h, 29, a % 48 == 0 ? FeltShade : Mulberry);
                for (int j = -1; j <= 1; j += 2)
                    site.Box(a + j * 7 - 1, 35, -29, a + j * 7 + 1, 37 + h, 29, Tar);
                site.Box(a - 10, 40, -29, a + 11, 42, -27, Buckle);
            }
            // Put rails across the ends, lashing the long cargo to the
            // running gear. Show the exposed grain on every other plank.
            foreach (int end in (int[])[-1, 1])
            {
                int a = end * 60;
                for (int j = 0; j < 4; j++) site.Box(a - 2, 35 + j * 5, -31, a + 3, 39 + j * 5, 32, j % 2 == 0 ? Larch : SplitAsh);
                foreach (int side in (int[])[-1, 1])
                {
                    int b = side * 26;
                    site.Box(a - 3, 27, b - 2, a + 4, 58, b + 3, Tar);
                    site.Box(a - 4, 51, b - 3, a + 5, 54, b + 4, Cord);
                }
            }
            if (!covered)
            {
                for (int j = -1; j <= 1; j += 2)
                {
                    Spar(site, new(-57, 36, j * 30), new(57, 65, j * 30), 2, Cord);
                    Spar(site, new(57, 36, j * 30), new(-57, 65, j * 30), 2, Cord);
                }
                HangingRug(site, 0, 63, -33, 29, 24, Woad);
            }
            Bound(x, z, y, 63, 37, covered ? 89 : 64);
            Bound(x - 96, z, y, 33, 18, 29);
        }

        void Shade(int x, int z)
        {
            int y = Ground(x, z, 54, 27);
            var site = c.Shift(x, z, y);
            for (int s = -1; s <= 1; s += 2)
                for (int e = -1; e <= 1; e += 2)
                {
                    int a = s * 56, b = e * 28;
                    site.Box(a - 2, -32, b - 2, a + 3, 62, b + 3, Tar);
                    site.Box(a - 2, 55, b - 2, a + 3, 59, b + 3, Russet);
                    site.Box(a - 1, 62, b - 1, a + 2, 66, b + 2, Buckle);
                    Spar(site, new(a, 58, b), new(s * 78, 1, e * 36), 1, Cord);
                    site.Box(s * 78 - 1, -32, e * 36 - 1, s * 78 + 2, 4, e * 36 + 2, Larch);
                    for (int j = 0; j < 3; j++)
                    {
                        int u = s * (45 - j * 15), v = e * 15;
                        site.Box(u - 6, -14, v - 9, u + 7, 18 - j * 4, v + 10, j == 1 ? FeltShade : Larch);
                        site.Box(u - 5, 15 - j * 4, v - 10, u + 6, 17 - j * 4, v + 11, Tar);
                    }
                }
            for (int a = -57; a <= 57; a++)
                for (int b = -29; b <= 29; b++)
                {
                    int h = 43 + a * a / 285 + b * b / 200 - b / 6;
                    uint tone = Math.Abs(a) > 52 || Math.Abs(b) > 26 ? Mulberry : Math.Abs(a) % 22 < 3 ? Saffron : Felt;
                    site.Box(a, h - 1, b, a + 1, h + 1, b + 1, tone);
                }
            site.Box(-57, 36, 22, 58, 39, 25, Larch);
            for (int j = -3; j <= 3; j++)
                HangingRug(site, j * 15, 36, 20, 13, 23 - Math.Abs(j) * 3, j % 3 == 0 ? Mulberry : j % 2 == 0 ? Lake : IndigoCloth);
            Bound(x, z, y, 57, 30, 36);
        }
        void Tether(int x, int z, int span)
        {
            int y = Ground(x, z, span / 2, 4);
            for (int j = -1; j <= 1; j++)
            {
                int a = x + j * span / 2;
                c.Box(a - 2, c.Ground(a, z) - 7, z - 2, a + 3, y + 23, z + 3, Tar);
                c.Box(a - 2, y + 15, z - 2, a + 3, y + 19, z + 3, Cord);
            }
            c.Box(x - span / 2, y + 11, z - 1, x + span / 2, y + 14, z + 2, SplitAsh);
            HangingRug(c, x + 18, y + 14, z - 4, 17, 11, Woad);
            Bound(x, z, y, span / 2, 3, 18);
        }
    }
}
