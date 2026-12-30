using System.Numerics;
using Chaos.Player;
using Chaos.Voxels;
using Rusty.Engine;
using Rusty.Engine.Input;

namespace Chaos.Field;

internal enum FieldStudy { Latch, Reload, Carbine, Sword, Pickaxe, Sledgehammer, Bomb, FlintPistol, FlintRifle, Fists, Spell, Hands }

/// <summary>Three local figures on the cottage path, independent of the town roster.</summary>
internal sealed class CottageParty : IDisposable
{
    private const ulong FirstId = 90_000;
    private readonly IEngineContext engine;
    private readonly ChaosVoxelCountry country;
    private readonly Stack<IDisposable> owned = [];
    private readonly AppearanceFact[] facts;
    private AppearanceFact[] withResidents = [];
    private bool fitting;
    private readonly CharacterObstacle[] obstacles;
    private FieldKit kit = new();
    private readonly Appearance[] equipment;
    private readonly SupportHand support;
    private readonly Appearance latch, loader, ball, bomb;
    private AnimationInstance? hands, pistolGrip, loadHand, swordArm, pickArms, sledgeArms;
    private AnimationInstance? flintGrip, flintStock, boxing, casting, freeHand, bombHand;
    private readonly FlintlockShot flintPistol, flintRifle;
    internal FlintlockShot? Flint => kit.Showing switch
    {
        FieldItem.FlintPistol => flintPistol,
        FieldItem.FlintRifle => flintRifle,
        _ => null
    };
    internal RevolverReload Reload { get; }
    internal RevolverShot PistolShot { get; }
    internal ShotEffects Effects { get; }
    internal CarbineShot Shot { get; }
    internal RifleBayonet Bayonet => Flint?.Rifle?.Bayonet ?? support.Bayonet;
    internal RifleMelee Melee => Flint?.Rifle?.Melee ?? support.Melee;
    internal PistolWhip Whip => Flint?.Whip ?? PistolShot.Whip;
    internal Fists Fists { get; }
    internal SpellCast Spell { get; }
    internal HandAction Action { get; }
    internal PracticeBall Ball { get; } = new();
    private bool channelHeld, throwHeld;
    internal float Guard => kit.Guard;
    private bool guarding;
    internal Sabre Sabre { get; }
    internal PickaxeSwing Pick { get; }
    internal SledgehammerSwing Sledge { get; }
    internal bool Busy => Door.Active || Reload.Active || PistolShot.Active || Shot.Active || Bayonet.Active ||
        Melee.Active || Whip.Active || Fists.Active || Spell.Active || Action.Active || Sabre.Active || Pick.Active || Sledge.Active || Flint?.Active == true;
    private bool restorePistol, restoreSword, restorePick, restoreSledge;
    private double heldAt;
    internal CottageLatch Door { get; }
    internal bool Paused { get; private set; }
    internal bool CarryingCarbine => kit.CanReach && portrait < 0;
    private readonly RenderResource shader;
    private readonly Sitter[] cast;
    private int portrait = -1;
    private static readonly Color White = new(1, 1, 1, 1);

    private sealed class Sitter(Appearance look, Vector3 offset, float yaw, float eyeHeight, int blinkLeft, int blinkRight, int count)
    {
        internal readonly Appearance Look = look;
        internal readonly Vector3 Offset = offset;
        internal readonly Quaternion Facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI + yaw);
        internal readonly float EyeHeight = eyeHeight;
        internal readonly float[] Weights = new float[count];
        internal readonly int Left = blinkLeft, Right = blinkRight;
        internal AnimationInstance? Pose;
        internal double WavingUntil;
    }

    internal CottageParty(IEngineContext engine, ChaosVoxelCountry country)
    {
        this.engine = engine;
        this.country = country;
        shader = Open("shaders/painted.wgsl");
        RenderResource steel = Open("shaders/carbine.wgsl");
        RenderResource ramps = Open("atelier/carbine-ramps.png");
        Material FinishRow(int i, float wear, bool skinned) =>
            Own(engine.Graphics.CreateMaterial(new MaterialRequest(White, default, i < 4 ? .36f : .73f, White, Vector3.Zero, 0, true)
            {
                Shader = new MaterialShader(steel, new Vector4(i, wear, 0, 0)) { TextureA = ramps, Skinned = skinned },
            }));
        Material[] finishes = new Material[12];
        for (int i = 0; i < finishes.Length; i++) finishes[i] = FinishRow(i, 0, skinned: true);
        Appearance rifle = Load("carbine", finishes, out RenderResource carbine);
        // Only the first four rows change. The pick has a rougher forged finish.
        for (int i = 0; i < 4; i++) finishes[i] = FinishRow(i, .74f, skinned: true);
        Appearance pistol = Load("pistol", finishes, out RenderResource revolver);
        loader = Load("loader", finishes, out RenderResource charge);
        var pistolRig = engine.Animation.ReadJoints(revolver);
        Reload = new(pistolRig, engine.Animation.ReadJoints(charge));
        PistolShot = new(pistolRig, Reload.Drum);
        Appearance sword = Load("sword", finishes, out RenderResource sabre);
        Sabre = new(engine.Animation.ReadJoints(sabre));
        Appearance shortArm = Load("flint-pistol", finishes, out RenderResource shortModel);
        Appearance longArm = Load("flint-rifle", finishes, out RenderResource longModel);
        flintPistol = new(engine.Animation.ReadJoints(shortModel), pistol: true);
        flintRifle = new(engine.Animation.ReadJoints(longModel), pistol: false);
        for (int i = 0; i < 2; i++) finishes[i] = FinishRow(i, 1.43f, skinned: true);
        Appearance pick = Load("pickaxe", finishes, out RenderResource pickaxe);
        Pick = new(engine.Animation.ReadJoints(pickaxe));
        Appearance sledge = Load("sledgehammer", finishes, out RenderResource sledgeModel);
        Sledge = new(engine.Animation.ReadJoints(sledgeModel));
        // Only the glove, trim and sleeve finishes are present on the fists.
        Appearance gloves = Load("fists", [finishes[2], finishes[3], .. finishes[5..11]], out RenderResource fists);
        Fists = new(engine.Animation.ReadJoints(fists));
        Appearance openHands = Load("casting", [finishes[0], finishes[2], finishes[3], .. finishes[5..11]], out RenderResource spell);
        var gloveRig = engine.Animation.ReadJoints(spell);
        Spell = new(gloveRig);
        Action = new(gloveRig);
        equipment = [rifle, pistol, pick, shortArm, longArm, sword, gloves, openHands, openHands, sledge, openHands];
        ball = Load("practice-ball", [FinishRow(8, 0, false), FinishRow(9, 0, false), FinishRow(10, 0, false)], out _);
        bomb = Load("bomb",
            [FinishRow(0, 1.1f, false), FinishRow(1, 1.43f, false), FinishRow(2, .4f, false), FinishRow(3, .74f, false),
             FinishRow(8, 0, false), FinishRow(9, 0, false), FinishRow(10, 0, false)], out _);
        var rifleRig = engine.Animation.ReadJoints(carbine);
        support = new(rifleRig);
        Shot = new(rifleRig);
        Effects = Own(new ShotEffects(engine));
        Door = new(country, country.StartCottage());
        Material[] hardware = new Material[6];
        for (int i = 0; i < hardware.Length; i++) hardware[i] = FinishRow(i, 0, skinned: false);
        latch = Load("latch", hardware, out _);
        cast = [
            Dress("bruce", 1.07f, 1.64f, .34f, 1.635f),
            Dress("jelena", .28f, 1.90f, .12f, 1.559f),
            Dress("zuri", -.58f, 1.68f, -.15f, 1.491f)
        ];
        facts = new AppearanceFact[cast.Length + equipment.Length + 4];
        obstacles = new CharacterObstacle[cast.Length + Door.ObstacleCount];
        Place();
        country.Atmosphere.SetFieldStudy(true);
    }

    internal bool Help { get; private set; } = true;
    internal FieldItem Selected => kit.Selected;
    internal bool SelectedFirearm => kit.Selected is FieldItem.Pistol or FieldItem.Carbine or FieldItem.FlintPistol or FieldItem.FlintRifle;
    internal ReadOnlyMemory<CharacterObstacle> Obstacles => obstacles;

    private T Own<T>(T handle) where T : IDisposable
    {
        owned.Push(handle);
        return handle;
    }

    private RenderResource Open(string file, TextureColorSpace space = TextureColorSpace.Srgb)
    {
        if (file.EndsWith(".wgsl", StringComparison.Ordinal))
            return Own(engine.Graphics.OpenResource(new RenderResourceRequest(file, TextureFilter.NearestMipmapped, TextureWrap.Clamp, space)).Handle);
        using ContentReference source = engine.Content.OpenReference(new(file));
        return Own(engine.Graphics.OpenResourceFromContent(
            new RenderResourceContentRequest(source, TextureFilter.NearestMipmapped, TextureWrap.Clamp, space) { Deferred = true }).Handle);
    }

    // The order here is the GLB material order in scripts/atelier.
    private Material Finish(int kind, float roughness, RenderResourceReference texture = default, RenderResourceReference height = default) =>
        Own(engine.Graphics.CreateMaterial(new MaterialRequest(White, texture, roughness, White, Vector3.Zero, 0, true)
        {
            Shader = new MaterialShader(shader, new Vector4(kind, 0, 0, 0)) { TextureA = height, Skinned = true },
        }));

    private Appearance Load(string name, Material[] finishes, out RenderResource model)
    {
        using ContentReference source = engine.Content.OpenReference(new($"atelier/{name}.glb"));
        model = Own(engine.Animation.OpenAnimatedMeshFromContent(new(source) { Deferred = true }));
        Appearance look = Own(engine.Animation.CreateAnimatedMeshAppearance(new(model)));
        MeshMaterialBinding[] bindings = new MeshMaterialBinding[finishes.Length];
        for (int i = 0; i < finishes.Length; i++) bindings[i] = new((uint)i, finishes[i]);
        engine.Animation.UpdateAnimatedMeshMaterials(new(look, bindings));
        return look;
    }

    private Sitter Dress(string name, float across, float ahead, float yaw, float eyeHeight)
    {
        Material face = Finish(0, .8f, Open($"atelier/{name}-skin.png"));
        Material coat = Finish(2, .88f, Open($"atelier/{name}-cloth.png"), Open($"atelier/{name}-ridges.png", TextureColorSpace.Linear));
        Appearance look = Load(name, [face, Finish(1, .68f), coat, Finish(3, .64f), Finish(4, .38f), Finish(5, .34f)], out RenderResource model);
        ReadOnlySpan<AnimationMorphTarget> targets = engine.Animation.ReadMorphTargets(model).Span;
        int left = -1, right = -1;
        for (int i = 0; i < targets.Length; i++)
        {
            if (targets[i].Name == "blink_L") left = i;
            if (targets[i].Name == "blink_R") right = i;
        }
        return new Sitter(look, new Vector3(across, 0, ahead), yaw, eyeHeight, left, right, targets.Length);
    }

    internal Vector3 Centre => country.SpawnFeetAt(country.CottageSite) + new Vector3(.13f, 1.35f, 1.85f);

    private float Ground(Vector3 p)
    {
        Vector3 above = p + Vector3.UnitY * 2;
        SpatialHit earth = engine.Spatial.PickVoxel(new(country.CollisionSession, above, -Vector3.UnitY, 12));
        SpatialHit stone = engine.Spatial.PickVoxel(new(country.Cottage!.Session, above, -Vector3.UnitY, 12));
        float y = earth.Present ? earth.Point.Y : p.Y;
        if (stone.Present) y = MathF.Max(y, stone.Point.Y);
        return y;
    }

    // The flagstones are a second, finer voxel session. Probe under the soles,
    // since the centre of the stance can be a crack between two stones.
    internal void Place()
    {
        Vector3 path = country.SpawnFeetAt(country.CottageSite);
        for (int i = 0; i < cast.Length; i++)
        {
            Sitter person = cast[i];
            Vector3 at = path + person.Offset;
            Vector3 right = Vector3.Transform(Vector3.UnitX * .14f, person.Facing);
            Vector3 toes = Vector3.Transform(Vector3.UnitZ * .11f, person.Facing);
            at.Y = Math.Max(Math.Max(Ground(at + right), Ground(at - right)),
                Math.Max(Ground(at + toes + right), Ground(at + toes - right)));
            Transform pose = new(at, person.Facing, Vector3.One);
            ulong id = FirstId + (ulong)i;
            facts[i] = new(id, false, 0, pose, person.Look, true, RenderLayer.Scene);
            obstacles[i] = new(id, pose, new(-.22f, 0, -.15f), new(.22f, person.EyeHeight + .1f, .15f), true, Vector3.Zero, Vector3.Zero);
        }
        Door.Place(obstacles.AsSpan(cast.Length));
    }

    internal void AtStudy(PlayerBody player, FieldStudy study)
    {
        kit = new(study switch
        {
            FieldStudy.Reload => FieldItem.Pistol,
            FieldStudy.Sword => FieldItem.Sword,
            FieldStudy.Fists => FieldItem.Fists,
            FieldStudy.Spell => FieldItem.Spell,
            FieldStudy.Hands => FieldItem.Hands,
            FieldStudy.Pickaxe => FieldItem.Pickaxe,
            FieldStudy.Sledgehammer => FieldItem.Sledgehammer,
            FieldStudy.Bomb => FieldItem.Bomb,
            FieldStudy.FlintPistol => FieldItem.FlintPistol,
            FieldStudy.FlintRifle => FieldItem.FlintRifle,
            _ => FieldItem.Carbine
        });
        Reload.Reset();
        PistolShot.Reset();
        flintPistol.Reset();
        flintRifle.Reset();
        Shot.Reset();
        Effects.Reset();
        support.Bayonet.Reset();
        support.Melee.Reset();
        guarding = false;
        Fists.Reset();
        channelHeld = false;
        Spell.Reset();
        Spell.Select(CastHands.Both);
        throwHeld = false;
        Action.Reset();
        Ball.Reset();
        Sabre.Reset();
        Pick.Reset();
        Sledge.Reset();
        portrait = -1;
        Paused = false;
        player.PortraitFov = null;
        Door.Reset();
        Door.Place(obstacles.AsSpan(cast.Length));
        if (study != FieldStudy.Latch)
        {
            Vector3 at = country.SpawnFeetAt(country.CottageSite) + new Vector3(0, .45f, 4.45f);
            player.Place(at, 180, crouched: false);
            player.LookAt(Door.Handle + (study is FieldStudy.Reload or FieldStudy.FlintPistol or FieldStudy.Fists or FieldStudy.Spell
                ? new Vector3(-3.65f, .15f, 0) : new Vector3(-11.75f, .52f, 0)));
        }
        else
        {
            player.Place(Door.Approach, 180, onFloor: true, crouched: false);
            player.LookAt(Door.Handle + new Vector3(-.185f, .145f, 0));
        }
    }

    internal void Step(float delta, Vector3 feet)
    {
        if (!Paused) Advance(delta, feet);
    }

    private void Advance(float delta, Vector3 feet)
    {
        kit.StepGuard(delta, guarding && (!Busy || Fists.Active || Sabre.Active));
        Action.Step(delta, throwHeld);
        Ball.Step(delta);
        Spell.Step(delta, channelHeld);
        Fists.Step(delta);
        Shot.Step(delta);
        PistolShot.Step(delta);
        Flint?.Step(delta);
        Bayonet.Step(delta);
        Melee.Step(delta);
        Whip.Step(delta);
        Sabre.Step(delta);
        Pick.Step(delta);
        Sledge.Step(delta);
        Reload.Step(delta);
        Door.Step(delta, feet);
        obstacles[cast.Length] = Door.DoorObstacle();
    }

    private int Greet(Vector3 eyes, Vector3 forward)
    {
        int greet = -1;
        float facing = .88f;
        for (int i = 0; i < cast.Length; i++)
        {
            Vector3 toward = facts[i].Transform.Translation + Vector3.UnitY * (cast[i].EyeHeight - .1f) - eyes;
            float dot = Vector3.Dot(forward, Vector3.Normalize(toward));
            if (dot <= facing || toward.LengthSquared() >= 25) continue;
            greet = i;
            facing = dot;
        }
        return greet;
    }

    private void FramePortrait(PhysicalInputState keys, PlayerBody player, Vector3 eyes, bool aiming)
    {
        if (keys.Pressed(KeyboardControl.KeyI) || keys.Pressed(KeyboardControl.KeyR) || keys.Pressed(KeyboardControl.KeyX)
            || keys.Pressed(KeyboardControl.KeyZ) || aiming || player.Moving)
            portrait = -1;
        if (!Busy && keys.Pressed(KeyboardControl.KeyP))
        {
            portrait = portrait == cast.Length - 1 ? -1 : portrait + 1;
            Vector3 target = portrait < 0 ? Centre : facts[portrait].Transform.Translation + Vector3.UnitY * (cast[portrait].EyeHeight - .07f);
            Vector3 direction = target - eyes;
            player.Face(direction);
            // Keep roughly 57 cm in frame, including when the player has walked closer.
            player.PortraitFov = Math.Clamp(2 * MathF.Atan2(.285f, direction.Length()) * 180 / MathF.PI, 8, 75);
        }
        if (portrait < 0) player.PortraitFov = null;
    }

    internal void Present(PhysicalInputState keys, PlayerBody player, Vector3 eyes, double seconds, float delta,
        ReadOnlySpan<AppearanceFact> residents = default)
    {
        // Keep the valley's cloth and face sampling when the same outfit
        // moves onto the ice. Restore the field kit's grade on leaving.
        bool showFitting = !residents.IsEmpty;
        if (fitting != showFitting)
        {
            fitting = showFitting;
            country.Atmosphere.SetFieldStudy(!fitting);
        }
        bool aiming = keys.Held(PointerButton.Secondary) || keys.Held(KeyboardControl.KeyQ);
        FramePortrait(keys, player, eyes, aiming);
        if (keys.Pressed(KeyboardControl.KeyX)) kit.Cycle(1);
        if (keys.Pressed(KeyboardControl.KeyZ)) kit.Cycle(-1);
        if (keys.Pressed(KeyboardControl.KeyI)) kit.ToggleInspect();
        if (keys.Pressed(KeyboardControl.KeyR)) kit.ToggleSling();
        if (keys.Pressed(KeyboardControl.KeyH)) Help = !Help;
        bool unarmed = kit.Showing == FieldItem.Fists;
        bool handling = kit.Showing is FieldItem.Hands or FieldItem.Bomb;
        bool spell = kit.Showing == FieldItem.Spell;
        bool secondary = kit.Drawn && portrait < 0 &&
            (aiming || keys.Pressed(PointerButton.Secondary) || keys.Pressed(KeyboardControl.KeyQ));
        channelHeld = spell && secondary;
        throwHeld = handling && secondary;
        if (handling && !kit.Drawn) Action.Lower();
        if (spell || handling) aiming = false;
        guarding = !handling && !spell && portrait < 0 && (keys.Held(KeyboardControl.KeyG) || keys.Pressed(KeyboardControl.KeyG) || (unarmed && aiming));
        bool blocking = guarding || Guard > 0;
        if (blocking) aiming = false;
        if (keys.Pressed(KeyboardControl.KeyJ))
        {
            Paused = !Paused;
            heldAt = seconds;
        }
        if (Paused && keys.Pressed(KeyboardControl.KeyN))
        {
            const float frame = 1f / 30;
            Advance(frame, player.Feet);
            heldAt += frame;
        }

        bool reload = keys.Pressed(KeyboardControl.KeyK);
        bool cancelReload = reload || keys.Pressed(KeyboardControl.KeyI) || aiming;
        if (Reload.Active)
        {
            if (cancelReload || !kit.CanFireRevolver)
                Reload.Cancel();
        }
        else if (Shot.Reloading)
        {
            if (cancelReload || !kit.CanFire)
                Shot.CancelReload();
        }
        else if (Flint is { Reloading: true } reloadingFlint)
        {
            if (cancelReload || !kit.CanFireFlintlock)
                reloadingFlint.CancelReload();
        }
        else if (reload && !blocking && !Busy && kit.CanReload && !aiming && portrait < 0)
        {
            if (kit.CanFireRevolver) Reload.Begin();
            else if (kit.CanFire) Shot.BeginReload(Bayonet.Mounted);
            else if (kit.CanFireFlintlock) Flint!.BeginReload();
        }

        bool use = keys.Pressed(KeyboardControl.KeyE);
        bool ready = CarryingCarbine && !aiming;
        Vector3 forward = player.Gaze.Forward;
        int greet = -1;
        if (Door.Active)
        {
            if (use || !ready || !Door.InReach(eyes, forward, following: true)) Door.Cancel();
        }
        else if (use && !handling && !blocking && !Busy && !(ready && Door.Begin(eyes, forward)))
            greet = Greet(eyes, forward);

        bool primary = keys.Pressed(PointerButton.Primary) || keys.Pressed(KeyboardControl.KeyU);
        bool melee = keys.Pressed(PointerButton.Middle) || keys.Pressed(KeyboardControl.Enter);
        if (!unarmed || !kit.Drawn) Fists.ClearQueue();
        else if (portrait < 0 && (primary || melee)) Fists.Begin(hook: melee);
        if (!kit.CanSwing) Sabre.ClearQueue();
        else if (portrait < 0 && (primary || melee)) Sabre.Begin(thrust: melee);
        if (kit.CanPick && !blocking && portrait < 0)
            Pick.Input(primary, keys.Held(PointerButton.Primary) || keys.Held(KeyboardControl.KeyU));
        else Pick.StopRepeating();
        if (kit.CanSledge && !blocking && portrait < 0)
        {
            if (melee) Sledge.Begin(SledgeStroke.Sweep);
            else Sledge.Input(primary, keys.Held(PointerButton.Primary) || keys.Held(KeyboardControl.KeyU));
        }
        else Sledge.StopRepeating();
        if (!Busy && !blocking && portrait < 0)
        {
            if (handling && kit.Drawn)
            {
                if (kit.Showing == FieldItem.Bomb)
                {
                    if (primary || melee || throwHeld)
                    {
                        Ball.Reset();
                        Action.Begin(HandMotion.Throw, throwHeld);
                    }
                }
                else
                {
                    if (keys.Pressed(KeyboardControl.KeyO)) Action.Swap();
                    if (melee || throwHeld)
                    {
                        Ball.Reset();
                        Action.Begin(HandMotion.Throw, throwHeld);
                    }
                    else if (use || primary) Action.Begin(HandMotion.Use);
                }
            }
            else if (spell && kit.Drawn)
            {
                if (keys.Pressed(KeyboardControl.KeyO))
                    Spell.Select(Spell.Hands switch
                    {
                        CastHands.Both => CastHands.Left,
                        CastHands.Left => CastHands.Right,
                        _ => CastHands.Both
                    });
                if (channelHeld) Spell.Begin(CastMotion.Channel);
                else if (primary || melee) Spell.Begin(melee ? CastMotion.Long : CastMotion.Quick);
            }
            else if (kit.CanUseRifle && keys.Pressed(KeyboardControl.KeyO)) Bayonet.Begin();
            else if (melee && kit.CanUseRifle) Melee.Begin(Bayonet.Mounted);
            else if (melee && kit.CanWhip) Whip.Begin();
            else if (primary && kit.CanFireRevolver) PistolShot.Begin();
            else if (primary && kit.CanFireFlintlock) Flint!.Begin();
            else if (primary && kit.CanFire) Shot.Begin(Bayonet.Mounted);
        }

        // Keep both hands on their current contacts until the action finishes.
        Transform carry = kit.Pose(Busy ? 0 : delta, Paused ? heldAt : seconds, player.Moving, aiming && !Busy, Bayonet.Mounted);
        Transform hold = Shot.Active ? Shot.Hold(carry, kit.ThumbRoll) : carry;
        if (PistolShot.Active) hold = PistolShot.Hold(carry, kit.ThumbRoll);
        if (Flint is { Active: true } firing) hold = firing.Hold(carry, kit.ThumbRoll);
        if (Bayonet.Active) hold = Bayonet.Hold(carry);
        if (Melee.Active) hold = Melee.Hold(carry);
        if (Whip.Active) hold = Whip.Hold(carry);
        if (Sabre.Active) hold = Sabre.Hold(carry);
        if (Pick.Active) hold = Pick.Hold(carry);
        if (Sledge.Active) hold = Sledge.Hold(carry);
        if (Action.Active) hold = Action.Hold(carry);
        if (Door.Active) hold = SupportHand.Lower(hold, Door);
        if (Reload.Active) hold = Reload.Hold(hold);

        // A pistol has its own right hand. Only draw the left half of
        // the boxing rig with it, independently of the gun's local frame.
        bool offHand = Guard > 0 && kit.Showing is FieldItem.Pistol or FieldItem.FlintPistol;
        Transform gloves = offHand ? new(Vector3.Zero, Quaternion.Identity, Vector3.One) : hold;
        for (int i = 0; i < equipment.Length; i++)
        {
            bool visible = (int)kit.Showing == i && kit.Visible && portrait < 0;
            int slot = cast.Length + i;
            bool fists = i == (int)FieldItem.Fists;
            if (fists && offHand && portrait < 0) visible = true;
            if (fitting) visible = false;
            facts[slot] = new(FirstId + (ulong)slot, false, 0, fists ? gloves : hold, equipment[i], visible, RenderLayer.Viewmodel, ShadowCasting.None);
        }
        if (Action.Releasing)
        {
            Ball.Launch(Action.Prop(hold), eyes, player.Gaze.Forward, player.ViewFov, Action.Time - HandAction.Release, player.HandFov);
            Action.Presented();
        }
        bool isBomb = kit.Showing == FieldItem.Bomb;
        bool holdBomb = isBomb && kit.Visible && portrait < 0 && (!Action.Active || Action.Carrying);
        Transform prop = Ball.Flying ? Ball.Pose() : (Action.ShowProp || holdBomb) ? Action.Prop(hold, carryingIdle: isBomb && !Action.Active) : hold;
        facts[^4] = new(FirstId + (ulong)(facts.Length - 4), false, 0, prop, isBomb ? bomb : ball, Ball.Flying || Action.ShowProp || holdBomb,
            Ball.Flying ? RenderLayer.Scene : RenderLayer.Viewmodel, ShadowCasting.None);
        facts[^3] = new(FirstId + (ulong)(facts.Length - 3), false, 0, hold, loader, Reload.ShowLoader, RenderLayer.Viewmodel, ShadowCasting.None);
        facts[^2] = new(ChaosCottage.DoorId, false, 0, Door.Leaf, country.Cottage!.FrontDoor, true, RenderLayer.Scene);
        facts[^1] = new(ChaosCottage.DoorId + 1, false, 0, Door.Lever, latch, true, RenderLayer.Scene);
        ReadOnlySpan<AppearanceFact> scene = facts;
        if (fitting)
        {
            int total = facts.Length + residents.Length;
            if (withResidents.Length < total) withResidents = new AppearanceFact[total];
            facts.CopyTo(withResidents, 0);
            residents.CopyTo(withResidents.AsSpan(facts.Length));
            scene = withResidents.AsSpan(0, total);
        }
        engine.Graphics.PublishSnapshot(country.WithScenery(scene, seconds));
        hands ??= engine.Animation.CreateInstance(new(equipment[0], facts[cast.Length].ObjectId));
        if (kit.Showing == FieldItem.Hands)
        {
            const int slot = (int)FieldItem.Hands;
            freeHand ??= engine.Animation.CreateInstance(new(equipment[slot], facts[cast.Length + slot].ObjectId));
            engine.Animation.SetPose(new(freeHand, default, Action.Pose(hold)));
        }
        if (kit.Showing == FieldItem.Bomb)
        {
            const int slot = (int)FieldItem.Bomb;
            bombHand ??= engine.Animation.CreateInstance(new(equipment[slot], facts[cast.Length + slot].ObjectId));
            engine.Animation.SetPose(new(bombHand, default, Action.Pose(hold, carryingIdle: !Action.Active)));
        }
        if (kit.Showing == FieldItem.Spell)
        {
            const int slot = (int)FieldItem.Spell;
            casting ??= engine.Animation.CreateInstance(new(equipment[slot], facts[cast.Length + slot].ObjectId));
            engine.Animation.SetPose(new(casting, default, Spell.Pose(hold)));
            engine.Animation.SetInstanceParameter(new(casting, Spell.Light));
        }
        if (kit.Showing == FieldItem.Fists || offHand)
        {
            const int slot = (int)FieldItem.Fists;
            boxing ??= engine.Animation.CreateInstance(new(equipment[slot], facts[cast.Length + slot].ObjectId));
            engine.Animation.SetPose(new(boxing, default, Fists.Pose(gloves, Guard, offHand)));
        }
        if (Shot.Discharge)
        {
            Effects.Fire(hands, carry, eyes, player, seconds, FieldItem.Carbine);
            Shot.Presented();
        }
        if (kit.Showing == FieldItem.Carbine)
        {
            var pose = support.Pose(hold, kit.ThumbRoll, Door, eyes, player.Gaze.Forward, player.ViewFov, Shot, Guard, handFov: player.HandFov);
            if (!pose.IsEmpty) engine.Animation.SetPose(new(hands, default, pose));
        }
        if (Flint is { } flint)
        {
            int slot = (int)kit.Showing;
            ref var grip = ref (flint.Pistol ? ref flintGrip : ref flintStock);
            grip ??= engine.Animation.CreateInstance(new(equipment[slot], facts[cast.Length + slot].ObjectId));
            engine.Animation.SetPose(new(grip, default, flint.Pose(hold, kit.ThumbRoll, Guard)));
            if (flint.Sparks || flint.PanFlash)
                Effects.Pan(grip, carry, eyes, player, seconds, flint);
            if (flint.Discharge) Effects.Fire(grip, carry, eyes, player, seconds, kit.Showing);
            flint.Presented();
        }
        if (Sabre.Active || restoreSword)
        {
            const int sword = (int)FieldItem.Sword;
            swordArm ??= engine.Animation.CreateInstance(new(equipment[sword], facts[cast.Length + sword].ObjectId));
            engine.Animation.SetPose(new(swordArm, default, Sabre.Pose(hold)));
            restoreSword = Sabre.Active;
        }
        if (restorePick || Pick.Active || (kit.Showing == FieldItem.Pickaxe && (pickArms is null || Guard > 0)))
        {
            const int pick = (int)FieldItem.Pickaxe;
            pickArms ??= engine.Animation.CreateInstance(new(equipment[pick], facts[cast.Length + pick].ObjectId));
            engine.Animation.SetPose(new(pickArms, default, Pick.Pose(hold, Guard)));
            restorePick = Pick.Active || (kit.Showing == FieldItem.Pickaxe && Guard > 0);
        }
        if (restoreSledge || Sledge.Active || (kit.Showing == FieldItem.Sledgehammer && (sledgeArms is null || Guard > 0)))
        {
            const int sl = (int)FieldItem.Sledgehammer;
            sledgeArms ??= engine.Animation.CreateInstance(new(equipment[sl], facts[cast.Length + sl].ObjectId));
            engine.Animation.SetPose(new(sledgeArms, default, Sledge.Pose(hold, Guard)));
            restoreSledge = Sledge.Active || (kit.Showing == FieldItem.Sledgehammer && Guard > 0);
        }
        if (Reload.Active || PistolShot.Active || PistolShot.Whip.Active || PistolShot.Discharge || restorePistol)
        {
            const int pistol = (int)FieldItem.Pistol;
            pistolGrip ??= engine.Animation.CreateInstance(new(equipment[pistol], facts[cast.Length + pistol].ObjectId));
            if (PistolShot.Discharge)
            {
                Effects.Fire(pistolGrip, carry, eyes, player, seconds, FieldItem.Pistol);
                PistolShot.Presented();
            }
            if (PistolShot.Whip.Active)
                engine.Animation.SetPose(new(pistolGrip, default, PistolShot.WhipPose(hold)));
            else if (PistolShot.Active)
                engine.Animation.SetPose(new(pistolGrip, default, PistolShot.Pose()));
            else
            {
                Reload.Pose(hold);
                engine.Animation.SetPose(new(pistolGrip, default, Reload.Gun));
            }
            if (Reload.ShowLoader)
            {
                loadHand ??= engine.Animation.CreateInstance(new(loader, facts[^3].ObjectId));
                engine.Animation.SetPose(new(loadHand, default, Reload.Left));
            }
            restorePistol = Reload.Active || PistolShot.Active || PistolShot.Whip.Active;
        }
        Effects.Present(hold, seconds);
        Animate(greet, seconds);
    }

    private void Animate(int greet, double seconds)
    {
        for (int i = 0; i < cast.Length; i++)
        {
            Sitter person = cast[i];
            bool first = person.Pose is null;
            person.Pose ??= engine.Animation.CreateInstance(new(person.Look, facts[i].ObjectId));
            bool waving = greet == i;
            if (first || waving || (person.WavingUntil > 0 && seconds >= person.WavingUntil))
            {
                person.WavingUntil = waving ? seconds + 3 : 0;
                engine.Animation.SetPlayback(new(person.Pose, AnimationPlaybackKind.Play, waving ? "Wave" : "Standing-Idle",
                    AnimationLoopMode.Repeat, 1, 1, true, first ? 0 : .18f, false, waving ? 0 : i * .29f));
            }
            if (person.Left >= 0 && person.Right >= 0)
            {
                float close = Math.Max(0, 1 - MathF.Abs((float)((seconds + i * .84) % (3.9 + i * .42)) - .11f) * 10);
                if (close == person.Weights[person.Left]) continue;
                person.Weights[person.Left] = person.Weights[person.Right] = close;
                engine.Animation.SetMorphWeights(new(person.Pose, person.Weights));
            }
        }
    }

    public void Dispose()
    {
        foreach (Sitter person in cast) person.Pose?.Dispose();
        hands?.Dispose();
        boxing?.Dispose();
        casting?.Dispose();
        freeHand?.Dispose();
        bombHand?.Dispose();
        pistolGrip?.Dispose();
        flintGrip?.Dispose();
        flintStock?.Dispose();
        loadHand?.Dispose();
        swordArm?.Dispose();
        pickArms?.Dispose();
        sledgeArms?.Dispose();
        engine.Graphics.PublishSnapshot([]);
        country.Atmosphere.SetFieldStudy(false);
        while (owned.TryPop(out IDisposable? resource)) resource.Dispose();
    }
}
