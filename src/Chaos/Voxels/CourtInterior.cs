using Chaos.Buildings;
using static Chaos.Voxels.ChaosCottageSlot;
using Room = Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // The roof and the ground floor are one volume. The gallery looks
    // into the library, the tower into a recessed vault and the pavilion
    // through two arches to the flame and the lamp collections.
    private sealed class CourtInterior(CubeCanvas c, ShopPartition wall, int roof)
    {
        private readonly int right = 49 + c.Plan.East;
        private readonly int back = 37 + c.Plan.Rear;
        private readonly uint glaze = c.Plan.RoomLayout switch
        {
            "astrolabe" => Cobalt, "ember" => Garnet, _ => Peacock
        };

        private void Bound(int x, int z, int u, int v, int top) =>
            c.RoomBounds.Add((new(x, 2, z), new(u, top, v)));

        internal void Furnish()
        {
            c.Box(-51, 0, -37, right + 1, 2, back + 1, Room.Paving);
            c.Box(-51, roof - 4, -37, right + 1, roof - 2, back + 1, Night);
            // A marble border turns at each corner. Keep the field plain
            // under the carpets and the small groups of turned brass.
            foreach (int inset in (int[])[3, 6])
                c.HollowBox(-50 + inset, 1, -36 + inset, right - inset, 2, back - inset, 1, glaze);
            Lining(new(c, -50, true, 1), -36, back);
            Lining(new(c, right, true, -1), -36, back);
            Lining(new(c, back, false, -1), -50, right + 1);
            Lining(new(c, -37, false, 1), -50, -11);
            Lining(new(c, -37, false, 1), 8, right + 1);
            c.Box(-11, 35, -37, 8, roof - 3, -35, Night);
            foreach (int x in (int[])[-24, c.Plan.EastWindow]) GardenWindow(x);
            // Project the entrance mosaic into the room and give the leaf
            // a recessed surround. No trim intrudes on its inward swing.
            foreach (int x in (int[])[-14, 8])
            {
                c.Box(x, 2, -36, x + 3, 36, -34, glaze);
                c.Box(x + 1, 5, -34, x + 2, 35, -33, Gilt);
            }
            c.Box(-14, 35, -36, 11, 44, -35, Room.Frame);
            for (int x = -14; x < 11; x++)
            for (int y = 35; y <= 43; y++)
                c.Set(x, y, -35, StarTile((x + 14) % 8 - 4, y - 39, 3, glaze));
            c.Box(-14, 35, -34, 11, 36, -33, Gilt);

            int lo = wall.Spine ? -36 : -50, hi = wall.Spine ? back : right;
            Panel(lo, 2, 0, hi, roof - 3, wall.Thickness, Room.Lime);
            int centre = (wall.Start + wall.End) / 2;
            Arch(centre, wall.End - 1 - centre, 2, 27, Math.Min(roof - 12, 48) - 27);
            Pier(wall.End, hi);
            if (c.Plan.RoomLayout == "ember")
            {
                Arch(-14, 18, 2, 27, 20);
                Pier(lo, -32);
                Pier(5, wall.Start);
            }
            else Pier(lo, wall.Start);

            switch (c.Plan.RoomLayout)
            {
                case "lodge": Listening(); break;
                case "astrolabe": Meridian(); break;
                case "ember": Pavilion(); break;
            }
        }

        private void Lining(QuayFace face, int start, int end)
        {
            face.Box(start, 2, 0, end, roof - 3, 1, Room.Lime);
            face.Box(start, 2, 0, end, 5, 2, Night);
            face.Box(start, 5, 0, end, 13, 2, glaze);
            face.Box(start, 13, 0, end, 14, 2, Gilt);
            face.Box(start, roof - 17, 0, end, roof - 4, 2, glaze);
            face.Box(start, roof - 18, 0, end, roof - 17, 3, Gilt);
            face.Box(start, roof - 7, 0, end, roof - 4, 4, Night);
            for (int u = start; u < end; u++)
            {
                int j = (u - start) % 14 - 7;
                for (int y = 5; y < 13; y++)
                {
                    int d = Math.Abs(j) + Math.Abs(y - 9);
                    if (d is 2 or 6) face.Box(u, y, 1, u + 1, y + 1, 2, d == 2 ? Gilt : Turquoise);
                }
                for (int y = -4; y <= 4; y++)
                    face.Box(u, roof - 12 + y, 1, u + 1, roof - 11 + y, 2, StarTile(j, y, 4, glaze));
            }
        }

        private void GardenWindow(int x)
        {
            // A clear lower lattice, with the coloured fan carried into
            // the deep reveal. The patterned glass ends above eye level.
            c.Box(x - 12, 12, back - 3, x + 13, 15, back + 2, Alabaster);
            for (int i = -12; i <= 12; i++)
            {
                int a = Math.Abs(i), top = 29 + Pointed(i, 10, 10);
                int u = x + i;
                c.Box(u, 15, back - 2, u + 1, top + 2, back + 1, glaze);
                c.Box(u, top, back - 3, u + 1, top + 1, back, Gilt);
                if (a > 9) continue;
                c.Box(u, 15, back - 2, u + 1, 30, back + 6, 0);
                for (int y = 15; y < 30; y++)
                {
                    bool bar = i % 5 == 0 || y is 17 or 27;
                    c.Set(u, y, back + 3, bar ? Night : ClearGlass);
                }
                for (int y = 30; y < top; y++)
                    c.Set(u, y, back - 2, StarTile(i, y - 33, 5, glaze));
            }
        }

        private void Panel(int start, int y, int d, int end, int top, int depth, uint slot)
        {
            if (wall.Spine) c.Box(wall.At + d, y, start, wall.At + depth, top, end, slot);
            else c.Box(start, y, wall.At + d, end, top, wall.At + depth, slot);
        }

        private void Pier(int a, int b)
        {
            if (wall.Spine) Bound(wall.At - 1, a, wall.Back + 1, b, 42);
            else Bound(a, wall.At - 1, b, wall.Back + 1, 42);
            Panel(a, 2, -1, b, 6, wall.Thickness + 1, Night);
            Panel(a, 6, -1, b, 12, wall.Thickness + 1, glaze);
            Panel(a, 12, -1, b, 13, wall.Thickness + 1, Gilt);
            // A single inset jewel midway up each broad return.
            foreach (int u in (int[])[a + 2, b - 3])
            for (int y = -4; y <= 4; y++)
            {
                int width = (4 - Math.Abs(y)) / 2;
                Panel(u - width, 19 + y, -1, u + width + 1, 20 + y, wall.Thickness + 1,
                    Math.Abs(y) <= 1 ? Turquoise : glaze);
            }
            if (b - a < 24) return;
            int mid = (a + b) / 2;
            // A perforated stone screen occupies the lesser arch.
            Arch(mid, 7, 15, 26, 8);
            for (int x = -7; x <= 7; x++)
            for (int y = 15; y < 26 + Pointed(x, 7, 8); y++)
            {
                // A staggered return behind each diagonal keeps every
                // strip supported without thickening the gold face.
                if ((x + y) % 6 == 0 || (y - x) % 6 == 0 || y == 15)
                    Panel(mid + x, y, 1, mid + x + 1, y + 1, 3, Gilt);
                else if ((x + y) % 6 == 1 || (y - x) % 6 == 1)
                    Panel(mid + x, y, 2, mid + x + 1, y + 1, 3, Night);
            }
        }

        private void Arch(int mid, int radius, int sill, int spring, int rise)
        {
            int depth = wall.Thickness;
            for (int u = -radius - 5; u <= radius + 5; u++)
            {
                int x = mid + u, a = Math.Abs(u);
                int crown = spring + Pointed(u, radius, rise);
                int rim = spring + Pointed(u, radius + 5, rise + 6);
                Panel(x, sill, -1, x + 1, rim + 1, depth + 1, glaze);
                if (a <= radius)
                {
                    Panel(x, sill, -2, x + 1, crown, depth + 2, 0);
                    // Gold tracing at either arris, deep blue down the soffit.
                    Panel(x, crown, -1, x + 1, crown + 1, depth + 1, Gilt);
                    Panel(x, crown, 0, x + 1, crown + 1, depth, Lapis);
                }
                else
                {
                    int edge = a - radius;
                    Panel(x, sill, -1, x + 1, crown, depth + 1, edge switch
                    {
                        1 => Gilt, 3 => Turquoise, 5 => Alabaster, _ => glaze
                    });
                    Panel(x, spring - 3, -2, x + 1, spring, depth + 2, Peacock);
                    Panel(x, spring - 2, -2, x + 1, spring - 1, depth + 2, Gilt);
                }
                for (int y = crown + 1; y < rim; y++)
                {
                    int d = Math.Abs(y - (crown + rim) / 2);
                    uint tile = (a + d) % 6 == 0 ? Pearl : (a - d) % 6 == 0 ? Turquoise : glaze;
                    Panel(x, y, -1, x + 1, y + 1, depth + 1, tile);
                }
                Panel(x, rim, -1, x + 1, rim + 1, depth + 1, Gilt);
            }
        }

        // Thin bands of colour step up into a dark vault. The small stars
        // are set into the shell, so breaking the vault removes them too.
        private void Vault(int cx, int cz, int r)
        {
            // The outer stepping carries the drum out into the ceiling.
            var drum = c.Shift(cx, cz);
            int spring = Math.Max(37, roof - 21);
            RoundCourse(drum, spring + 1, spring + 2, r + 1, 3, Gilt);
            RoundCourse(drum, spring + 2, spring + 6, r + 1, 3, glaze);
            RoundCourse(drum, spring + 5, spring + 6, r + 2, 2, Turquoise);
            for (int y = spring + 6; y < roof - 4; y++)
            {
                int outer = r + 2 + Math.Min(3, (y - spring - 6) / 2);
                RoundCourse(drum, y, y + 1, outer, 6, y == roof - 6 ? Gilt : Cobalt);
            }
            for (int x = -r; x <= r; x++)
            for (int z = -r; z <= r; z++)
            {
                double d = Math.Sqrt(x * x + z * z);
                if (d > r) continue;
                double theta = Math.Atan2(x, z);
                int sector = (int)Math.Round(theta * 12 / Math.PI);
                int y = roof - 5 - (int)Math.Round((roof - 5 - spring) * Math.Pow(d / r, 2));
                int ring = (int)d;
                bool rib = Math.Abs(theta - sector * Math.PI / 12) * d < .52;
                uint tile = ring == r - 2 || ring == r / 2 ? Gilt :
                    rib ? Lapis : (x * 37 + z * 53 + x * z * 3) % 67 == 1 ? Starlight : Night;
                if (d < 8) tile = StarTile(x, z, 6, glaze);
                c.Box(cx + x, y, cz + z, cx + x + 1, roof - 3, cz + z + 1, tile);
                if (d > r - 1) c.Box(cx + x, y - 2, cz + z, cx + x + 1, y, cz + z + 1, Turquoise);
            }
        }

        private void Table(int x, int z, int u, int v, int height)
        {
            Bound(x, z, u, v, height);
            foreach (int a in (int[])[x + 1, u - 3])
            foreach (int b in (int[])[z + 1, v - 3])
            {
                c.Box(a, 2, b, a + 2, height, b + 2, Room.Frame);
                c.Box(a, 3, b, a + 2, 5, b + 2, Gilt);
            }
            c.Box(x + 1, height - 4, z + 1, u - 1, height, v - 1, Room.Walnut);
            c.Box(x, height - 2, z, u, height - 1, v, Gilt);
            c.Box(x, height - 1, z, u, height, v, Room.Oak);
        }

        private void Couch(int x, int z, int u, int v)
        {
            Bound(x, z, u, v, 10);
            c.Box(x, 2, z, u, 8, v, Room.Frame);
            c.Box(x, 7, z, u, 8, v, Gilt);
            c.Box(x, 8, z, u, 10, v, Room.Madder);
            for (int i = x + 2; i + 8 < u; i += 12)
                c.Box(i, 10, z + 2, i + 8, 12, v - 1, i % 8 < 4 ? Room.Indigo : Room.Ochre);
        }

        private void Shelves(int x, int direction, int start, int count)
        {
            int end = start + count * 18 + 2;
            QuayFace face = new(c, x, true, direction);
            Bound(Math.Min(x, x + direction * 9), start, Math.Max(x, x + direction * 9) + 1, end, 38);
            face.Box(start, 2, 0, end, 36, 2, Room.Frame);
            for (int i = 0; i <= count; i++)
            {
                int z = start + i * 18;
                face.Box(z, 2, 1, z + 2, 37, 10, Room.Walnut);
                face.Box(z, 4, 9, z + 2, 34, 10, Room.Frame);
                face.Box(z, 30, 9, z + 2, 32, 10, Gilt);
                if (i == count) break;
                for (int level = 0; level < 4; level++)
                {
                    int y = 4 + 8 * level;
                    face.Box(z, y, 1, z + 18, y + 1, 9, Room.Walnut);
                    face.Box(z, y + 1, 8, z + 18, y + 2, 9, Room.Edge);
                    for (int j = 0; j < 6; j++)
                    {
                        int mark = j + 3 * level + i * 7;
                        if (mark % 11 == 0) continue;
                        int a = z + 3 + j * 2;
                        uint cover = (mark % 5) switch
                        {
                            0 => Room.Indigo, 1 => Peacock, 2 => Garnet, 3 => Room.Ochre, _ => Room.Walnut
                        };
                        face.Box(a, y + 1, 2, a + 2, y + 6 + mark % 3, 8, cover);
                        face.Box(a, y + 4, 7, a + 2, y + 5, 8, mark % 3 == 0 ? Gilt : Room.Frame);
                    }
                }
            }
            face.Box(start, 36, 0, end, 38, 11, Room.Frame);
            face.Box(start, 37, 10, end, 38, 11, Gilt);
        }

        // Use the same pointed silhouette for painted alcoves and the
        // deep wall openings. Let the illuminated sheet set their scale.
        private void Alcove(QuayFace wallFace, int centre, int half)
        {
            for (int i = -half; i <= half; i++)
            {
                int x = centre + i, y = 29 + Pointed(i, half, 9);
                wallFace.Box(x, 14, 1, x + 1, y + 1, 3, glaze);
                if (Math.Abs(i) < half - 1)
                    wallFace.Box(x, 16, 2, x + 1, y - 2, 3, Night);
                wallFace.Box(x, y, 2, x + 1, y + 1, 4, Gilt);
            }
            wallFace.Box(centre - half, 14, 1, centre + half + 1, 15, 5, Gilt);
        }

        private void Mosaic(int cx, int z, int radius)
        {
            for (int i = -radius; i <= radius; i++)
            for (int j = -radius; j <= radius; j++)
            {
                float d = MathF.Sqrt(i * i + j * j);
                if (d > radius) continue;
                float petals = MathF.Cos(MathF.Atan2(i, j) * 12);
                uint slot = d >= radius - 1 ? Gilt : d >= radius - 2 ? Night :
                    d < radius - 5 + 2 * petals ? glaze : petals > .7f ? Gilt : Turquoise;
                c.Set(cx + i, 1, z + j, slot);
            }
        }

        private void Lamp(int x, int z, int y)
        {
            var lamp = c.Shift(x, z);
            lamp.Box(0, y + 5, 0, 1, roof - 3, 1, Gilt);
            for (int j = -5; j <= 5; j++)
            {
                int r = 4 - Math.Abs(j) * 2 / 3;
                uint slot = j switch { -3 or 3 => Gilt, -2 or 2 => HoneyGlass, -1 or 0 or 1 => Starlight, _ => glaze };
                for (int a = -r; a <= r; a++)
                for (int b = -r; b <= r; b++)
                    if (Math.Abs(a) + Math.Abs(b) <= r)
                        lamp.Set(a, y + j, b, a * b == 0 && Math.Abs(j) <= 3 ? Gilt : slot);
            }
        }

        private void Listening()
        {
            Vault(44, 0, 21);
            Lamp(-21, 7, 39);
            Lamp(33, -28, 39);
            var salon = new QuayFace(c, -50, true, 1);
            foreach (int z in (int[])[-19, 1, 21]) Alcove(salon, z, 9);
            Couch(-47, -30, -37, 31);
            for (int z = -27; z <= 22; z += 12)
                c.Box(-46, 10, z, -40, 13, z + 8, z % 8 == -3 ? Room.Indigo : Room.Ochre);
            Couch(-36, 31, 9, 41);
            Table(-31, 0, -16, 14, 9);
            Table(22, -34, 55, -22, 14);
            Shelves(right - 1, -1, -34, 4);
            // The carved rest is solid. Its two leaves and the loose sheet
            // turn on a shared spine at the finer instrument pitch.
            Table(36, -12, 51, 13, 13);
            for (int z = -10; z <= 10; z++)
            {
                int y = 14 + Math.Abs(z) / 3;
                c.Box(37, 13, z, 50, y, z + 1, Room.Frame);
                c.Box(37, y, z, 50, y + 1, z + 1, Garnet);
                c.Set(37, y, z, z % 3 == 0 ? Gilt : Garnet);
            }
        }

        private void Meridian()
        {
            Table(-46, -34, -15, -19, 15);
            Couch(25, -34, 54, -23);
            Shelves(-49, 1, 8, 2);
            Shelves(right - 1, -1, 8, 2);
            Vault(3, 28, 22);
            Lamp(-26, -25, 39);
            Lamp(39, -27, 42);
            Mosaic(3, 29, 18);
            Alcove(new(c, -37, false, 1), -31, 14);
            Alcove(new(c, back, false, -1), 1, 10);
            Bound(-9, 17, 16, 42, 16);
            var axis = c.Shift(3, 29);
            RoundCourse(axis, 2, 5, 12, 13, Night);
            RoundCourse(axis, 5, 6, 11, 12, Gilt);
            RoundCourse(axis, 6, 12, 9, 10, Lapis);
            RoundCourse(axis, 12, 14, 11, 12, Gilt);
            RoundCourse(axis, 14, 16, 12, 13, Cobalt);
            for (int i = 0; i < 32; i++)
            {
                float a = i * MathF.Tau / 32;
                axis.Set((int)MathF.Round(10 * MathF.Sin(a)), 16, (int)MathF.Round(10 * MathF.Cos(a)), Gilt);
            }
        }

        private void Pavilion()
        {
            Table(30, -33, 60, -16, 14);
            Couch(-48, -31, -38, -2);
            Vault(-13, 30, 19);
            Lamp(26, -24, 41);
            // Four slender supports leave both approaches to the bowl clear.
            foreach (int x in (int[])[-30, 4])
            foreach (int z in (int[])[13, 47])
            {
                Bound(x - 3, z - 3, x + 4, z + 4, 46);
                var post = c.Shift(x, z);
                RoundCourse(post, 2, 5, 3, 4, Night);
                RoundCourse(post, 5, 7, 3, 4, Gilt);
                RoundCourse(post, 7, 33, 2, 3, Garnet);
                RoundCourse(post, 33, 35, 3, 4, Gilt);
                RoundCourse(post, 35, 38, 3, 4, Lapis);
                RoundCourse(post, 38, 40, 4, 5, Turquoise);
                RoundCourse(post, 40, 45, 5, 6, Cobalt);
                RoundCourse(post, 45, roof - 3, 4, 5, Cobalt);
            }
            Alcove(new(c, -37, false, 1), 46, 13);
            Mosaic(-13, 30, 18);
            var wallFace = new QuayFace(c, right, true, -1);
            foreach (int z in (int[])[20, 31, 42]) Alcove(wallFace, z, 5);
            Bound(-26, 17, 1, 44, 17);
            var hearth = c.Shift(-13, 30);
            RoundCourse(hearth, 2, 5, 13, 14, Garnet);
            RoundCourse(hearth, 5, 6, 11, 12, Gilt);
            RoundCourse(hearth, 6, 11, 7, 8, Alabaster);
            RoundCourse(hearth, 11, 13, 9, 10, Gilt);
            for (int y = 0; y < 5; y++) RoundCourse(hearth, 13 + y, 14 + y, 8 + y, 2, y == 3 ? Garnet : Gilt);
            RoundCourse(hearth, 13, 14, 7, 8, Starlight);
            Table(51, 15, 62, 46, 13);
            for (int z = 20; z <= 42; z += 11)
            {
                var lamp = c.Shift(56, z);
                RoundCourse(lamp, 13, 14, 4, 5, Night);
                RoundCourse(lamp, 14, 15, 3, 4, Gilt);
            }
        }
    }
}
