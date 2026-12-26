using System.Numerics;
using Rusty.Engine;

namespace Chaos.Voxels;

/// <summary>Atmospheric lighting, volumetric cloud/fog, wind, ocean, and precipitation presets.</summary>
internal enum ChaosWeatherPreset
{
    /// <summary>Warm golden-hour sun, dramatic crepuscular god-rays, volumetric cumulus clouds, and lively breeze.</summary>
    Golden,

    /// <summary>Bright clear alpine noon with high crisp sun, vivid blue sky, and gentle wind.</summary>
    Noon,

    /// <summary>Atmospheric sunlit morning woodland with thick volumetric sunbeam mist through the trees.</summary>
    Misty,

    /// <summary>Brooding dark cumulus squall, howling gale bending trees/grass, heavy rain streaks, wet reflections, and rough sea.</summary>
    Storm,
}

/// <summary>
/// Full-power Rusty Engine atmosphere &amp; rendering controller ("cranked to 11"):
/// - Hardware ray-traced shadows, direct light, and reflections (gracefully falls back where unsupported)
/// - High-quality volumetric 3D cumulus clouds and volumetric sunbeam fog
/// - Multi-bounce indirect light probe volume following the viewer in 16 m strides
/// - Real rolling 3D ocean waves (<c>engine.Ocean</c>) synced to Ring 0's <c>WorldOrigin</c>
/// - Dynamic wind driving hybrid tree leaf flutter and dagger-flora meadow waves
/// - Blended sky dome (<c>noon.png</c> / <c>sunset.png</c>), auto-exposure, bloom, precipitation, wetness, and filmic post-FX.
/// </summary>
internal sealed class ChaosAtmosphere : IDisposable
{
    private const ulong SunLightId = 5001;
    private const ulong FillLightId = 5002;
    private const float IndirectStride = 16f;
    private static readonly Vector3 IndirectHalfExtents = new(20f, 10f, 20f);

    private readonly IEngineContext engine;
    private readonly SpatialSession session;
    private readonly double seaLevel;
    private readonly List<IDisposable> owned = [];
    private readonly RendererSettingsRequest previousRendererSettings;

    private readonly RenderResource? noonSky;
    private readonly RenderResource? sunsetSky;
    private readonly RenderResource? postShader;
    private readonly Light sun;
    private readonly Light fill;
    private readonly Ocean? ocean;

    private ChaosWeatherPreset preset = ChaosWeatherPreset.Golden;
    private bool maxGraphics = true;
    private bool postEnabled = true;
    private bool fieldStudy;
    private bool probesEnabled;
    private (long X, long Y, long Z) lastIndirectCell = (long.MinValue, 0, 0);
    private bool disposed;

    internal ChaosAtmosphere(IEngineContext engine, SpatialSession session, ulong seed, double seaLevel)
    {
        this.engine = engine;
        this.session = session;
        this.seaLevel = seaLevel;

        previousRendererSettings = engine.RendererSettings.Read().Requested;

        noonSky = TryOpenSky(engine, "textures/sky/noon.png");
        sunsetSky = TryOpenSky(engine, "textures/sky/sunset.png");
        postShader = TryOpenShader(engine, "shaders/atmosphere-grade.wgsl");

        sun = Keep(engine.Graphics.CreateLight(BuildSun(preset)));
        fill = Keep(engine.Graphics.CreateLight(BuildFill(preset)));

        // Create real 3D rolling ocean anchored at SeaLevel in Ring 0's session so it rebases automatically!
        ocean = TryCreateOcean(engine, session, seed, seaLevel);

        ApplyRendererQuality(max: true);
        ApplyPreset(ChaosWeatherPreset.Golden);
        ApplyPostProcess(enabled: true);
    }

    internal ChaosWeatherPreset Preset => preset;
    internal bool MaxGraphics => maxGraphics;
    internal bool PostEnabled => postEnabled;
    internal bool ProbesEnabled => probesEnabled;
    internal bool HasOcean => ocean is not null;

    internal void SetPreset(ChaosWeatherPreset next)
    {
        if (disposed) return;
        preset = next;
        ApplyPreset(next);
    }

    internal void SetMaxGraphics(bool enabled)
    {
        if (disposed || maxGraphics == enabled) return;
        maxGraphics = enabled;
        ApplyRendererQuality(enabled);
        ApplyPreset(preset);
        lastIndirectCell = (long.MinValue, 0, 0);
    }

    internal void SetPostEnabled(bool enabled)
    {
        if (disposed || postEnabled == enabled) return;
        postEnabled = enabled;
        ApplyPostProcess(enabled);
    }

    internal void SetProbesEnabled(bool enabled)
    {
        if (disposed || probesEnabled == enabled) return;
        probesEnabled = enabled;
        lastIndirectCell = (long.MinValue, 0, 0);
        if (!enabled) engine.CameraView.SetIndirectLight(default);
    }

    /// <summary>Updates the optional baked indirect light probe volume around the viewer when explicitly enabled via <c>chaos.probes</c>.</summary>
    internal void FollowViewer(Vector3 localViewer, long originX, long originZ, bool forceRebake = false)
    {
        if (disposed) return;
        if (!maxGraphics || !probesEnabled)
        {
            if (lastIndirectCell.X != long.MinValue)
            {
                lastIndirectCell = (long.MinValue, 0, 0);
                engine.CameraView.SetIndirectLight(default);
            }
            return;
        }

        double wx = localViewer.X + originX;
        double wy = localViewer.Y;
        double wz = localViewer.Z + originZ;
        (long cx, long cy, long cz) = (
            (long)Math.Floor(wx / IndirectStride),
            (long)Math.Floor(wy / IndirectStride),
            (long)Math.Floor(wz / IndirectStride));

        if (!forceRebake && (cx, cy, cz) == lastIndirectCell) return;
        lastIndirectCell = (cx, cy, cz);

        Vector3 localCenter = new(
            (float)((cx + 0.5) * IndirectStride - originX),
            (float)((cy + 0.5) * IndirectStride + 4.0),
            (float)((cz + 0.5) * IndirectStride - originZ));

        engine.CameraView.SetIndirectLight(new IndirectLightRequest(
            localCenter,
            IndirectHalfExtents,
            3.0f,
            2,
            IndirectAmbient.Floor,
            session));
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        engine.CameraView.SetImageEffect(default);
        engine.CameraView.SetIndirectLight(default);
        engine.CameraView.SetVolumetricFog(new VolumetricFogRequest(0f, new Vector3(0.9f), 0.3f, 0f, 50f, 200f, 1f));
        engine.CameraView.SetPrecipitation(default);
        engine.CameraView.SetWetness(default);
        engine.CameraView.SetWind(default);
        engine.CameraView.SetAutoExposure(new AutoExposureRequest(false, 1.0f, 0.9f, 2.0f, 0.18f));
        engine.CameraView.SetBloom(default);
        engine.CameraView.SetFog(new FogRequest(FogMode.Off, default, 0, 0, 0));
        engine.CameraView.SetClouds(new CloudsRequest(0, default, 1000, 500, Vector3.One));
        engine.CameraView.SetAtmosphere(default);
        engine.CameraView.SetSkyLight(default);
        engine.CameraView.ClearSkyBackground(default);
        engine.CameraView.SetToneMapping(new ToneMappingRequest(ToneMappingOperator.None, 1));
        engine.RendererSettings.Set(previousRendererSettings);
        for (int i = owned.Count - 1; i >= 0; i--) owned[i].Dispose();
    }

    private void ApplyRendererQuality(bool max)
    {
        if (max)
        {
            engine.RendererSettings.Set(previousRendererSettings with
            {
                Shadows = true,
                BackdropShadows = true,
                SteadySunShadows = true,
                RayTracedShadows = true,
                RayTracedDirectLight = true,
                RayTracedReflections = true,
                VolumetricClouds = VolumetricCloudsQuality.High,
                VolumetricFog = VolumetricFogQuality.High,
                ScreenReflections = ScreenReflectionsQuality.High,
                AmbientOcclusion = AmbientOcclusionMode.ScreenSpace,
                AmbientOcclusionStrength = 1.0f,
                AmbientOcclusionRadius = 0.65f,
                Antialiasing = Antialiasing.Temporal,
                SpecularAntialiasing = true,
                ClusteredLighting = true,
                OcclusionCulling = true,
                SurfaceRelief = true,
                SmallestCube = 2,
            });
        }
        else
        {
            engine.RendererSettings.Set(previousRendererSettings with
            {
                Shadows = true,
                BackdropShadows = true,
                SteadySunShadows = true,
                RayTracedShadows = false,
                RayTracedDirectLight = false,
                RayTracedReflections = false,
                VolumetricClouds = VolumetricCloudsQuality.Off,
                VolumetricFog = VolumetricFogQuality.Off,
                ScreenReflections = ScreenReflectionsQuality.Low,
                AmbientOcclusion = AmbientOcclusionMode.ScreenSpace,
                AmbientOcclusionStrength = 0.85f,
                AmbientOcclusionRadius = 0.50f,
                Antialiasing = Antialiasing.Temporal,
                SpecularAntialiasing = true,
                ClusteredLighting = true,
                OcclusionCulling = true,
                SurfaceRelief = true,
                SmallestCube = 2,
            });
        }
    }

    private void ApplyPreset(ChaosWeatherPreset p)
    {
        engine.Graphics.UpdateLight(new LightUpdateRequest(sun, BuildSun(p)));
        engine.Graphics.UpdateLight(new LightUpdateRequest(fill, BuildFill(p)));

        (float dayBlend, float storm, Vector2 windDir, float windStrength, float windGust,
            Color fogCol, float fogDensity, Color hazeCol, float sunRadiance,
            float volDensity, float volAniso, float volHeight, float volReach,
            float cloudCover, float cloudThick, Vector3 cloudCol,
            uint rainDrops, float wetness, float exposure, float bloomInt, float skyLightInt, OceanPreset seaPreset) = p switch
        {
            ChaosWeatherPreset.Noon => (
                0.08f, 0.0f, Vector2.Normalize(new(0.85f, 0.45f)), 0.48f, 0.45f,
                Color.FromSrgb(0.56f, 0.72f, 0.90f), 0.00095f, Color.FromSrgb(0.95f, 0.94f, 0.88f), 42f,
                0.0014f, 0.68f, 65f, 240f,
                0.34f, 750f, Vector3.One,
                0u, 0f, 1.05f, 0.16f, 1.05f, OceanPreset.ShelteredBay),

            ChaosWeatherPreset.Misty => (
                0.44f, 0.15f, Vector2.Normalize(new(0.75f, 0.65f)), 0.40f, 0.40f,
                Color.FromSrgb(0.62f, 0.72f, 0.76f), 0.0022f, Color.FromSrgb(0.98f, 0.86f, 0.66f), 55f,
                0.0072f, 0.84f, 55f, 260f,
                0.48f, 820f, new Vector3(0.94f, 0.95f, 0.92f),
                0u, 0.25f, 1.12f, 0.24f, 0.95f, OceanPreset.ShelteredBay),

            ChaosWeatherPreset.Storm => (
                0.52f, 0.92f, Vector2.Normalize(new(0.92f, -0.38f)), 1.60f, 0.85f,
                Color.FromSrgb(0.28f, 0.33f, 0.39f), 0.0028f, Color.FromSrgb(0.45f, 0.50f, 0.56f), 14f,
                0.0052f, 0.62f, 85f, 220f,
                0.86f, 1200f, new Vector3(0.42f, 0.45f, 0.50f),
                36_000u, 0.88f, 1.28f, 0.22f, 0.65f, OceanPreset.RoughSea),

            _ => ( // Golden Hour (11/11 default showcase!)
                0.68f, 0.0f, Vector2.Normalize(new(0.88f, 0.42f)), 0.78f, 0.62f,
                Color.FromSrgb(0.64f, 0.58f, 0.60f), 0.00135f, Color.FromSrgb(1.00f, 0.74f, 0.44f), 62f,
                0.0036f, 0.80f, 70f, 280f,
                0.42f, 920f, new Vector3(1.0f, 0.91f, 0.78f),
                0u, 0f, 1.15f, 0.26f, 1.0f, OceanPreset.OpenSwell),
        };

        if (noonSky is not null && sunsetSky is not null)
        {
            engine.CameraView.SetSkyBackgroundBlend(new SkyBackgroundBlendRequest(noonSky, sunsetSky, dayBlend));
        }
        else
        {
            engine.CameraView.SetBackgroundColor(new(fogCol));
        }

        engine.CameraView.SetSkyLight(new SkyLightRequest(skyLightInt));
        engine.CameraView.SetFog(new FogRequest(FogMode.ExponentialSquared, fogCol, 0, 0, fogDensity));
        engine.CameraView.SetAtmosphere(new AtmosphereRequest(0, 180f, hazeCol, 8f, 0.85f, 0.48f) { SunRadiance = sunRadiance });

        if (maxGraphics)
        {
            engine.CameraView.SetVolumetricFog(new VolumetricFogRequest(
                volDensity, new Vector3(0.95f, 0.90f, 0.82f), volAniso, 0f, volHeight, volReach, 1f));
            engine.CameraView.SetClouds(new CloudsRequest(
                cloudCover, windDir * (windStrength * 9f), 980f, 640f, cloudCol, cloudThick, CloudKind.Cumulus, 8)
            {
                Wisps = 0.45f,
            });
        }
        else
        {
            engine.CameraView.SetVolumetricFog(new VolumetricFogRequest(0f, new Vector3(0.9f), 0.3f, 0f, 50f, 200f, 1f));
            engine.CameraView.SetClouds(new CloudsRequest(cloudCover, windDir * 5f, 680f, 440f, cloudCol)
            {
                PixelMetres = 16f,
                ShadeSteps = 6,
            });
        }

        ApplyExposure();
        engine.CameraView.SetToneMapping(new ToneMappingRequest(ToneMappingOperator.AcesFilmic, exposure));
        engine.CameraView.SetBloom(new BloomRequest(1.08f, bloomInt));
        engine.CameraView.SetWind(new WindRequest(windDir, windStrength, windGust));
        engine.CameraView.SetWetness(new WetnessRequest(wetness, 0f, 0f));

        if (rainDrops > 0)
        {
            engine.CameraView.SetPrecipitation(new PrecipitationRequest(
                rainDrops, PrecipitationShape.Streak,
                new Vector3(windDir.X * 4.5f, -13f, windDir.Y * 4.5f),
                0.011f, 0.042f, new Color(0.76f, 0.84f, 0.94f, 0.24f),
                false, 22f, 15f, 0f));
        }
        else
        {
            engine.CameraView.SetPrecipitation(default);
        }

        if (ocean is not null)
        {
            OceanConditions sea = engine.Ocean.PresetConditions(seaPreset);
            engine.Ocean.SetConditions(ocean, sea, 1.5f);
        }

        _ = storm;
    }

    private void ApplyExposure() => engine.CameraView.SetAutoExposure(maxGraphics
        ? new AutoExposureRequest(true, 1.1f, 0.95f, fieldStudy ? 1.26f : 2.6f, 0.19f)
        : new AutoExposureRequest(false, 1.0f, 0.9f, 2.0f, 0.18f));

    internal void SetFieldStudy(bool enabled)
    {
        fieldStudy = enabled;
        ApplyExposure();
        ApplyPostProcess(postEnabled);
    }

    private void ApplyPostProcess(bool enabled)
    {
        if (!enabled || postShader is null)
        {
            engine.CameraView.SetImageEffect(default);
            return;
        }
        // Subtle warm/cool painterly grade + gentle local crispness + soft vignette.
        engine.CameraView.SetImageEffect(new ImageEffectRequest(
            new RenderResourceReference(postShader),
            new Vector4(0.85f, 0.55f, 0.32f, 0.65f)) { Parameter1 = new Vector4(fieldStudy ? 1 : 0, 0, 0, 0) });
    }

    private static LightRequest BuildSun(ChaosWeatherPreset p)
    {
        (Vector3 toSun, Vector3 color, float intensity) = p switch
        {
            ChaosWeatherPreset.Noon => (Vector3.Normalize(new(0.45f, 0.78f, -0.44f)), new Vector3(1.00f, 0.96f, 0.89f), 4.2f),
            ChaosWeatherPreset.Misty => (Vector3.Normalize(new(0.68f, 0.36f, -0.64f)), new Vector3(1.00f, 0.86f, 0.68f), 4.0f),
            ChaosWeatherPreset.Storm => (Vector3.Normalize(new(0.50f, 0.42f, -0.75f)), new Vector3(0.62f, 0.68f, 0.78f), 1.4f),
            _ => (Vector3.Normalize(new(0.68f, 0.29f, -0.68f)), new Vector3(1.00f, 0.74f, 0.44f), 4.8f), // Golden hour!
        };

        return new LightRequest(
            SunLightId, false, 0,
            new LightDescriptor(
                LightKind.Directional, color, intensity, true,
                Vector3.Zero, -toSun, true, 240f, 0, 0, 0,
                LightShadowIntent.Requested) with
            {
                ShadowResolution = 2048,
                ShadowSoft = true,
            });
    }

    private static LightRequest BuildFill(ChaosWeatherPreset p)
    {
        (Vector3 skyCol, Vector3 groundCol, float intensity) = p switch
        {
            ChaosWeatherPreset.Noon => (ChaosVoxelPalette.Linear(0x8CC0F8), ChaosVoxelPalette.Linear(0x525C36), 0.70f),
            ChaosWeatherPreset.Misty => (ChaosVoxelPalette.Linear(0x98B8BE), ChaosVoxelPalette.Linear(0x465836), 0.74f),
            ChaosWeatherPreset.Storm => (ChaosVoxelPalette.Linear(0x647282), ChaosVoxelPalette.Linear(0x323A2E), 0.85f),
            _ => (ChaosVoxelPalette.Linear(0x8AB0E0), ChaosVoxelPalette.Linear(0x6B5A3A), 0.72f),
        };
        return new LightRequest(FillLightId, false, 0, LightDescriptor.Hemisphere(skyCol, groundCol, intensity));
    }

    private Ocean? TryCreateOcean(IEngineContext eng, SpatialSession sess, ulong seed, double level)
    {
        try
        {
            OceanConditions sea = eng.Ocean.PresetConditions(OceanPreset.OpenSwell);
            Ocean o = Keep(eng.Ocean.Create(new OceanCreateRequest(
                seed, 40f, sea, 0.0, sess,
                new WorldOriginGlobalPosition(0, 0, 0, 0.0, level + 0.06, 0.0),
                Vector3.Zero)));
            eng.Ocean.Show(o, eng.Ocean.PresetLook(OceanWater.Temperate));
            return o;
        }
        catch
        {
            return null;
        }
    }

    private RenderResource? TryOpenSky(IEngineContext eng, string path)
    {
        try
        {
            return Keep(eng.Graphics.OpenResource(new RenderResourceRequest(path, TextureFilter.Linear, TextureWrap.Clamp)).Handle);
        }
        catch
        {
            return null;
        }
    }

    private RenderResource? TryOpenShader(IEngineContext eng, string path)
    {
        try
        {
            return Keep(eng.Graphics.OpenResource(new RenderResourceRequest(path)).Handle);
        }
        catch
        {
            return null;
        }
    }

    private T Keep<T>(T resource) where T : IDisposable
    {
        owned.Add(resource);
        return resource;
    }
}
