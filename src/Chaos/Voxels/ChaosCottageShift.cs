using System.Numerics;
using Rusty.Engine;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    private ShiftMotion? shiftMotion;
    private Appearance[] shiftLooks = [];
    private AppearanceFact[] shiftFacts = [];
    private double nextSteam;
    private ulong steamSeed;

    private void PrepareShift()
    {
        if (!Plan.HasMotion && comparison?.Neighbours.Any(n => n.Home.HasMotion) != true) return;
        shiftMotion = new(Plan, comparison, chimeBeam);
        var parts = shiftMotion.Pose(0);
        shiftLooks = new Appearance[parts.Count];
        Dictionary<ShiftMesh, Appearance> drawn = [];
        for (int i = 0; i < parts.Count; i++)
        {
            var piece = parts[i].Mesh;
            if (!drawn.TryGetValue(piece, out var appearance))
            {
                var mesh = Keep(engine.Graphics.CreateCubeMesh(new CubeMeshRequest(
                    new((uint)piece.Width, (uint)piece.Height, (uint)piece.Depth),
                    VoxelSize * piece.PitchCells, default, piece.Cells, palette.Bindings)
                { CornerOcclusion = ChaosCottagePalette.CornerShade, SeeThroughSlots = ChaosCottagePalette.SeeThroughSlots }));
                appearance = Keep(engine.Graphics.CreateMeshAppearance(mesh));
                drawn.Add(piece, appearance);
            }
            shiftLooks[i] = appearance;
        }
    }

    // The same snapshot carries the current hands and door. Part order is
    // fixed over the cycle, so all the workers share their meshes and keep
    // the same appearance IDs across frames and origin changes.
    internal ReadOnlySpan<AppearanceFact> WithShift(ReadOnlySpan<AppearanceFact> facts, double time,
        long originX, long originZ)
    {
        if (shiftMotion is null) return facts;
        var parts = shiftMotion.Pose(time);
        if (shiftFacts.Length < parts.Count + facts.Length)
            shiftFacts = new AppearanceFact[parts.Count + facts.Length];
        var anchor = new Vector3((float)(WorldX - originX), (float)FloorY, (float)(WorldZ - originZ));
        if (shiftMotion.Funnel is { } stack && time >= nextSteam && anchor.LengthSquared() < 320 * 320)
        {
            nextSteam = time + .12;
            var curl = ParticleEffects.Impact(anchor + stack * VoxelSize, Vector3.UnitY, ++steamSeed,
                .72f, new(.19f,.19f,.21f,.42f));
            engine.Presentation.EmitParticles(curl with
            {
                SignalId = "porte.funnel", BurstCount = 3, MaxParticles = 72,
                LifetimeMinSeconds = 1.45f, LifetimeMaxSeconds = 2.7f, Acceleration = new(.75f,.28f,0),
                Motion = curl.Motion with { ConeDegrees = 21, ConeSpeedMin = 1.5f, ConeSpeedMax = 2.2f,
                    Drag = .55f, Wind = .46f, Turbulence = .36f }
            });
        }
        for (int i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            shiftFacts[i] = new(91_000UL + (ulong)i, false, 0, new(anchor + p.Corner * VoxelSize, p.Turn, p.Scale),
                shiftLooks[i], true, RenderLayer.Scene);
        }
        facts.CopyTo(shiftFacts.AsSpan(parts.Count));
        return shiftFacts.AsSpan(0, parts.Count + facts.Length);
    }
}
