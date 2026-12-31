using System.Numerics;
using Chaos.Field;
using Chaos.Player;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Holding;

namespace Chaos.Range;

/// <summary>
/// Renders and animates the player's held <see cref="FieldKit"/> weapon anywhere in the country
/// (Redgate, Firing Range, valley road, Northbank) using the exact same weapon models, poses, and
/// powder/spark effects as <see cref="CottageParty"/>, driven in lockstep with <see cref="ChaosArmory"/>
/// and <see cref="ChaosWorld.Strikes"/>. Falls back silently when <c>atelier/*.glb</c> content is absent
/// in headless tests.
/// </summary>
internal sealed class ChaosCountryArms : IDisposable
{
    private const ulong FirstId = 95_000;
    private static readonly Color White = new(1, 1, 1, 1);

    private readonly IEngineContext engine;
    private readonly Stack<IDisposable> owned = [];
    private readonly Appearance[] equipment = [];
    private readonly Appearance? loader;
    private readonly Appearance? bombProp;
    private readonly SupportHand? support;
    private readonly CarbineShot? carbineShot;
    private readonly RevolverReload? revolverReload;
    private readonly RevolverShot? revolverShot;
    private readonly FlintlockShot? flintPistol;
    private readonly FlintlockShot? flintRifle;
    private readonly Sabre? sabre;
    private readonly PickaxeSwing? pick;
    private readonly SledgehammerSwing? sledge;
    private readonly HandAction? handAction;
    internal SpellCast? Casting { get; }
    internal Vector3? ChannelPoint { get; private set; }
    private AnimationInstance? castingHands;
    private readonly Fists? fists;
    private readonly ShotEffects? effects;
    private readonly AppearanceFact[] factBuffer = new AppearanceFact[24];
    private readonly List<Transform> bombPoses = [];

    private readonly FieldKit kit = new();
    private AnimationInstance? hands, pistolGrip, loadHand, swordArm, pickArms, sledgeArms, freeHand, flintGrip, flintStock, boxing;
    private string? activeReloadWeapon;
    private bool restorePistol, restoreSword, restorePick, restoreSledge;
    private bool disposed;

    internal ChaosCountryArms(IEngineContext engine, bool warnWhenMissing = false, Action<string>? onWarning = null)
    {
        this.engine = engine;
        bool loadedAny = false;
        try
        {
            RenderResource steel = Open("shaders/carbine.wgsl");
            loadedAny = true;
            RenderResource ramps = Open("atelier/carbine-ramps.png");
            Material FinishRow(int i, float wear, bool skinned) =>
                Own(engine.Graphics.CreateMaterial(new MaterialRequest(White, default, i < 4 ? .36f : .73f, White, Vector3.Zero, 0, true)
                {
                    Shader = new MaterialShader(steel, new Vector4(i, wear, 0, 0)) { TextureA = ramps, Skinned = skinned },
                }));

            Material[] finishes = new Material[12];
            for (int i = 0; i < finishes.Length; i++) finishes[i] = FinishRow(i, 0, skinned: true);
            Appearance rifle = Load("carbine", finishes, out RenderResource carbine);

            for (int i = 0; i < 4; i++) finishes[i] = FinishRow(i, .74f, skinned: true);
            Appearance pistol = Load("pistol", finishes, out RenderResource revolver);
            loader = Load("loader", finishes, out RenderResource charge);
            var pistolRig = engine.Animation.ReadJoints(revolver);
            revolverReload = new(pistolRig, engine.Animation.ReadJoints(charge));
            revolverShot = new(pistolRig, revolverReload.Drum);

            Appearance sword = Load("sword", finishes, out RenderResource sabreModel);
            sabre = new(engine.Animation.ReadJoints(sabreModel));

            Appearance shortArm = Load("flint-pistol", finishes, out RenderResource shortModel);
            Appearance longArm = Load("flint-rifle", finishes, out RenderResource longModel);
            flintPistol = new(engine.Animation.ReadJoints(shortModel), pistol: true);
            flintRifle = new(engine.Animation.ReadJoints(longModel), pistol: false);

            for (int i = 0; i < 2; i++) finishes[i] = FinishRow(i, 1.43f, skinned: true);
            Appearance pickLook = Load("pickaxe", finishes, out RenderResource pickaxe);
            pick = new(engine.Animation.ReadJoints(pickaxe));

            Appearance sledgeLook = Load("sledgehammer", finishes, out RenderResource sledgeModel);
            sledge = new(engine.Animation.ReadJoints(sledgeModel));

            Appearance gloves = Load("fists", [finishes[2], finishes[3], .. finishes[5..11]], out RenderResource fistsModel);
            fists = new(engine.Animation.ReadJoints(fistsModel));

            Appearance openHands = Load("casting", [finishes[0], finishes[2], finishes[3], .. finishes[5..11]], out RenderResource castModel);
            var gloveRig = engine.Animation.ReadJoints(castModel);
            handAction = new(gloveRig);
            Casting = new(gloveRig);

            bombProp = Load("bomb",
                [FinishRow(0, 1.1f, false), FinishRow(1, 1.43f, false), FinishRow(2, .4f, false), FinishRow(3, .74f, false),
                 FinishRow(8, 0, false), FinishRow(9, 0, false), FinishRow(10, 0, false)],
                out _);

            equipment = [rifle, pistol, pickLook, shortArm, longArm, sword, gloves, openHands, openHands, sledgeLook, openHands];
            var rifleRig = engine.Animation.ReadJoints(carbine);
            support = new(rifleRig);
            carbineShot = new(rifleRig);
            effects = Own(new ShotEffects(engine));
            HasVisuals = true;
        }
        catch (Exception ex)
        {
            DisposeOwned();
            HasVisuals = false;
            LoadWarning = $"First-person weapon models unavailable: {ex.Message}";
            if (loadedAny || warnWhenMissing)
            {
                Console.Error.WriteLine($"[ChaosCountryArms] {LoadWarning}");
                onWarning?.Invoke(LoadWarning);
            }
        }
    }

    internal BallEffects? Ball => effects?.Ball;
    internal float AimShare => HasVisuals ? kit.ThumbRoll : 0f;
    internal bool HasVisuals { get; }
    internal string? LoadWarning { get; }
    internal bool CarbineFiring => carbineShot?.Firing == true;
    internal bool CarbineReloading => carbineShot?.Reloading == true;
    internal bool CarbineCancellingReload => carbineShot?.CancellingReload == true;
    internal bool CarbineSpent => carbineShot?.Spent == true;
    internal bool FlintPistolFiring => flintPistol?.Firing == true;
    internal bool FlintPistolReloading => flintPistol?.Reloading == true;
    internal bool FlintPistolCancellingReload => flintPistol?.CancellingReload == true;
    internal bool FlintPistolSpent => flintPistol?.Spent == true;
    internal bool FlintRifleFiring => flintRifle?.Firing == true;
    internal bool FlintRifleReloading => flintRifle?.Reloading == true;
    internal bool FlintRifleCancellingReload => flintRifle?.CancellingReload == true;
    internal bool FlintRifleSpent => flintRifle?.Spent == true;
    internal bool RevolverReloading => revolverReload?.Active == true && !revolverReload.Cancelling;
    internal bool RevolverCancellingReload => revolverReload?.Cancelling == true;
    internal bool SledgeActive => sledge?.Active == true;
    internal bool BombThrowActive => handAction?.Active == true;

    internal void FuseSpark(Vector3 at, Vector3 dir) => effects?.FuseSpark(at, dir);
    internal void Detonate(BombDetonation blast) => effects?.Detonate(blast);
    internal void CannonVent(CannonVentEvent vent) => effects?.CannonVent(vent);
    internal void CannonFire(CannonFireEvent fire) => effects?.CannonFire(fire);
    internal void CannonTrail(Vector3 at, Vector3 backDir, bool isShell) => effects?.CannonTrail(at, backDir, isShell);
    internal void CannonImpact(CannonProjectileImpact impact) => effects?.CannonImpact(impact);
    internal void CannonDeckThump(Vector3 at, float scale) => effects?.CannonDeckThump(at, scale);

    private FlintlockShot? ActiveFlint => kit.Showing switch
    {
        FieldItem.FlintPistol => flintPistol,
        FieldItem.FlintRifle => flintRifle,
        _ => null,
    };

    private RifleBayonet? ActiveBayonet => ActiveFlint?.Rifle?.Bayonet ?? support?.Bayonet;
    private RifleMelee? ActiveMelee => ActiveFlint?.Rifle?.Melee ?? support?.Melee;
    private PistolWhip? ActiveWhip => ActiveFlint?.Whip ?? revolverShot?.Whip;

    internal bool Busy => HasVisuals && (
        revolverReload!.Active || revolverShot!.Active || carbineShot!.Active ||
        ActiveBayonet!.Active || ActiveMelee!.Active || ActiveWhip!.Active ||
        fists!.Active || sabre!.Active || pick!.Active || sledge!.Active || handAction!.Active || ActiveFlint?.Active == true);

    internal void ShiftOrigin(Vector3 delta) => effects?.Shift(delta);

    internal FieldItem Showing => kit.Showing;
    private float castLift;
    private bool CastingAlongside => castLift > 0 && kit.Showing != FieldItem.Spell;
    private bool LendsStock => OffHandCasting && kit.Showing is FieldItem.Carbine or FieldItem.FlintRifle;
    private bool OffHandCasting => CastingAlongside && Casting?.Hands == CastHands.Left;

    internal bool LoaderVisible => !CastingAlongside && kit.Showing == FieldItem.Pistol && revolverReload?.ShowLoader == true;
    internal bool BladeVisible => ActiveBayonet?.Mounted == true;
    internal RevolverReload? Revolver => revolverReload;
    internal float CarbineTime => carbineShot?.Time ?? 0;

    internal void SyncFromArmory(ChaosArmory armory)
    {
        if (!HasVisuals) return;
        HeldSample grip = armory.Grips.Sample(Hands.Right);
        FieldItem showing = ItemFromName(grip.Shown ?? "fists");
        if (showing != kit.Showing)
        {
            // The old grip is below the frame. No attachment or loader
            // should follow the new weapon back up.
            StopActions();
        }
        kit.FollowDraw(ItemFromName(grip.Requested ?? "fists"), showing, grip.Lowered);
        if (!support!.Bayonet.Active) support.Bayonet.SetMounted(armory.CarbineBayonet);
        if (!flintRifle!.Rifle!.Bayonet.Active) flintRifle.Rifle.Bayonet.SetMounted(armory.FlintRifleBayonet);

        GunReload? current = armory.InReloadPose ? armory.CurrentReload : null;
        if (activeReloadWeapon is { } prior && prior != current?.Weapon)
        {
            bool interrupted = armory.ReloadFor(prior) is not null;
            activeReloadWeapon = null;
            if (interrupted) CancelReload();
            else
            {
                carbineShot!.AbortReload();
                flintPistol!.AbortReload();
                flintRifle.AbortReload();
                revolverReload!.Reset();
                restorePistol = true;
            }
        }

        if (!revolverShot!.Active)
            restorePistol |= revolverReload!.Drum.Sync(armory.RevolverRounds, armory.Cases, armory.Chamber);
        if (current is { } work)
        {
            activeReloadWeapon = work.Weapon;
            switch (work.Weapon)
            {
                case WeaponIds.Carbine:
                    support.Bayonet.SetMounted(armory.CarbineBayonet);
                    carbineShot!.FollowReload(work, armory.CarbineBayonet, grip.Regrip);
                    break;
                case WeaponIds.Revolver:
                    revolverReload!.Follow(work, armory.ReserveRevolver, grip.Regrip);
                    break;
                case WeaponIds.FlintPistol:
                    flintPistol!.FollowReload(work, grip.Regrip);
                    break;
                case WeaponIds.FlintRifle:
                    flintRifle.Rifle.Bayonet.SetMounted(armory.FlintRifleBayonet);
                    flintRifle.FollowReload(work, grip.Regrip);
                    break;
            }
        }

        static bool Primed(GunReload? work) => work?.Stage is ReloadStage.Cock or ReloadStage.Recover;
        carbineShot!.SetSpent(!armory.CarbineLoaded, Primed(armory.ReloadFor(WeaponIds.Carbine)));
        flintPistol!.SetSpent(!armory.FlintPistolLoaded, Primed(armory.ReloadFor(WeaponIds.FlintPistol)));
        flintRifle.SetSpent(!armory.FlintRifleLoaded, Primed(armory.ReloadFor(WeaponIds.FlintRifle)));
    }

    private void StopActions()
    {
        activeReloadWeapon = null;
        carbineShot!.Reset();
        support!.Bayonet.Reset();
        support.Melee.Reset();
        revolverShot!.Reset();
        revolverReload!.Reset();
        flintPistol!.Reset();
        flintRifle!.Reset();
        sabre!.Reset();
        fists!.Reset();
        pick!.Reset();
        sledge!.Reset();
        handAction!.Reset();
        Casting!.Reset();
        castLift = 0;
        restorePistol = restorePick = restoreSword = restoreSledge = true;
    }

    internal void TriggerAttack(string deed, ChaosArmory armory, float smokeScale)
    {
        if (!HasVisuals) return;
        SyncFromArmory(armory);
        if (!kit.Drawn) return;
        if (deed is WeaponIds.Carbine or WeaponIds.Revolver or WeaponIds.FlintPistol or WeaponIds.FlintRifle)
        {
            effects!.SmokeScale = smokeScale;
            effects.Ball.Begin();
        }
        if (ActiveBayonet!.Active)
            ActiveBayonet.SetMounted(kit.Showing == FieldItem.FlintRifle ? armory.FlintRifleBayonet : armory.CarbineBayonet);
        switch (deed)
        {
            case WeaponIds.Carbine:
                carbineShot!.AbortReload();
                carbineShot.Begin(armory.CarbineBayonet);
                break;
            case WeaponIds.CarbineBayonet:
                carbineShot!.AbortReload();
                support!.Melee.Begin(mounted: true);
                break;
            case WeaponIds.CarbineStock:
                carbineShot!.AbortReload();
                support!.Melee.Begin(mounted: false);
                break;
            case WeaponIds.Revolver:
                // Start the visual stroke on the previous chamber. The
                // accepted attack has already turned the armory's cylinder.
                revolverReload!.Reset();
                revolverShot!.Reset();
                revolverReload.Drum.Sync(armory.RevolverRounds + 1, armory.Cases,
                    (armory.Chamber + RevolverCylinder.Capacity - 1) % RevolverCylinder.Capacity);
                revolverShot.Begin();
                break;
            case WeaponIds.RevolverWhip:
                revolverReload!.Reset();
                revolverShot!.Whip.Begin();
                break;
            case WeaponIds.FlintPistol:
                flintPistol!.AbortReload();
                flintPistol.Begin();
                break;
            case WeaponIds.FlintPistolWhip:
                flintPistol!.AbortReload();
                flintPistol.Whip!.Begin();
                break;
            case WeaponIds.FlintRifle:
                flintRifle!.AbortReload();
                flintRifle.Begin();
                break;
            case WeaponIds.FlintRifleBayonet:
                flintRifle!.AbortReload();
                flintRifle.Rifle!.Melee.Begin(mounted: true);
                break;
            case WeaponIds.FlintRifleStock:
                flintRifle!.AbortReload();
                flintRifle.Rifle!.Melee.Begin(mounted: false);
                break;
            case WeaponIds.SabreForehand:
                sabre!.Begin(SwordStroke.Forehand);
                break;
            case WeaponIds.SabreBackhand:
                sabre!.Begin(SwordStroke.Backhand);
                break;
            case WeaponIds.SabreThrust:
                sabre!.Begin(SwordStroke.Thrust);
                break;
            case WeaponIds.Pickaxe:
                pick!.Input(press: true, hold: false);
                break;
            case WeaponIds.Sledgehammer:
                sledge!.Begin(SledgeStroke.Overhead);
                break;
            case WeaponIds.SledgehammerSweep:
                sledge!.Begin(SledgeStroke.Sweep);
                break;
            case WeaponIds.BombThrow:
            case WeaponIds.BombLob:
                handAction!.Reset();
                handAction.Begin(HandMotion.Throw);
                break;
            case WeaponIds.FistJab:
                fists!.Begin(Punch.Jab);
                break;
            case WeaponIds.FistCross:
                fists!.Begin(Punch.Cross);
                break;
            case WeaponIds.FistHook:
                fists!.Begin(Punch.Hook);
                break;
        }
    }

    private void CancelReload()
    {
        carbineShot!.CancelReload();
        flintPistol!.CancelReload();
        flintRifle!.CancelReload();
        revolverReload!.Cancel(force: true);
    }

    internal void TriggerBayonet()
    {
        if (!HasVisuals) return;
        if (!kit.Drawn || Busy) return;
        ActiveBayonet?.Begin();
    }

    internal void Step(float seconds, ChaosArmory armory, bool hidden, PlayerCasting? casting = null, Doing? doing = null)
    {
        if (!HasVisuals || disposed) return;
        carbineShot!.Step(seconds);
        revolverShot!.Step(seconds);
        flintPistol!.Step(seconds);
        flintRifle!.Step(seconds);
        support!.Bayonet.Step(seconds);
        support.Melee.Step(seconds);
        flintRifle.Rifle!.Bayonet.Step(seconds);
        flintRifle.Rifle.Melee.Step(seconds);
        revolverShot.Whip.Step(seconds);
        flintPistol.Whip!.Step(seconds);
        sabre!.Step(seconds);
        pick!.Step(seconds);
        sledge!.Step(seconds);
        handAction!.Step(seconds, held: false);
        handAction.Presented();
        fists!.Step(seconds);
        revolverReload!.Step(seconds);
        SyncFromArmory(armory);
        castLift = 0;
        if (casting is not null && doing is not null)
        {
            HandState hand = PlayerCasting.SpellHand(doing);
            if (kit.Showing == FieldItem.Spell || casting.Occupied || Casting!.Active)
                Casting!.Follow(casting, hand, seconds);
            if (Casting!.Active && kit.Showing != FieldItem.Spell)
            {
                // Sample the real warning and recovery. The view never
                // adds a second delay before the support hand returns.
                HeldSample grip = armory.Grips.Sample(Hands.Right, doing);
                castLift = grip.Support == SupportState.Returning && Casting.Hands == CastHands.Left
                    ? 1 - grip.SupportShare
                    : hand.Is == DoingIs.Recovery ? Math.Clamp(hand.Until / .16f, 0, 1)
                    : hand.Ready is not null || hand.IsRelease ? 1 : Math.Clamp(hand.Into / .14f, 0, 1);
            }
        }
        if (hidden)
        {
            // A muzzle flash that happened off camera cannot be delivered
            // when the player lands or turns the model back on.
            carbineShot.Presented();
            revolverShot.Presented();
            flintPistol.Presented();
            flintRifle.Presented();
        }
    }

    internal ReadOnlySpan<AppearanceFact> BuildFacts(
        ChaosArmory armory,
        PhysicalInputState keys,
        PlayerBody player,
        Vector3 eyes,
        double seconds,
        float delta,
        bool flying,
        float guardHeight = 0f,
        bool hideViewmodel = false,
        ThrownBombs? bombs = null,
        HandOffset rightMotion = default,
        HandOffset leftMotion = default)
    {
        ChannelPoint = null;
        if (!HasVisuals || disposed) return [];
        SyncFromArmory(armory);

        int count = 0;
        if (!flying && !hideViewmodel)
        {
            bool aiming = keys.Held(PointerButton.Secondary) && !CastingAlongside;
            bool raisePose = (aiming || guardHeight > 0.05f) && kit.Showing is not (FieldItem.Bomb or FieldItem.Spell);
            bool mounted = kit.Showing == FieldItem.FlintRifle ? armory.FlintRifleBayonet : armory.CarbineBayonet;
            Transform carry = kit.Pose(Busy ? 0 : delta, seconds, player.Walking, raisePose && !Busy, mounted, advanceDraw: false, guardHeight: guardHeight, includeSway: false);
            Transform hold = carbineShot!.Active ? carbineShot.Hold(carry, kit.ThumbRoll) : carry;
            if (revolverShot!.Active) hold = revolverShot.Hold(carry, kit.ThumbRoll);
            if (ActiveFlint is { Active: true } firing) hold = firing.Hold(carry, kit.ThumbRoll);
            if (ActiveBayonet!.Active) hold = ActiveBayonet.Hold(carry);
            if (ActiveMelee!.Active) hold = ActiveMelee.Hold(carry);
            if (ActiveWhip!.Active) hold = ActiveWhip.Hold(carry);
            if (sabre!.Active) hold = sabre.Hold(carry);
            else if (kit.Showing == FieldItem.Sword && guardHeight > 0.001f)
            {
                // Raise and angle the sabre blade into a diagonal ward without the sleeve obscuring the opponent.
                float g = Math.Clamp(guardHeight, 0f, 1f);
                Vector3 guardOffset = new(-0.12f * g, -0.03f * g, -0.04f * g);
                Quaternion guardTilt = Quaternion.CreateFromYawPitchRoll(0.14f * g, -0.08f * g, 0.58f * g);
                hold = new Transform(
                    hold.Translation + Vector3.Transform(guardOffset, hold.Rotation),
                    hold.Rotation * guardTilt,
                    hold.Scale);
            }
            if (pick!.Active) hold = pick.Hold(carry);
            if (sledge!.Active) hold = sledge.Hold(carry);
            if (handAction!.Active) hold = handAction.Hold(carry);
            if (revolverReload!.Active) hold = revolverReload.Hold(hold);

            if (kit.Visible)
            {
                // Solve contacts in the undisturbed frame. Apply draw and shared BodyMotion
                // once to all of its meshes and to the effect sockets; sights stay steady at aim == 1.
                HandOffset primaryMotion = kit.Showing == FieldItem.Spell && Casting?.Hands == CastHands.Left
                    ? leftMotion
                    : rightMotion;
                Transform root = kit.ApplyDraw(ChaosBodyMotion.ApplyHandOffset(hold, in primaryMotion, kit.ThumbRoll));
                Transform release = kit.ApplyDraw(ChaosBodyMotion.ApplyHandOffset(carry, in primaryMotion, kit.ThumbRoll));
                int slot = (int)kit.Showing;
                if (slot >= 0 && slot < equipment.Length)
                {
                    ulong weaponObjectId = FirstId + (ulong)slot;
                    if (CastingAlongside)
                    {
                        float drop = LendsStock ? .068f : OffHandCasting ? 0 : .72f;
                        hold = hold with { Translation = hold.Translation - Vector3.UnitY * (drop * castLift) };
                        root = kit.ApplyDraw(ChaosBodyMotion.ApplyHandOffset(hold, in rightMotion, kit.ThumbRoll));
                        float lower = LendsStock ? 0 : .42f * (1 - castLift);
                        Transform spellBase = new(new Vector3(0, -lower, 0), Quaternion.Identity, Vector3.One);
                        HandOffset spellMotion = OffHandCasting ? leftMotion : rightMotion;
                        Transform spellRoot = ChaosBodyMotion.ApplyHandOffset(spellBase, in spellMotion, aim: 0f);
                        const int open = (int)FieldItem.Spell;
                        factBuffer[count++] = new(FirstId + open, false, 0, spellRoot, equipment[open], true, RenderLayer.Viewmodel, ShadowCasting.None);
                        PoseMagic(spellRoot, eyes, player);
                    }
                    if (guardHeight > 0 && !OffHandCasting && kit.Showing is FieldItem.Pistol or FieldItem.FlintPistol)
                    {
                        const int f = (int)FieldItem.Fists;
                        Transform glovesBase = new(Vector3.Zero, Quaternion.Identity, Vector3.One);
                        Transform glovesRoot = ChaosBodyMotion.ApplyHandOffset(glovesBase, in leftMotion, aim: 0f);
                        boxing ??= engine.Animation.CreateInstance(new(equipment[f], FirstId + f));
                        engine.Animation.SetPose(new(boxing, default, fists!.Pose(glovesBase, guardHeight, offHandOnly: true)));
                        factBuffer[count++] = new(FirstId + f, false, 0, glovesRoot, equipment[f], true, RenderLayer.Viewmodel, ShadowCasting.None);
                    }
                    bool showWeapon = !CastingAlongside || OffHandCasting || castLift < .95f;
                    factBuffer[count++] = new(weaponObjectId, false, 0, root, equipment[slot], showWeapon, RenderLayer.Viewmodel, ShadowCasting.None);
                    if (LoaderVisible && loader is not null)
                        factBuffer[count++] = new(FirstId + 20, false, 0, root, loader, true, RenderLayer.Viewmodel, ShadowCasting.None);
                    if (kit.Showing == FieldItem.Bomb && bombProp is not null)
                    {
                        bool holdingBomb = handAction.Active ? handAction.Carrying : armory.HasCarried("bomb");
                        if (holdingBomb)
                        {
                            Transform propPose = handAction.Prop(root, carryingIdle: !handAction.Active);
                            factBuffer[count++] = new(FirstId + 21, false, 0, propPose, bombProp, true, RenderLayer.Viewmodel, ShadowCasting.None);
                        }
                    }

                    UpdatePoses(armory, hold, release, eyes, player, seconds, weaponObjectId, guardHeight);
                    effects!.Present(root, seconds);
                }
            }
        }
        else
        {
            effects!.Present(new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), seconds);
        }

        if (bombs is not null && bombProp is not null && bombs.ActiveCount > 0)
        {
            bombPoses.Clear();
            bombs.ReadVisualPoses(bombPoses);
            for (int i = 0; i < bombPoses.Count && count < factBuffer.Length; i++)
                factBuffer[count++] = new(FirstId + 40 + (ulong)i, false, 0, bombPoses[i], bombProp, true, RenderLayer.Scene);
        }

        return factBuffer.AsSpan(0, count);
    }

    private void PoseMagic(Transform hold, Vector3 eyes, PlayerBody player)
    {
        const int slot = (int)FieldItem.Spell;
        castingHands ??= engine.Animation.CreateInstance(new(equipment[slot], FirstId + slot));
        engine.Animation.SetPose(new(castingHands, default, Casting!.Pose(hold, LendsStock ? castLift : 1)));
        engine.Animation.SetInstanceParameter(new(castingHands, Casting.Light));
        if (Casting is { Active: true, Motion: CastMotion.Channel })
        {
            Vector4 light = Casting.Light;
            ChannelPoint = eyes + ShotEffects.ToWorld(new(light.X, light.Y, light.Z), player.Gaze.Forward, player.ViewFov, player.HandFov);
        }
    }

    private void UpdatePoses(ChaosArmory armory, Transform hold, Transform carry, Vector3 eyes, PlayerBody player, double seconds, ulong weaponObjectId, float guardHeight)
    {
        if (kit.Showing == FieldItem.Carbine)
        {
            hands ??= engine.Animation.CreateInstance(new(equipment[0], FirstId));
            if (carbineShot!.Discharge)
            {
                effects!.Fire(hands, carry, eyes, player, seconds, FieldItem.Carbine);
                carbineShot.Presented();
            }
            var pose = support!.Pose(hold, kit.ThumbRoll, null, eyes, player.Gaze.Forward, player.ViewFov, carbineShot, guardHeight, OffHandCasting ? castLift : 0, player.HandFov);
            if (!pose.IsEmpty) engine.Animation.SetPose(new(hands, default, pose));
        }
        else if (ActiveFlint is { } flint)
        {
            int slot = (int)kit.Showing;
            ref AnimationInstance? grip = ref (flint.Pistol ? ref flintGrip : ref flintStock);
            grip ??= engine.Animation.CreateInstance(new(equipment[slot], weaponObjectId));
            engine.Animation.SetPose(new(grip, default, flint.Pose(hold, kit.ThumbRoll, guardHeight, OffHandCasting ? castLift : 0)));
            if (flint.Sparks || flint.PanFlash)
                effects!.Pan(grip, carry, eyes, player, seconds, flint);
            if (flint.Discharge)
                effects!.Fire(grip, carry, eyes, player, seconds, kit.Showing);
            flint.Presented();
        }
        else if (kit.Showing == FieldItem.Sword && (sabre!.Active || restoreSword))
        {
            const int s = (int)FieldItem.Sword;
            swordArm ??= engine.Animation.CreateInstance(new(equipment[s], FirstId + (ulong)s));
            engine.Animation.SetPose(new(swordArm, default, sabre.Pose(hold)));
            restoreSword = sabre.Active;
        }
        else if (kit.Showing == FieldItem.Pickaxe && (restorePick || pick!.Active || pickArms is null || guardHeight > 0))
        {
            const int p = (int)FieldItem.Pickaxe;
            pickArms ??= engine.Animation.CreateInstance(new(equipment[p], FirstId + (ulong)p));
            engine.Animation.SetPose(new(pickArms, default, pick!.Pose(hold, guardHeight)));
            restorePick = pick.Active || guardHeight > 0;
        }
        else if (kit.Showing == FieldItem.Sledgehammer && (restoreSledge || sledge!.Active || sledgeArms is null || guardHeight > 0))
        {
            const int sl = (int)FieldItem.Sledgehammer;
            sledgeArms ??= engine.Animation.CreateInstance(new(equipment[sl], FirstId + (ulong)sl));
            engine.Animation.SetPose(new(sledgeArms, default, sledge!.Pose(hold, guardHeight)));
            restoreSledge = sledge.Active || guardHeight > 0;
        }
        else if (kit.Showing == FieldItem.Spell)
        {
            PoseMagic(hold, eyes, player);
        }
        else if (kit.Showing == FieldItem.Bomb)
        {
            const int b = (int)FieldItem.Bomb;
            freeHand ??= engine.Animation.CreateInstance(new(equipment[b], FirstId + (ulong)b));
            engine.Animation.SetPose(new(freeHand, default, handAction!.Pose(hold, carryingIdle: !handAction.Active && armory.HasCarried("bomb"))));
        }
        else if (kit.Showing == FieldItem.Fists)
        {
            const int f = (int)FieldItem.Fists;
            boxing ??= engine.Animation.CreateInstance(new(equipment[f], FirstId + (ulong)f));
            engine.Animation.SetPose(new(boxing, default, fists!.Pose(hold, guard: guardHeight)));
        }
        else if (kit.Showing == FieldItem.Pistol && (revolverReload!.Active || revolverShot!.Active || revolverShot.Whip.Active || revolverShot.Discharge || restorePistol))
        {
            const int p = (int)FieldItem.Pistol;
            pistolGrip ??= engine.Animation.CreateInstance(new(equipment[p], FirstId + (ulong)p));
            if (revolverShot!.Discharge)
            {
                effects!.Fire(pistolGrip, carry, eyes, player, seconds, FieldItem.Pistol);
                revolverShot.Presented();
            }
            if (revolverShot.Whip.Active)
                engine.Animation.SetPose(new(pistolGrip, default, revolverShot.WhipPose(hold)));
            else if (revolverShot.Active)
                engine.Animation.SetPose(new(pistolGrip, default, revolverShot.Pose()));
            else
            {
                revolverReload!.Pose(hold);
                engine.Animation.SetPose(new(pistolGrip, default, revolverReload.Gun));
            }
            if (LoaderVisible && loader is not null)
            {
                loadHand ??= engine.Animation.CreateInstance(new(loader, FirstId + 20));
                engine.Animation.SetPose(new(loadHand, default, revolverReload!.Left));
            }
            restorePistol = revolverReload.Active || revolverShot.Active || revolverShot.Whip.Active;
        }
    }

    private static FieldItem ItemFromName(string name) => name switch
    {
        "pistol" => FieldItem.Pistol,
        "pickaxe" => FieldItem.Pickaxe,
        "sledgehammer" => FieldItem.Sledgehammer,
        "bomb" => FieldItem.Bomb,
        ChaosArmory.SpellGrip => FieldItem.Spell,
        "flint-pistol" => FieldItem.FlintPistol,
        "flint-rifle" => FieldItem.FlintRifle,
        "fists" => FieldItem.Fists,
        "sword" => FieldItem.Sword,
        _ => FieldItem.Carbine,
    };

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

    private void DisposeOwned()
    {
        hands?.Dispose(); hands = null;
        pistolGrip?.Dispose(); pistolGrip = null;
        loadHand?.Dispose(); loadHand = null;
        swordArm?.Dispose(); swordArm = null;
        pickArms?.Dispose(); pickArms = null;
        sledgeArms?.Dispose(); sledgeArms = null;
        castingHands?.Dispose(); castingHands = null;
        freeHand?.Dispose(); freeHand = null;
        flintGrip?.Dispose(); flintGrip = null;
        flintStock?.Dispose(); flintStock = null;
        boxing?.Dispose(); boxing = null;
        while (owned.TryPop(out IDisposable? resource)) resource.Dispose();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        DisposeOwned();
    }
}
