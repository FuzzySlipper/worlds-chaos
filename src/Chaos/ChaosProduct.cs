using System.Numerics;
using Chaos.Player;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Presentation;
using RustyWorlds.Time;

namespace Chaos;

/// <summary>A field to walk about in, and one clock.</summary>
public sealed class ChaosProduct : IEngineProduct, ITimeRules
{
    private readonly IEngineContext engine;
    private readonly BoxWorld field;
    private readonly FpsInput input;
    private readonly PlayerBody player;
    private readonly UiStream stream;
    private readonly UiProjectionPublisher page;
    private readonly UiValueBuilder values = new();
    private bool running, disposed;

    public ChaosProduct(ProductCreateContext context) : this(context.Engine) { }

    internal ChaosProduct(IEngineContext engine)
    {
        this.engine = engine;
        PlayerTuning tuning = new();
        field = new BoxWorld(engine,
        [
            new(new(0, -.5f, 0), new(80, 1, 80), new(.30f, .42f, .22f, 1)),
            new(new(3, 1, -8), new(2, 2, 2), new(.55f, .45f, .35f, 1)),
        ], sky: new DaySky(engine));
        input = new FpsInput(engine, PlayerBody.Reads(tuning, []));
        player = new PlayerBody(engine, field.Session, tuning, input);
        player.Place(Vector3.Zero, 0);
        // The world begins at noon on day 0. Its unit is the second.
        Clock = new Clock(this, [new Every("noon", 24 * 3600, _ => Days++, 12 * 3600)], 12 * 3600);
        stream = engine.Ui.OpenStream(new UiStreamRequest("chaos", "chaos.page.v1"));
        page = new UiProjectionPublisher(engine.Ui, stream);
    }

    internal Clock Clock { get; }
    internal PlayerBody Player => player;
    internal int Days { get; private set; }

    public void Start() => running = true;
    public void Pause() { running = false; player.ReleaseInput(); }
    public void Resume() { running = true; player.ReleaseInput(); }
    public void Restart() { player.Place(Vector3.Zero, 0); Start(); }

    public ProductUpdateResult Update(ProductUpdate update)
    {
        if (!running || disposed) return ProductUpdateResult.None;
        ProductUpdateFacts facts = update.Facts;
        FpsInputFrame frame = player.ReadInput(update.Input, (float)facts.HostElapsedSeconds);
        if (frame.JumpPressed) player.Jump();
        for (uint i = 0; i < facts.AdmittedStepCount; i++) Step(frame, (float)facts.FixedDeltaSeconds);
        player.Publish((facts.SimulationStep + facts.AdmittedStepCount) * facts.FixedDeltaSeconds);
        field.Publish();
        values.Clear();
        TimeSpan now = TimeSpan.FromSeconds(Clock.Now);
        page.Publish(values, values.Object(("worlds", SampleNotice.Write(values)), ("time", values.String($"Day {now.Days}, {now:hh\\:mm\\:ss}"))));
        return ProductUpdateResult.None;
    }

    internal void Step(FpsInputFrame frame, float seconds)
    {
        player.Step(frame, seconds);
        Clock.Step(seconds);
    }

    public void Shutdown() => Dispose();
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        player.Dispose();
        input.Dispose();
        field.Dispose();
        stream.Dispose();
    }
}
