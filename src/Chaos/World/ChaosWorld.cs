using System.Numerics;
using System.Text.Json;
using Chaos.Player;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Chaos.World;

/// <summary>Serializable snapshot of Chaos world state.</summary>
internal sealed record ChaosSave(
    LedgerState<object, string> People,
    ThingsState Things,
    ClockState Clock,
    IReadOnlyList<PostEntry> Posts,
    int Days,
    bool Crouched);

/// <summary>
/// Owns the Chaos world simulation: single world clock, places, loaded ground pieces, residents,
/// doors/signposts, interactions, and save/load state.
/// </summary>
internal sealed class ChaosWorld : IActorMaker<object, string>, IRosterRules, ICrossingRules, ITimeRules, IUseRules, IDisposable
{
    /// <summary>World seconds per play second. Kept as one constant until Patch chooses the final pace.</summary>
    internal const double ClockPace = 1;

    /// <summary>How far the player can move from the scene origin before it rebases.</summary>
    private const float OriginWithin = 64;

    private static readonly Vector3 DoorSize = new(1.2f, 2.1f, .12f);
    private static readonly Vector3 SignSize = new(1.4f, 2.1f, .14f);
    private static readonly Shape DoorShape = new(new Extent(-DoorSize / 2, DoorSize / 2)) { Facing = -Vector3.UnitZ };
    private static readonly Shape SignShape = new(new Extent(-SignSize / 2, SignSize / 2)) { Facing = -Vector3.UnitZ };
    private static readonly Color Oak = new(.36f, .24f, .14f, 1), SignTimber = new(.52f, .40f, .22f, 1);
    private static readonly JsonSerializerOptions JsonOptions = new() { IncludeFields = true };

    private readonly BoxWorld boxes;
    private readonly EntityStore store = new();
    private readonly Grounds grounds;
    private readonly ChaosGround ground;
    private readonly Edges edges;
    private readonly SceneOrigin origin;
    private readonly ClearSpots spots;
    private readonly People usablePeople;
    private readonly List<Thing> drawnThings = [];
    private readonly List<string> warned = [];
    private readonly BodySize crouchedSize;
    private Action<Vector3>? movePlayerOrigin;
    private Action<Vector3, float>? placePlayer;
    private bool crossing;
    private ulong step;

    internal ChaosWorld(IEngineContext engine, PlayerTuning tuning, ChaosSave? saved = null, int loadsIn = 1)
    {
        crouchedSize = new(tuning.Radius, tuning.CrouchedHeight);
        boxes = new BoxWorld(engine, [], sky: new DaySky(engine));
        Walk = new WalkGround(new Barriers(engine.Spatial, Session, null));
        Atlas = ChaosMap.BuildAtlas();
        Play = new PlayTime();

        store.Register(EngineComponentTypes.Transform);
        Ledger = new Ledger<object, string>(this);
        if (saved is not null) Ledger.Restore(saved.People);

        PlayerCrouches = saved?.Crouched ?? false;
        Days = saved?.Days ?? 0;
        double startClock = saved?.Clock.Now ?? 12 * 3600;
        Roster = new Roster(store, Ledger, this, startClock);
        Player = Ledger.Know(ActorOrigin.Named("player"));

        Things = new Things(store, this, warned.Add) { Floor = Walk };
        if (saved is not null) Things.Restore(saved.Things);

        grounds = new Grounds(Atlas, engine.WorldOrigin);
        ground = new ChaosGround(boxes, grounds, Atlas, Walk, OnPartLoaded, () => Things) { LoadsIn = 1 };

        // A spot under a roof has one even if its outer place says open sky (when ground is loaded).
        Atlas.SpotFirst(ChaosMap.Roof, (in Spot at, out bool roof) =>
        {
            roof = false;
            if (grounds.GroundAt(at) != Ground.Ready) return false;
            Vector3 head = Roster.InScene(at.Place, at.Feet) + Vector3.UnitY * ChaosPeople.PersonSize.Height;
            return roof = Walk.Barriers.Stops(Reaching.Look, head, head + Vector3.UnitY * 8);
        });

        People = new ChaosPeople(Ledger, Roster, ground, Player);
        if (saved is not null) People.Posts.Restore(saved.Posts);

        usablePeople = new People(Roster, new BodySize(.3f, .3f), who => Ledger.OriginOf(who).Name);
        Uses = new Uses(Ledger, Roster, Walk.Barriers, this, Things, usablePeople) { Play = Play };
        Pointing = new Pointing(Uses, Player);

        edges = new Edges(Atlas, Roster,
            new AsTheyEnter("announce arrival", edge =>
            {
                if (edge.Who != Player || edge.From is null) return;
                string called = Atlas.Ask(ChaosMap.Called, new Spot(edge.Place.Name, default));
                string around = edge.Place.Around is Place outer ? Atlas.Ask(ChaosMap.Called, new Spot(outer.Name, default)) : "";
                if (called != around) LastNotice = $"You enter {called}.";
            }),
            new AsTheyLeave("announce departure", edge =>
            {
                if (edge.Who != Player || edge.From is null) return;
                string called = Atlas.Ask(ChaosMap.Called, new Spot(edge.Place.Name, default));
                string around = edge.Place.Around is Place outer ? Atlas.Ask(ChaosMap.Called, new Spot(outer.Name, default)) : "";
                if (called != around && edge.To == edge.Place.Around) LastNotice = $"You leave {called}.";
            }));

        origin = new SceneOrigin(grounds, Session, Roster,
            new AlsoMoves("world boxes", moved => boxes.Follow(moved.LocalDelta)),
            new AlsoMoves("navigation grids", moved => ground.MoveOrigin(moved.LocalDelta)),
            new AlsoMoves("things and uses", moved =>
            {
                Things.OriginMoved();
                Uses.MoveOrigin(moved.LocalDelta);
            }),
            new AlsoMoves("player body", moved => movePlayerOrigin?.Invoke(moved.LocalDelta)));

        spots = new ClearSpots(Atlas, Roster, Walk)
        {
            OpenGround = at => Atlas.Ask(ChaosMap.Open, at) ? 0 : null,
            Accepts = (_, at) => !ground.InABox(at),
        };

        Crossings = new Crossings(Player, Atlas, Roster, edges, this, origin) { OriginWithin = OriginWithin };
        Play.Holds("crossing", () => Crossings.HoldsWorld);

        Clock = new Clock(this,
        [
            new Steady("people", stretch =>
            {
                if (stretch.Doing is null) Roster.Lived(stretch.To);
                else Roster.Pass(stretch.To);
            }),
            new Every("noon", 24 * 3600, _ => Days++, 12 * 3600),
        ], saved?.Clock ?? new ClockState(12 * 3600)) { Pace = ClockPace };

        if (saved is not null)
        {
            Spot target = Ledger.WhereaboutsOf(Player)?.Spot ?? ChaosMap.PlayerStart;
            Crossings.Ask(new Trip("saved", target) { HoldsWorld = true });
            while (Crossings.HoldsWorld) StepCrossings();
            Roster.Step(Clock.Now);
        }
        else
        {
            ChaosGround.Piece redgate = ground.Need(ChaosMap.RedgatePart);
            while (!ground.GoOn(redgate)) { }
            ground.Stand(redgate, Roster);
            Roster.Send(Player, Whereabouts.At(ChaosMap.PlayerStart));
            Roster.Belong(ChaosMap.RedgatePart.Zero.Place, ChaosPeople.LivingFor(ChaosMap.RedgatePart));
            Roster.Step(Clock.Now);
        }

        ground.LoadsIn = Math.Max(1, loadsIn);
        LastNotice = $"Arrived in {CurrentPlaceName}.";
    }

    internal SpatialSession Session => boxes.Session;
    internal WalkGround Walk { get; }
    internal Atlas Atlas { get; }
    internal PlayTime Play { get; }
    internal Clock Clock { get; }
    internal Ledger<object, string> Ledger { get; }
    internal Roster Roster { get; }
    internal ChaosPeople People { get; }
    internal Things Things { get; }
    internal Uses Uses { get; }
    internal Pointing Pointing { get; }
    internal Crossings Crossings { get; }
    internal ActorId Player { get; }
    internal int Days { get; private set; }
    internal bool PlayerCrouches { get; private set; }
    internal string LastNotice { get; private set; } = "";
    internal IReadOnlyList<string> Warned => warned;

    internal Vector3 PlayerSceneFeet => Roster.StandingOf(Player).Feet;
    internal float PlayerYawDegrees => Roster.StandingOf(Player).Yaw * 180 / MathF.PI;
    internal Spot PlayerSpot => Roster.Where(Player)!.Value;
    internal string CurrentPlaceName => Atlas.Ask(ChaosMap.Called, PlayerSpot);

    internal string CurrentPlaceSummary
    {
        get
        {
            Spot at = PlayerSpot;
            string name = Atlas.Ask(ChaosMap.Called, at);
            string? law = Atlas.Ask(ChaosMap.Law, at);
            bool roof = Atlas.Ask(ChaosMap.Roof, at);
            float dark = Atlas.Ask(ChaosMap.Dark, at);
            string light = dark switch { < .1f => "daylight", < .45f => "shaded", _ => "dim" };
            return $"{name} · {(law is null ? "no law" : $"{law}'s law")} · {(roof ? "under a roof" : "open sky")} · {light}";
        }
    }

    internal string Prompt
    {
        get
        {
            if (Crossings.HoldsWorld) return "Travelling...";
            if (Pointing.At is null || Pointing.Offered.Count == 0) return "";
            Use first = Pointing.Offered[0];
            if (first.WhyNot is string why) return $"{first.Words} ({why})";
            return Pointing.InHand == InHand.Yes ? $"[E] {first.Words}" : $"{first.Words} (move closer)";
        }
    }

    internal void BindPlayer(Action<Vector3> moveOrigin, Action<Vector3, float> place) =>
        (movePlayerOrigin, placePlayer) = (moveOrigin, place);

    internal void ReshapePlayer(BodySize size)
    {
        PlayerCrouches = size.Height < ChaosPeople.PersonSize.Height;
        Roster.Reshape(Player, new Body(size));
    }

    /// <summary>Updates what the player is pointing at from their current gaze.</summary>
    internal void Look(in Gaze gaze)
    {
        if (Crossings.HoldsWorld)
        {
            Pointing.Forget();
            return;
        }
        Pointing.Look(gaze);
    }

    /// <summary>Uses the first offered action on whatever the player is pointing at.</summary>
    internal Refusal? UsePointed()
    {
        if (Crossings.HoldsWorld || Pointing.At is not Usable at || Pointing.Offered.Count == 0) return null;
        Refusal? refusal = Uses.Begin(Player, Pointing.Named(0));
        if (refusal is not null) LastNotice = refusal.Why;
        return refusal;
    }

    /// <summary>Uses a specific thing or person by ID (for tests and scripted actions).</summary>
    internal Refusal? UseThing(string id)
    {
        Refusal? refusal = Uses.Begin(Player, id);
        if (refusal is not null) LastNotice = refusal.Why;
        return refusal;
    }

    /// <summary>Passes <paramref name="worldSeconds"/> on the single world clock in due order.</summary>
    internal void Rest(double worldSeconds)
    {
        Clock.Begin("resting", worldSeconds);
        Clock.Pass();
        Roster.Step(Clock.Now);
        People.Posts.Review();
    }

    /// <summary>Advances active place crossings even while the world is held for loading.</summary>
    internal void StepCrossings()
    {
        crossing = true;
        try
        {
            Crossings.Step();
        }
        finally
        {
            crossing = false;
        }
    }

    /// <summary>One fixed simulation step.</summary>
    internal void Step(float seconds, Vector3 playerFeet, float playerYawRadians)
    {
        bool wasHeld = Play.HeldBy is not null;
        StepCrossings();
        if (wasHeld || Play.HeldBy is not null) return;
        step++;
        Roster.Walk(Player, playerFeet, playerYawRadians);
        Clock.Step(seconds);
        Roster.Step(Clock.Now);
        People.Step(seconds, playerFeet, step);
        Things.Step(seconds);
        Uses.Step(seconds);
        edges.Step();
        origin.Follow(PlayerSpot, OriginWithin);
    }

    /// <summary>Publishes all dynamic visuals (residents, doors, signposts) to the Engine.</summary>
    internal void Publish()
    {
        ulong id = 1;
        People.Draw(boxes, ref id);
        drawnThings.Clear();
        if (Roster.Where(Player) is Spot at) Things.About(drawnThings, at.Place);
        foreach (Thing thing in drawnThings)
        {
            if (thing.Stands is not Placed placed) continue;
            bool isSign = thing.Id is "northbank-post" or "redgate-post";
            Vector3 size = placed.Shape.Boxes[0].Max - placed.Shape.Boxes[0].Min;
            boxes.Draw(id++, new Box(placed.Bounds.Middle, size, isSign ? SignTimber : Oak), placed.Turn);
        }
        boxes.Publish();
    }

    internal ChaosSave Save() =>
        new(Ledger.Read(), Things.Read(), Clock.Read(), People.Posts.Read(), Days, PlayerCrouches);

    internal string SaveJson() => JsonSerializer.Serialize(Save(), JsonOptions);

    internal static ChaosSave LoadJson(string json) =>
        JsonSerializer.Deserialize<ChaosSave>(json, JsonOptions) ?? throw new InvalidOperationException("Invalid Chaos save JSON.");

    private void OnPartLoaded(Part part)
    {
        foreach ((DoorSide side, DoorSide other) in ChaosMap.Links)
        {
            if (ChaosMap.PartOf(Atlas, side.At) != part) continue;
            Vector3 size = side.IsSignpost ? SignSize : DoorSize;
            Shape shape = side.IsSignpost ? SignShape : DoorShape;
            Spot placedAt = side.At with { Feet = side.At.Feet + Facing.Forward(side.At.Yaw) * (size.Z / 2) + Vector3.UnitY * (size.Y / 2) };
            Things.Add(side.Id, placedAt, shape, thing =>
            {
                Use use = new(new(side.Verb, side.Words), side.Words);
                thing.Give(new LeadsTo(Crossings, use, side.At, other.At) { Then = OnCrossingEnd })
                    .Give(new Called(side.Id, Kind: ThingKind.Place));
            });
        }
        Things.ComeAll();
    }

    private void OnCrossingEnd(TripEnd end)
    {
        Pointing.Forget();
        if (end.Arrived) LastNotice = $"Arrived in {CurrentPlaceName}.";
        else if (end.Why is string why) LastNotice = why;
    }

    // IActorMaker

    public void Make(ActorId who, Actor actor, ActorOrigin origin, object? kept, string? notes)
    {
        actor.Add(new Body(origin.Name == "player" && PlayerCrouches ? crouchedSize : ChaosPeople.PersonSize));
        actor.Add(new Side(ChaosPeople.SideOf(origin.Name)));
        if (origin.Name != "player")
        {
            actor.Give(new OneUse(new(ChaosPeople.SpeakVerb, $"Speak with {ChaosPeople.DisplayName(origin.Name)}"), _ =>
            {
                LastNotice = People.SpeakLine(origin.Name, Days, Clock.Now % (24 * 3600));
                return null;
            }));
        }
    }

    public object? Read(ActorId who, Actor actor, ActorOrigin origin) => null;

    // IRosterRules

    public Ground GroundAt(in Spot spot) => grounds.GroundAt(spot);
    public Spot? Room(ActorId who, in Spot near, BodySize body) => spots.Near(who, near, body);
    public void NoRoom(ActorId who) => Crossings.NoRoom(who);

    public void Placed(ActorId who, Actor actor, in Spot at)
    {
        if (crossing && who == Player)
        {
            placePlayer?.Invoke(Roster.InScene(at.Place, at.Feet), at.Yaw);
            Pointing.Forget();
        }
    }

    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }
    public bool Together(string place, string other) => Atlas.Together(place, other);
    public bool Within(string place, string around) => Atlas.Within(place, around);
    public Spot Innermost(in Spot at) => Atlas.Innermost(at);
    public Vector3 SceneOffset(string place) => grounds.SceneOffset(place);

    // ICrossingRules

    public string? Refuses(Trip trip) => null;
    public IGetsReady MakeReady(Trip trip) => new Making(ground, Roster, ground.Need(ChaosMap.PartOf(Atlas, trip.To!.Value)));
    public Spot? Room(in Traveller who, in Spot near, IReadOnlyList<Arrival> taken) => spots.Near(who.Who, near, who.Body, taken);
    public Spot Settles(in Traveller who, in Spot found) => spots.OnFloor(found);

    // IUseRules

    public float Reach(ActorId who, Actor actor) => 2.2f;
    public void Told(in Used used) { }
    public void Warn(string what) => warned.Add(what);

    public void Dispose() => boxes.Dispose();

    private sealed class Making(ChaosGround ground, Roster roster, ChaosGround.Piece piece) : IGetsReady
    {
        public Readiness Look() => ground.GoOn(piece) ? Readiness.Ready : Readiness.NotYet;

        public void Arrived()
        {
            ground.Stand(piece, roster);
            roster.Belong(piece.Part.Zero.Place, ChaosPeople.LivingFor(piece.Part));
        }

        public void LetGo() => ground.LetGo(piece, roster);
    }
}
