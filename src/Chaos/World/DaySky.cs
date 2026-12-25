using System.Numerics;
using Rusty.Engine;

namespace Chaos.World;

/// <summary>
/// The sky by day over a scene out of doors: blue, with clouds that drift, a sun that throws shadows, and air that lies pale before
/// whatever is far off. Any scene gets it by giving one to its <see cref="BoxWorld"/>, which then has no lights of its own. It goes
/// with the scene, and the next one finds the view as it was.
/// </summary>
internal sealed class DaySky : IDisposable
{
    private const ulong SunId = 1;

    /// <summary>How far the sun's shadows are drawn, in metres.</summary>
    private const float ShadowsTo = 140;

    /// <summary>Where the sun stands: as high as in the late morning, so that hills have a lit side and a dark one.</summary>
    private static readonly Vector3 TowardSun = Vector3.Normalize(new Vector3(.62f, .56f, .48f));

    private static readonly Color Air = Color.FromSrgb(.62f, .76f, .90f), Haze = Color.FromSrgb(.98f, .93f, .82f);

    private readonly IEngineContext engine;
    private readonly Light sun;

    /// <param name="sees">At this distance, in metres, hardly anything can be told from the sky.</param>
    internal DaySky(IEngineContext engine, float sees = 9000)
    {
        this.engine = engine;
        ICameraViewService view = engine.CameraView;
        view.SetBackgroundColor(new(Air));
        view.SetSkyLight(new(Intensity: .75f));
        view.SetClouds(new(Coverage: .42f, Drift: new Vector2(7, 3), Altitude: 1100, Scale: 620, Color: Vector3.One));
        // Two parts in a hundred are left at the end of it.
        view.SetFog(new(FogMode.ExponentialSquared, Air, 0, 0, 2 / sees));
        view.SetAtmosphere(new(FogBaseHeight: 0, FogFalloffHeight: 0, HazeColor: Haze, HazeExponent: 10, SunRadiusDegrees: 1.3f, SunHalo: .3f));
        view.SetToneMapping(new(ToneMappingOperator.Neutral, 1));
        sun = engine.Graphics.CreateLight(new LightRequest(SunId, false, 0, new LightDescriptor(LightKind.Directional, new Vector3(1, .95f, .86f), 2.6f, true,
            Vector3.Zero, -TowardSun, true, ShadowsTo, 0, 0, 0, LightShadowIntent.Requested, 2048, 0, true)));
    }

    public void Dispose()
    {
        sun.Dispose();
        ICameraViewService view = engine.CameraView;
        view.ClearSkyBackground(default);
        view.SetSkyLight(default);
        // None at all, though even they have a size.
        view.SetClouds(new(Coverage: 0, Vector2.Zero, Altitude: 1, Scale: 1, Vector3.One));
        view.SetFog(new(FogMode.Off, default, 0, 0, 0));
        view.SetAtmosphere(default);
        view.SetToneMapping(new(ToneMappingOperator.None, 1));
    }
}
