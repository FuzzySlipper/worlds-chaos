using System.Numerics;
using Chaos.Player;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Presentation;
using RustyWorlds.Time;

namespace Chaos;

/// <summary>Chaos and Opportunity game product: places, residents, grain convoy, one world clock, and first-person play.</summary>
public sealed class ChaosProduct : IEngineProduct
{
    private readonly IEngineContext engine;
    private readonly ChaosWorld world;
    private readonly FpsInput input;
    private readonly PlayerBody player;
    private readonly UiStream stream;
    private readonly UiProjectionPublisher page;
    private readonly UiValueBuilder values = new();
    private bool running, disposed;

    public ChaosProduct(ProductCreateContext context) : this(context.Engine) { }

    internal ChaosProduct(IEngineContext engine, ChaosSave? saved = null, int loadsIn = 1, double pace = ChaosWorld.ClockPace, GateTimes gateTimes = default)
    {
        this.engine = engine;
        PlayerTuning tuning = new();
        world = new ChaosWorld(engine, tuning, saved, loadsIn, pace, gateTimes);
        input = new FpsInput(engine, PlayerBody.Reads(tuning, []));
        player = new PlayerBody(engine, world.Session, tuning, input);
        player.Place(world.PlayerSceneFeet, world.PlayerYawDegrees, onFloor: true, crouched: world.PlayerCrouches);
        world.BindPlayer(player.MoveOrigin, (feet, yawRadians) => player.Place(feet, yawRadians * 180 / MathF.PI, onFloor: true));
        stream = engine.Ui.OpenStream(new UiStreamRequest("chaos", "chaos.page.v1"));
        page = new UiProjectionPublisher(engine.Ui, stream);
    }

    internal ChaosWorld World => world;
    internal Clock Clock => world.Clock;
    internal PlayerBody Player => player;
    internal int Days => world.Days;

    public void Start()
    {
        running = true;
        engine.GameplayTime.SetRate(world.Play.Rate);
    }

    public void Pause() { running = false; player.ReleaseInput(); }
    public void Resume() { running = true; player.ReleaseInput(); }

    public void Restart()
    {
        player.Place(world.PlayerSceneFeet, world.PlayerYawDegrees, onFloor: true);
        Start();
    }

    public ProductUpdateResult Update(ProductUpdate update)
    {
        if (!running || disposed) return ProductUpdateResult.None;
        ProductUpdateFacts facts = update.Facts;
        FpsInputFrame frame = player.ReadInput(update.Input, (float)facts.HostElapsedSeconds);
        bool held = world.Play.HeldBy is not null;
        if (!held)
        {
            if (frame.JumpPressed) player.Jump();
            player.Crouch(frame.CrouchHeld);
            if (frame.UsePressed) world.UsePointed();
        }
        for (uint i = 0; i < facts.AdmittedStepCount; i++) Step(frame, (float)facts.FixedDeltaSeconds);
        if (facts.AdmittedStepCount == 0) world.StepCrossings();
        double rate = world.Play.Rate;
        if (rate != facts.GameplayRate) engine.GameplayTime.SetRate(rate);
        world.Look(player.Gaze);
        player.Publish((facts.SimulationStep + facts.AdmittedStepCount) * facts.FixedDeltaSeconds);
        world.Publish();
        PublishUi();
        return ProductUpdateResult.None;
    }

    internal void Step(FpsInputFrame frame, float seconds)
    {
        if (world.Play.HeldBy is null)
        {
            player.Step(frame, seconds, world.Obstacles);
            if (player.Crouched != world.PlayerCrouches) world.ReshapePlayer(player.Size);
        }
        world.Step(seconds, player.Feet, player.Looks.YawRadians);
    }

    private void PublishUi()
    {
        values.Clear();
        TimeSpan now = TimeSpan.FromSeconds(world.Clock.Now);
        page.Publish(values, values.Object(
            ("worlds", SampleNotice.Write(values)),
            ("time", values.String($"Day {now.Days}, {now:hh\\:mm\\:ss}")),
            ("place", values.String(world.CurrentPlaceSummary)),
            ("convoy", values.String(world.ConvoyLine)),
            ("notice", values.String(world.LastNotice)),
            ("prompt", values.String(world.Prompt))));
    }

    public void Shutdown() => Dispose();

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        player.Dispose();
        input.Dispose();
        world.Dispose();
        stream.Dispose();
    }
}
