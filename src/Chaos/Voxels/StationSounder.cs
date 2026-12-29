using System.Numerics;
using Rusty.Engine;

namespace Chaos.Voxels;

internal sealed partial class ChaosValleyTown
{
    private AudioClip? downStop, upStop;
    private bool attemptedStops;
    private AudioSignalHandle? sounding;
    private double lastContact;
    private bool? wireClosed;
    private static long wireSignals;
    internal int StationClicks { get; private set; }

    private void SilenceWire()
    {
        if (sounding is { } handle) engine.Audio.RetireOneShot(handle);
        sounding = null;
    }

    // The live district has one receiving desk. Sample the same switch as
    // the rendered arm, once per presentation, even on a held game frame.
    // Never replay old traffic when a listener walks in or a stream resumes.
    private void Telegraph(PorteTownBlueprint town, double time, long originX, long originZ)
    {
        if (sounding != null && time - lastContact >= .12) SilenceWire();
        if (lastDistance <= 10)
        {
            for (int i = 0; i < town.Motions.Count; i++)
            {
                var site = town.Motions[i];
                if (site.House?.Plan.RoomLayout != "station" || !site.Supported(StationWire.Support)) continue;
                Vector3 at = town.Origin + site.PositionFromOrigin
                    + Vector3.Transform(StationWire.Pivot * ChaosCottage.VoxelSize, site.Turn);
                if (Vector2.DistanceSquared(viewer, new(at.X, at.Z)) > 100) continue;
                if (!attemptedStops)
                {
                    attemptedStops = true;
                    try
                    {
                        downStop = OpenStop("wire-down.ogg");
                        upStop = OpenStop("wire-up.ogg");
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine($"chaos: station sounder unavailable: {ex.Message}");
                    }
                }
                bool closed = StationWire.Closed(time);
                bool changed = wireClosed.HasValue && wireClosed != closed;
                wireClosed = closed;
                if (!changed || downStop == null || upStop == null) return;
                SilenceWire();
                lastContact = time;
                sounding = engine.Audio.Emit(new AudioEmitRequest(
                    $"station-{Interlocked.Increment(ref wireSignals)}",
                    new AudioSourceDescriptor(closed ? downStop : upStop, AudioBus.Sfx, .63f, 1, false,
                        spatialBlend: 1, maxDistance: 10, AudioRolloff.Linear, 0, AudioEmitterKind.World3d,
                        at - new Vector3(originX, 0, originZ), 0, Vector3.Zero)));
                StationClicks++;
                return;
            }
        }
        wireClosed = null;
        SilenceWire();
    }

    private AudioClip OpenStop(string name)
    {
        using var stream = typeof(ChaosValleyTown).Assembly.GetManifestResourceStream(name)!;
        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        using var content = engine.Content.AdmitReference(new(name, bytes, ReadOnlyMemory<ContentSourceFile>.Empty));
        return Keep(engine.Audio.OpenClipFromContent(new(content)));
    }
}
