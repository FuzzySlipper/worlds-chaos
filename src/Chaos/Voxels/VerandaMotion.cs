using Chaos.Buildings;
using System.Numerics;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class ShiftMotion
{
    private static class StrandPieces
    {
        internal static readonly ShiftMesh Fan = MakeFan();
        internal static readonly ShiftMesh Pendulum = MakePendulum();

        // Two cords, a light spar, folded cloth and a weighted bottom hem.
        private static ShiftMesh MakeFan()
        {
            var m = new ShiftMesh(100, 30, 6, 50, 30, 3, .5f);
            foreach (int x in (int[])[-38, 37]) m.Fill(x, -10, 0, 1, 10, 1, Teak);
            m.Fill(-50, -12, -1, 100, 3, 3, TimberDark);
            for (int x = -47; x < 47; x++)
            {
                int z = Math.Abs(x % 8) is 2 or 3 or 4 ? 0 : -1;
                m.Fill(x, -27, z, 1, 16, 2, x % 8 == 0 ? Sand : Ivory);
                m.Fill(x, -26, z, 1, 3, 2, DeepGreen);
                m.Fill(x, -22, z, 1, 1, 2, ChaosRoomSlot.Brass);
                m.Fill(x, -29, z, 1, 2, 2, Sand);
                if ((x & 1) == 0) m.Dot(x, -30, z, Teak);
            }
            return m;
        }

        private static ShiftMesh MakePendulum()
        {
            var m = new ShiftMesh(6, 64, 20, 3, 64, 10, .25f);
            m.Fill(-1, -51, -1, 2, 51, 2, ChaosRoomSlot.Brass);
            m.Oval(0, -52, 0, 2, 9, 9, ChaosRoomSlot.Ochre);
            m.Oval(-1, -52, 0, 1, 7, 7, ChaosRoomSlot.Brass);
            m.Oval(-2, -52, 0, 1, 3, 3, Ivory);
            return m;
        }
    }

    private void VerandaFitting(CottagePlan home, double seconds)
    {
        int first = parts.Count;
        if (home.RoomLayout == "gallery")
        {
            float angle = .18f * MathF.Sin((float)(seconds % 2 * Math.PI));
            Place(StrandPieces.Pendulum, new(13 + home.East, 25, 12.5f),
                Quaternion.CreateFromAxisAngle(Vector3.UnitX, angle), Vector3.One);
            SupportedFrom(first, new(15 + home.East, 25, 12));
        }
        else if (home.RoomLayout == "portico")
        {
            float angle = .36f * MathF.Sin((float)(seconds % 3 * Math.Tau / 3));
            Place(StrandPieces.Fan, new(-3, 41, 32),
                Quaternion.CreateFromAxisAngle(Vector3.UnitX, angle), Vector3.One);
            SupportedFrom(first, new(-3, 41, 32));
        }
    }
}
