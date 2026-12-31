using System.Diagnostics;
using System.Numerics;
using Chaos.Land;
using Rusty.Engine;
using RustyWorlds.Presentation;
using RustyWorlds.Weather;

namespace Chaos.Voxels;

/// <summary>
/// Full-power Rusty Engine atmosphere &amp; rendering controller driven by <see cref="ChaosWeather"/>
/// (<c>FrontsByLand</c>, <c>PushedFronts</c>, <c>Skies</c>, <c>Lightning</c>, <c>Thunder</c>, and <c>engine.Weather</c>):
/// - Hardware ray-traced shadows, direct light, and reflections (gracefully falls back where unsupported)
/// - Real moving volumetric fronts over the horizon (<c>engine.Weather.Show</c> + <c>Skies.Show</c>)
/// - Cloud lightning illumination (<c>SetCloudLight</c>) with explicit <c>SkySunDirection</c> so flashes never draw a second sun
/// - Rolling 3D ocean waves (<c>engine.Ocean</c>), wind-driven foliage, rain streaks (<c>Rainfall</c>), and filmic post-FX.
/// </summary>
internal sealed class ChaosAtmosphere : IDisposable
{
    private const ulong SunLightId = 5001;
    private const ulong FillLightId = 5002;
    private const float IndirectStride = 16f;
    private const double FrontsShownRadius = 40_000;
    private const double FrontsAheadSeconds = ChaosWeather.HourSeconds;
    private const double SkyRefreshInterval = 0.5;
    private const double WeatherClockSyncInterval = 60.0;
    private const float PourRainMmPerHour = 8.0f;
    private const float CloudFlashReachMetres = 4500f;
    private const float FlashDecaySeconds = 0.25f;

    internal const double ThunderHeardMetres = 15_000;
    internal const double ThunderCrackMetres = 900;
    internal const double ThunderRumbleMetres = 4500;
    private const double ThunderLongestSeconds = 15;
    private const int MaxThunderAtOnce = 8;

    private static readonly string[] ThunderClipNames = ["thunder-near.ogg", "thunder-between.ogg", "thunder-far.ogg"];
    private static long thunderSignals;

    private static readonly Vector3 IndirectHalfExtents = new(20f, 10f, 20f);
    private static readonly Vector3 SunDirectionToSky = Vector3.Normalize(new(-0.38f, 0.56f, 0.73f));
    private static readonly Vector3 ClearSunColor = new(1.00f, 0.80f, 0.54f);
    private static readonly Vector3 StormSunColor = new(0.62f, 0.68f, 0.78f);
    private static readonly Vector3 ClearSkyTone = new(0.46f, 0.62f, 0.80f);
    private static readonly Vector3 StormSkyTone = new(0.18f, 0.22f, 0.27f);
    private static readonly Vector3 FlashColor = new(0.75f, 0.83f, 1.0f);
    private static readonly Rainfall RainfallHelper = new();

    private readonly IEngineContext engine;
    private readonly SpatialSession session;
    private readonly List<IDisposable> owned = [];
    private readonly RendererSettingsRequest previousRendererSettings;
    private readonly RenderResource? noonSky;
    private readonly RenderResource? sunsetSky;
    private readonly RenderResource? postShader;
    private readonly Light sun;
    private readonly Light fill;
    private readonly Ocean? ocean;
    private readonly AudioClip[] thunderClips;
    private readonly List<(AudioSignalHandle Sound, double Ago)> playingThunder = [];
    private readonly List<Strike> frameFlashes = [];
    private readonly List<Clap> frameClaps = [];
    private readonly List<(double WorldX, double WorldZ, float Bright)> activeFlashes = [];

    private bool maxGraphics = true;
    private bool postEnabled = true;
    private bool fieldStudy;
    private bool reliefMapMode;
    private bool probesEnabled;
    private bool indoors;
    private bool underRoof;
    private bool oceanShown;
    private bool coastApplied;
    private double coastBuildMs;
    private double coastApplyMs;
    private OceanLook currentOceanLook;
    private Vector3? sunDirectionOverride;
    private int activeCloudLights;
    private (long X, long Y, long Z) lastIndirectCell = (long.MinValue, 0, 0);
    private (double At, double Rate) syncedClock = (double.NaN, 0);
    private (double At, int Revision, bool MaxGfx) lastShown = (double.NaN, -1, true);
    private OceanPreset lastSeaPreset = OceanPreset.OpenSwell;
    internal PorteLanding? Harbour { get; set; }
    private bool inHarbour;
    private WeatherAir lastAir;
    private string currentWeatherName = ChaosWeather.Fine.Name;
    private bool disposed;

    internal ChaosAtmosphere(IEngineContext engine, SpatialSession session, ChaosLand land)
    {
        this.engine = engine;
        this.session = session;

        previousRendererSettings = engine.RendererSettings.Read().Requested;

        noonSky = TryOpenSky(engine, "textures/sky/noon.png");
        sunsetSky = TryOpenSky(engine, "textures/sky/sunset.png");
        postShader = TryOpenShader(engine, "shaders/atmosphere-grade.wgsl");

        sun = Keep(engine.Graphics.CreateLight(BuildSun(ClearSunColor, 4.5f)));
        fill = Keep(engine.Graphics.CreateLight(BuildFill(0f)));
        currentOceanLook = engine.Ocean.PresetLook(OceanWater.Temperate);
        ocean = TryCreateOcean(engine, session, land);
        oceanShown = ocean is not null;
        thunderClips = LoadThunderClips(engine);

        ApplyRendererQuality(max: true);
        engine.Weather.Show(session, ClearSkyTone);
        ApplyPostProcess(enabled: true);
    }

    internal string WeatherName => currentWeatherName;
    internal WeatherAir LastAir => lastAir;
    internal bool MaxGraphics => maxGraphics;
    internal bool PostEnabled => postEnabled;
    internal bool ProbesEnabled => probesEnabled;
    internal bool HasOcean => ocean is not null;
    internal bool OceanShown => ocean is not null && oceanShown;
    internal bool CoastApplied => coastApplied;
    internal double CoastBuildMs => coastBuildMs;
    internal double CoastApplyMs => coastApplyMs;
    internal Ocean? OceanHandle => ocean;
    internal bool HasThunderAudio => thunderClips.Length == ThunderClipNames.Length;
    internal bool IsIndoors => indoors;
    internal bool IsUnderRoof => underRoof;
    internal bool IsReliefMapMode => reliefMapMode;
    internal bool TabletopLightsActive { get; private set; }
    internal bool AutoExposureActive { get; private set; }
    internal bool IndoorPrecipitationSuppressed { get; private set; }
    internal int LastThunderClaps { get; private set; }
    internal int TotalThunderPlayed { get; private set; }
    internal int ActiveThunderCount => playingThunder.Count;

    internal void SetMaxGraphics(bool enabled)
    {
        if (disposed || maxGraphics == enabled) return;
        maxGraphics = enabled;
        ApplyRendererQuality(enabled);
        lastShown = (double.NaN, -1, enabled);
        lastIndirectCell = (long.MinValue, 0, 0);
    }

    internal void SetSunDirectionOverride(Vector3? directionToSky)
    {
        if (disposed) return;
        sunDirectionOverride = directionToSky is Vector3 v && v.LengthSquared() > 1e-6f
            ? Vector3.Normalize(v)
            : null;
        lastShown = (double.NaN, -1, maxGraphics);
        ApplyAirVisuals(lastAir);
    }

    private Vector3 ActiveSunToSky => sunDirectionOverride ?? SunDirectionToSky;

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

    internal void SetFieldStudy(bool enabled)
    {
        fieldStudy = enabled;
        ApplyExposure();
        ApplyPostProcess(postEnabled);
    }

    /// <summary>
    /// Switches renderer atmosphere cleanly into/out of tactile 19th-century relief-map tabletop lighting:
    /// hides the physical Engine ocean, volumetric weather/clouds/fog/rain, and first-person post-FX while open,
    /// then restores exact first-person atmosphere on return.
    /// </summary>
    internal void SetReliefMapMode(bool active)
    {
        if (disposed || reliefMapMode == active) return;
        reliefMapMode = active;
        if (active)
        {
            HushThunder();
            ClearCloudLights();
            engine.Weather.Hide();
            SyncOceanVisibility();
            engine.CameraView.SetImageEffect(default);
            engine.CameraView.SetIndirectLight(default);
            engine.CameraView.SetVolumetricFog(new VolumetricFogRequest(0f, new Vector3(0.9f), 0.3f, 0f, 50f, 200f, 1f));
            engine.CameraView.SetFog(new FogRequest(FogMode.Off, default, 0f, 0f, 0f));
            engine.CameraView.SetClouds(new CloudsRequest(0f, default, 1000f, 500f, Vector3.One));
            engine.CameraView.SetAtmosphere(default);
            engine.CameraView.SetPrecipitation(default);
            engine.CameraView.SetWetness(default);
            engine.CameraView.SetWind(default);
            engine.CameraView.SetBloom(default);
            engine.CameraView.ClearSkyBackground(default);
            engine.CameraView.SetBackgroundColor(new(new Color(0.055f, 0.062f, 0.072f, 1f)));
            engine.CameraView.SetSkyLight(new SkyLightRequest(0.88f));
            engine.CameraView.SetAutoExposure(new AutoExposureRequest(false, 1.0f, 0.9f, 2.0f, 0.18f));
            engine.CameraView.SetToneMapping(new ToneMappingRequest(ToneMappingOperator.AcesFilmic, 1.08f));
            AutoExposureActive = false;
            IndoorPrecipitationSuppressed = true;

            // Warm north-west raking studio light so topographic ridges and miniature towns sculpt cleanly.
            Vector3 mapSunToSky = Vector3.Normalize(new Vector3(-0.62f, 0.58f, -0.52f));
            engine.Graphics.UpdateLight(new LightUpdateRequest(sun, new LightRequest(
                SunLightId, false, 0,
                new LightDescriptor(
                    LightKind.Directional, new Vector3(1.00f, 0.93f, 0.82f), 3.35f, true,
                    Vector3.Zero, -mapSunToSky, true, 420f, 0f, 0f, 0f,
                    LightShadowIntent.Disabled))));
            engine.Graphics.UpdateLight(new LightUpdateRequest(fill, new LightRequest(
                FillLightId, false, 0,
                LightDescriptor.Hemisphere(
                    ChaosVoxelPalette.Linear(0xCBD7E2),
                    ChaosVoxelPalette.Linear(0x6C5B44),
                    0.78f))));
            TabletopLightsActive = true;
        }
        else
        {
            engine.Weather.Show(session, ClearSkyTone);
            SyncOceanVisibility();
            // Restore prior world/indoor lighting, sky, and exposure immediately (critical when indoors where SyncWeather returns early).
            ApplyAirVisuals(lastAir);
            ApplyPostProcess(postEnabled);
            lastShown = (double.NaN, -1, maxGraphics);
            lastIndirectCell = (long.MinValue, 0, 0);
        }
    }

    internal void SetIndoors(bool inside)
    {
        if (disposed || indoors == inside) return;
        indoors = inside;
        SyncOceanVisibility();
        if (inside)
        {
            HushThunder();
            ClearCloudLights();
            engine.CameraView.SetPrecipitation(default);
            engine.CameraView.SetWetness(default);
            engine.CameraView.SetWind(default);
            IndoorPrecipitationSuppressed = true;
        }
        else
        {
            lastShown = (double.NaN, -1, maxGraphics);
        }
    }

    private void SyncOceanVisibility()
    {
        if (ocean is null) return;
        bool shouldShow = !indoors && !reliefMapMode;
        if (shouldShow == oceanShown) return;
        oceanShown = shouldShow;
        if (shouldShow)
            engine.Ocean.Show(ocean, currentOceanLook);
        else
            engine.Ocean.Hide(ocean);
    }

    /// <summary>Synchronizes the Engine weather, sky, clouds, rain, ocean, lightning cloud lights, and optional probe volume.</summary>
    internal void SyncWeather(
        ChaosWeather weather,
        Vector3 localViewer,
        long originX,
        long originZ,
        double clockNow,
        double clockRate,
        float playSeconds,
        bool forceRefresh = false,
        bool underRoofNow = false)
    {
        if (disposed || indoors || reliefMapMode) return;

        bool roofChanged = underRoof != underRoofNow;
        underRoof = underRoofNow;
        double wx = localViewer.X + originX;
        double wz = localViewer.Z + originZ;

        // Keep the dark, sheltered water local to Winter Porte's bay. Restore
        // the current regional sea as soon as the viewer leaves the harbour.
        bool nearPort = Harbour is { } quay && Math.Abs(wx - quay.X) < 180 && Math.Abs(wz - quay.Z) < 180;
        if (ocean is not null && nearPort != inHarbour)
        {
            inHarbour = nearPort;
            OceanLook look = engine.Ocean.PresetLook(OceanWater.Temperate);
            if (nearPort) look = look with
            {
                WaterColor = new(.025f, .072f, .105f, 1f),
                Absorption = new(.87f, .53f, .37f, 1f),
                CrestColor = new(.23f, .43f, .55f, 1f)
            };
            currentOceanLook = look;
            engine.Ocean.Show(ocean, look);
            var conditions = engine.Ocean.PresetConditions(nearPort ? OceanPreset.ShelteredBay : lastSeaPreset);
            if (nearPort) conditions = conditions with { SwellHeight = .08f, Wind = new(2f, .5f) };
            engine.Ocean.SetConditions(ocean, conditions, 0f);
        }

        // Keep Engine weather clock aligned with Chaos's single world clock.
        double drift = clockNow - syncedClock.At;
        if (forceRefresh || syncedClock.Rate != clockRate || !(drift >= 0) || drift > WeatherClockSyncInterval)
        {
            engine.Weather.SetClock(new(clockNow / ChaosWeather.HourSeconds, clockRate / ChaosWeather.HourSeconds));
            syncedClock = (clockNow, clockRate);
        }

        // Advance lightning flashes and delayed thunder claps.
        AgePlayingThunder(playSeconds);
        weather.Thunder.Step(clockNow, playSeconds, wx, wz, frameFlashes, frameClaps);
        LastThunderClaps = frameClaps.Count;
        foreach (Clap clap in frameClaps)
            PlayThunderClap(clap, localViewer, wx, wz);
        UpdateCloudFlashes(originX, originZ, playSeconds);

        bool needsSkyUpdate = forceRefresh
            || roofChanged
            || double.IsNaN(lastShown.At)
            || Math.Abs(clockNow - lastShown.At) >= SkyRefreshInterval
            || lastShown.Revision != weather.Revision
            || lastShown.MaxGfx != maxGraphics;

        if (needsSkyUpdate)
        {
            lastShown = (clockNow, weather.Revision, maxGraphics);
            weather.Skies.Show(wx, wz, FrontsShownRadius, clockNow, FrontsAheadSeconds);
            Outside outside = weather.At(wx, wz, clockNow);
            WeatherAir air = engine.Weather.Ask(wx, wz, clockNow / ChaosWeather.HourSeconds);
            lastAir = air;
            currentWeatherName = outside.Kind?.Name ?? ChaosWeather.Fine.Name;
            ApplyAirVisuals(air);
        }

        FollowIndirectProbes(localViewer, originX, originZ, forceRebake: forceRefresh);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        HushThunder();
        foreach (AudioClip clip in thunderClips) clip.Dispose();
        ClearCloudLights();
        engine.Weather.Hide();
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

    private void ApplyAirVisuals(in WeatherAir air)
    {
        float dull = Math.Clamp(MathF.Max(air.Cover * air.Darkness, air.Rain / PourRainMmPerHour), 0f, 1f);
        float mistFactor = Math.Clamp(air.Fog / 0.006f, 0f, 1f);

        Vector3 sunColor = Vector3.Lerp(ClearSunColor, StormSunColor, dull);
        float sunIntensity = float.Lerp(4.6f, 1.15f, dull);
        engine.Graphics.UpdateLight(new LightUpdateRequest(sun, BuildSun(sunColor, sunIntensity)));
        engine.Graphics.UpdateLight(new LightUpdateRequest(fill, BuildFill(dull)));
        TabletopLightsActive = false;

        float dayBlend = float.Lerp(0.62f, 0.45f, dull);
        Vector3 fogTone = Vector3.Lerp(ClearSkyTone, StormSkyTone, dull);
        Color fogColor = new(fogTone.X, fogTone.Y, fogTone.Z, 1f);
        if (noonSky is not null && sunsetSky is not null)
            engine.CameraView.SetSkyBackgroundBlend(new SkyBackgroundBlendRequest(noonSky, sunsetSky, dayBlend));
        else
            engine.CameraView.SetBackgroundColor(new(fogColor));

        engine.CameraView.SetSkyLight(new SkyLightRequest(float.Lerp(1.0f, 0.65f, dull)));

        float hidesDensity = ChaosWeather.Hides.Density(air);
        float baseFog = float.Lerp(0.0012f, 0.0026f, MathF.Max(dull, mistFactor));
        float fogDensity = MathF.Max(baseFog, hidesDensity);
        engine.CameraView.SetFog(new FogRequest(FogMode.ExponentialSquared, fogColor, 0, 0, fogDensity));

        // Always pass SkySunDirection / SkySunColor / SkySunIntensity so cloud lightning never draws a second sun.
        Color hazeColor = new(
            float.Lerp(1.00f, 0.46f, dull),
            float.Lerp(0.78f, 0.50f, dull),
            float.Lerp(0.50f, 0.56f, dull),
            1f);
        engine.CameraView.SetAtmosphere(new AtmosphereRequest(0, 180f, hazeColor, 8f, 0.90f, 0.45f * (1f - 0.75f * dull))
        {
            SunRadiance = float.Lerp(58f, 14f, dull),
            SkySunDirection = ActiveSunToSky,
            SkySunColor = new Color(sunColor.X, sunColor.Y, sunColor.Z, 1f),
            SkySunIntensity = sunIntensity,
        });

        Vector2 windDir = air.Wind.LengthSquared() > 1e-4f ? Vector2.Normalize(air.Wind) : Vector2.Normalize(new(0.88f, 0.36f));
        float windSpeed = air.Wind.Length();
        float windStrength = Math.Clamp(windSpeed / 8.0f, 0.25f, 1.8f);

        Vector3 cloudColor = Vector3.Lerp(new Vector3(1.0f, 0.93f, 0.82f), new Vector3(0.45f, 0.48f, 0.54f), dull);
        float cloudCover = Math.Clamp(MathF.Max(0.30f, air.Cover), 0f, 1f);
        float cloudThick = float.Lerp(820f, 1250f, dull);

        if (maxGraphics)
        {
            float volDensity = MathF.Max(float.Lerp(0.0028f, 0.0055f, dull), mistFactor * 0.0072f);
            float volHeight = air.FogTop > 10f ? air.FogTop : float.Lerp(65f, 85f, dull);
            engine.CameraView.SetVolumetricFog(new VolumetricFogRequest(
                volDensity, new Vector3(0.94f, 0.90f, 0.84f), float.Lerp(0.80f, 0.62f, dull), 0f, volHeight, 260f, 1f));
            engine.CameraView.SetClouds(new CloudsRequest(
                cloudCover, windDir * (windStrength * 9f), 980f, 640f, cloudColor, cloudThick, CloudKind.Cumulus, 8)
            {
                Wisps = 0.40f,
            });
        }
        else
        {
            engine.CameraView.SetVolumetricFog(new VolumetricFogRequest(0f, new Vector3(0.9f), 0.3f, 0f, 50f, 200f, 1f));
            engine.CameraView.SetClouds(new CloudsRequest(cloudCover, windDir * 5f, 680f, 440f, cloudColor)
            {
                PixelMetres = 16f,
                ShadeSteps = 6,
            });
        }

        ApplyExposure();
        engine.CameraView.SetToneMapping(new ToneMappingRequest(ToneMappingOperator.AcesFilmic, float.Lerp(1.12f, 1.26f, dull)));
        engine.CameraView.SetBloom(new BloomRequest(1.08f, float.Lerp(0.24f, 0.18f, dull)));
        if (indoors)
        {
            engine.CameraView.SetWind(default);
            engine.CameraView.SetWetness(default);
            engine.CameraView.SetPrecipitation(default);
            IndoorPrecipitationSuppressed = true;
        }
        else
        {
            engine.CameraView.SetWind(new WindRequest(windDir, windStrength, Math.Clamp(0.45f + dull * 0.40f, 0.35f, 0.90f)));
            engine.CameraView.SetWetness(new WetnessRequest(Math.Clamp(air.Wet, 0f, 1f), air.Wet > 0.15f ? 0.45f : 0f, 0f));
            engine.CameraView.SetPrecipitation(!underRoof && air.Rain > 0.05f ? RainfallHelper.Of(air) : default);
            IndoorPrecipitationSuppressed = underRoof || air.Rain <= 0.05f;
        }

        if (ocean is not null && !indoors)
        {
            OceanPreset sea = air.Rain >= 6f || windSpeed >= 10f ? OceanPreset.RoughSea
                : air.Cover > 0.55f || windSpeed >= 5f ? OceanPreset.OpenSwell
                : OceanPreset.ShelteredBay;
            if (sea != lastSeaPreset)
            {
                lastSeaPreset = sea;
                if (!inHarbour) engine.Ocean.SetConditions(ocean, engine.Ocean.PresetConditions(sea), 2.0f);
            }
        }
    }

    private void UpdateCloudFlashes(long originX, long originZ, float playSeconds)
    {
        for (int i = activeFlashes.Count - 1; i >= 0; i--)
        {
            float remaining = activeFlashes[i].Bright - playSeconds / FlashDecaySeconds;
            if (remaining <= 0f) activeFlashes.RemoveAt(i);
            else activeFlashes[i] = activeFlashes[i] with { Bright = remaining };
        }
        foreach (Strike strike in frameFlashes)
        {
            if (activeFlashes.Count < 4)
                activeFlashes.Add((strike.X, strike.Z, 1.0f));
        }

        for (int i = 0; i < activeFlashes.Count; i++)
        {
            Vector2 localAt = new((float)(activeFlashes[i].WorldX - originX), (float)(activeFlashes[i].WorldZ - originZ));
            engine.CameraView.SetCloudLight(new CloudLightRequest(
                (uint)(i + 1), localAt, CloudFlashReachMetres, FlashColor * (4.0f * activeFlashes[i].Bright), 0, session));
        }
        for (int i = activeFlashes.Count; i < activeCloudLights; i++)
            engine.CameraView.RemoveCloudLight(new((uint)(i + 1)));
        activeCloudLights = activeFlashes.Count;
    }

    /// <summary>Selects near (0), mid (1), or distant (2) thunder clip tier by strike distance.</summary>
    internal static int ThunderTier(double metres) =>
        metres < ThunderCrackMetres ? 0 : metres < ThunderRumbleMetres ? 1 : 2;

    /// <summary>Distance attenuation matching Crossroads' DownpourThunder (1 near strike, fading to 0 at 15 km).</summary>
    internal static float ThunderLoudness(double metres) =>
        (float)(1.0 / (1.0 + metres / 3500.0) * Math.Clamp((ThunderHeardMetres - metres) / 4000.0, 0.0, 1.0));

    internal void HushThunder()
    {
        foreach ((AudioSignalHandle sound, _) in playingThunder)
            engine.Audio.RetireOneShot(sound);
        playingThunder.Clear();
    }

    private void AgePlayingThunder(float playSeconds)
    {
        if (playSeconds <= 0f) return;
        for (int i = playingThunder.Count - 1; i >= 0; i--)
        {
            double ago = playingThunder[i].Ago + playSeconds;
            if (ago >= ThunderLongestSeconds)
            {
                engine.Audio.RetireOneShot(playingThunder[i].Sound);
                playingThunder.RemoveAt(i);
            }
            else playingThunder[i] = playingThunder[i] with { Ago = ago };
        }
    }

    private void PlayThunderClap(in Clap clap, Vector3 localViewer, double viewerWorldX, double viewerWorldZ)
    {
        if (thunderClips.Length < ThunderClipNames.Length || playingThunder.Count >= MaxThunderAtOnce) return;
        float loudness = ThunderLoudness(clap.Metres);
        if (loudness <= 0.001f) return;

        AudioClip clip = thunderClips[ThunderTier(clap.Metres)];
        Vector3 dir = Vector3.Normalize(new Vector3((float)(clap.Strike.X - viewerWorldX), 200f, (float)(clap.Strike.Z - viewerWorldZ)));
        float pitch = (float)(0.92 + 0.16 * clap.Strike.Draw);
        AudioSignalHandle handle = engine.Audio.Emit(new AudioEmitRequest(
            $"chaos-thunder-{Interlocked.Increment(ref thunderSignals)}",
            new AudioSourceDescriptor(
                clip, AudioBus.Sfx, loudness, pitch, false, 0.7f, 1000f,
                AudioRolloff.Linear, 0f, AudioEmitterKind.World3d,
                localViewer + dir * 20f, 0, Vector3.Zero)));
        playingThunder.Add((handle, 0.0));
        TotalThunderPlayed++;
    }

    private static AudioClip[] LoadThunderClips(IEngineContext eng)
    {
        List<AudioClip> opened = [];
        try
        {
            foreach (string name in ThunderClipNames)
            {
                using Stream? stream = typeof(ChaosAtmosphere).Assembly.GetManifestResourceStream(name);
                if (stream is null) throw new InvalidOperationException($"Missing embedded thunder clip '{name}'.");
                byte[] bytes = new byte[stream.Length];
                stream.ReadExactly(bytes);
                using ContentReference content = eng.Content.AdmitReference(new(name, bytes, ReadOnlyMemory<ContentSourceFile>.Empty));
                opened.Add(eng.Audio.OpenClipFromContent(new(content)));
            }
            return [.. opened];
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"chaos: failed to open embedded thunder audio clip: {ex.Message}");
            foreach (AudioClip clip in opened) clip.Dispose();
            return [];
        }
    }

    private void ClearCloudLights()
    {
        for (int i = 0; i < activeCloudLights; i++)
            engine.CameraView.RemoveCloudLight(new((uint)(i + 1)));
        activeCloudLights = 0;
        activeFlashes.Clear();
    }

    private void FollowIndirectProbes(Vector3 localViewer, long originX, long originZ, bool forceRebake)
    {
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
            localCenter, IndirectHalfExtents, 3.0f, 2, IndirectAmbient.Floor, session));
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

    private void ApplyExposure()
    {
        AutoExposureActive = maxGraphics;
        engine.CameraView.SetAutoExposure(maxGraphics
            ? new AutoExposureRequest(true, 1.1f, 0.95f, fieldStudy ? 1.26f : 2.6f, 0.19f)
            : new AutoExposureRequest(false, 1.0f, 0.9f, 2.0f, 0.18f));
    }

    private void ApplyPostProcess(bool enabled)
    {
        if (!enabled || postShader is null)
        {
            engine.CameraView.SetImageEffect(default);
            return;
        }
        engine.CameraView.SetImageEffect(new ImageEffectRequest(
            new RenderResourceReference(postShader),
            new Vector4(0.85f, 0.55f, 0.32f, 0.65f)) { Parameter1 = new Vector4(fieldStudy ? 1 : 0, 0, 0, 0) });
    }

    private LightRequest BuildSun(Vector3 color, float intensity) => new(
        SunLightId, false, 0,
        new LightDescriptor(
            LightKind.Directional, color, intensity, true,
            Vector3.Zero, -ActiveSunToSky, true, 240f, 0, 0, 0,
            LightShadowIntent.Requested) with
        {
            ShadowResolution = 2048,
            ShadowSoft = true,
        });

    private static LightRequest BuildFill(float dull)
    {
        Vector3 skyCol = Vector3.Lerp(ChaosVoxelPalette.Linear(0x8AB0E0), ChaosVoxelPalette.Linear(0x647282), dull);
        Vector3 groundCol = Vector3.Lerp(ChaosVoxelPalette.Linear(0x6B5A3A), ChaosVoxelPalette.Linear(0x323A2E), dull);
        return new LightRequest(FillLightId, false, 0, LightDescriptor.Hemisphere(skyCol, groundCol, float.Lerp(0.72f, 0.85f, dull)));
    }

    private Ocean? TryCreateOcean(IEngineContext eng, SpatialSession sess, ChaosLand land)
    {
        try
        {
            OceanConditions sea = eng.Ocean.PresetConditions(OceanPreset.OpenSwell);
            ChaosCoast coast = land.Coast;
            coastBuildMs = coast.BuildMilliseconds;
            Ocean o = Keep(eng.Ocean.Create(new OceanCreateRequest(
                land.Seed, ChaosCoast.SeaDepth, sea, 0.0, sess,
                new WorldOriginGlobalPosition(0, 0, 0, 0.0, coast.OceanLevel, 0.0),
                Vector3.Zero)));
            long setStarted = Stopwatch.GetTimestamp();
            eng.Ocean.SetCoast(new OceanCoastRequest(
                o,
                new Vector2((float)coast.OriginX, (float)coast.OriginZ),
                ChaosCoast.Spacing,
                (uint)coast.Side,
                (uint)coast.Side,
                coast.Bed,
                coast.Shelter,
                coast.Share));
            coastApplyMs = Stopwatch.GetElapsedTime(setStarted).TotalMilliseconds;
            coastApplied = true;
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
            using ContentReference source = eng.Content.OpenReference(new(path));
            return Keep(eng.Graphics.OpenResourceFromContent(
                new RenderResourceContentRequest(source, TextureFilter.Linear, TextureWrap.Clamp) { Deferred = true }).Handle);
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
