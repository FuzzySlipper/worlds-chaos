using System.Numerics;
using Chaos.Field;
using Chaos.Player;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;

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
    private readonly SupportHand? support;
    private readonly CottageLatch? inertDoor;
    private readonly CarbineShot? carbineShot;
    private readonly RevolverReload? revolverReload;
    private readonly RevolverShot? revolverShot;
    private readonly FlintlockShot? flintPistol;
    private readonly FlintlockShot? flintRifle;
    private readonly Sabre? sabre;
    private readonly PickaxeSwing? pick;
    private readonly Fists? fists;
    private readonly ShotEffects? effects;
    private readonly AppearanceFact[] factBuffer = new AppearanceFact[2];

    private readonly FieldKit kit = new();
    private AnimationInstance? hands, pistolGrip, loadHand, swordArm, pickArms, flintGrip, flintStock, boxing;
    private string? activeReloadWeapon;
    private bool restorePistol, restoreSword, restorePick;
    private bool disposed;

    internal ChaosCountryArms(IEngineContext engine, ChaosVoxelCountry country, bool warnWhenMissing = false, Action<string>? onWarning = null)
    {
        this.engine = engine;
        bool loadedAny = false;
        try
        {
            inertDoor = new CottageLatch(country);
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

            Appearance gloves = Load("fists", [finishes[2], finishes[3], .. finishes[5..11]], out RenderResource fistsModel);
            fists = new(engine.Animation.ReadJoints(fistsModel));

            equipment = [rifle, pistol, pickLook, shortArm, longArm, sword, gloves];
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
        fists!.Active || sabre!.Active || pick!.Active || ActiveFlint?.Active == true);

    internal void ShiftOrigin(Vector3 delta) => effects?.Shift(delta);

    internal void SyncFromArmory(ChaosArmory armory)
    {
        if (!HasVisuals) return;
        FieldItem want = ItemFromName(armory.Selected);
        while (kit.Selected != want) kit.Cycle(1);

        if (armory.ReloadingWeapon is string reloading)
        {
            if (activeReloadWeapon != reloading)
            {
                if (activeReloadWeapon is not null) CancelReload();
                if (!IsWeaponFiring(reloading))
                {
                    float remaining = MathF.Max(0.1f, armory.ReloadDuration - armory.ReloadElapsed);
                    StartReload(reloading, armory, remaining);
                }
            }
        }
        else if (activeReloadWeapon is not null)
        {
            if (armory.LastReloadCancelled) CancelReload();
            else activeReloadWeapon = null;
        }

        if (!carbineShot!.Active) carbineShot.SetSpent(!armory.CarbineLoaded);
        if (!flintPistol!.Active) flintPistol.SetSpent(!armory.FlintPistolLoaded);
        if (!flintRifle!.Active) flintRifle.SetSpent(!armory.FlintRifleLoaded);
        if (!revolverReload!.Active && !revolverShot!.Active)
            revolverReload.Drum.Sync(armory.RevolverRounds, armory.RevolverHasCases);
    }

    private bool IsWeaponFiring(string weaponId) => weaponId switch
    {
        WeaponIds.Carbine => carbineShot!.Firing,
        WeaponIds.Revolver => revolverShot!.Active,
        WeaponIds.FlintPistol => flintPistol!.Firing,
        WeaponIds.FlintRifle => flintRifle!.Firing,
        _ => false,
    };

    private void StartReload(string weaponId, ChaosArmory armory, float duration)
    {
        switch (weaponId)
        {
            case WeaponIds.Carbine:
                if (!carbineShot!.Active)
                {
                    carbineShot.BeginReload(armory.CarbineBayonet, duration);
                    activeReloadWeapon = weaponId;
                }
                break;
            case WeaponIds.Revolver:
                if (!revolverReload!.Active)
                {
                    revolverReload.Drum.Sync(armory.RevolverRounds, armory.RevolverHasCases);
                    revolverReload.Begin(duration);
                    activeReloadWeapon = weaponId;
                }
                break;
            case WeaponIds.FlintPistol:
                if (!flintPistol!.Active)
                {
                    flintPistol.BeginReload(duration);
                    activeReloadWeapon = weaponId;
                }
                break;
            case WeaponIds.FlintRifle:
                if (!flintRifle!.Active)
                {
                    flintRifle.BeginReload(duration);
                    activeReloadWeapon = weaponId;
                }
                break;
        }
    }

    internal void TriggerAttack(string deed, ChaosArmory armory)
    {
        if (!HasVisuals) return;
        SyncFromArmory(armory);
        switch (deed)
        {
            case WeaponIds.Carbine:
                carbineShot!.Begin(armory.CarbineBayonet);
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
                // Armory already decremented RevolverRounds on acceptance; keep at least one live round for Strike().
                revolverReload!.Drum.Sync(Math.Max(1, armory.RevolverRounds + 1), true);
                revolverShot!.Begin();
                break;
            case WeaponIds.RevolverWhip:
                revolverReload!.Reset();
                revolverShot!.Whip.Begin();
                break;
            case WeaponIds.FlintPistol:
                flintPistol!.Begin();
                break;
            case WeaponIds.FlintPistolWhip:
                flintPistol!.AbortReload();
                flintPistol.Whip!.Begin();
                break;
            case WeaponIds.FlintRifle:
                flintRifle!.Begin();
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

    internal void TriggerReload(ChaosArmory armory)
    {
        if (!HasVisuals) return;
        SyncFromArmory(armory);
    }

    internal void CancelReload()
    {
        if (!HasVisuals) return;
        activeReloadWeapon = null;
        carbineShot!.CancelReload();
        flintPistol!.CancelReload();
        flintRifle!.CancelReload();
        revolverReload!.Cancel(force: true);
    }

    internal void TriggerBayonet(ChaosArmory armory)
    {
        if (!HasVisuals) return;
        SyncFromArmory(armory);
        ActiveBayonet?.Begin();
    }

    internal void Step(float seconds, ChaosArmory? armory = null)
    {
        if (!HasVisuals || disposed) return;
        if (armory is not null) SyncFromArmory(armory);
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
        fists!.Step(seconds);
        revolverReload!.Step(seconds);
    }

    internal ReadOnlySpan<AppearanceFact> BuildFacts(
        ChaosArmory armory,
        PhysicalInputState keys,
        PlayerBody player,
        Vector3 eyes,
        double seconds,
        float delta,
        bool flying,
        float guardHeight = 0f)
    {
        if (!HasVisuals || disposed || flying) return [];
        SyncFromArmory(armory);

        bool aiming = keys.Held(PointerButton.Secondary) || keys.Held(KeyboardControl.KeyQ);
        bool raisePose = aiming || guardHeight > 0.05f;
        bool mounted = kit.Showing == FieldItem.FlintRifle ? armory.FlintRifleBayonet : armory.CarbineBayonet;
        Transform carry = kit.Pose(Busy ? 0 : delta, seconds, player.Moving, raisePose && !Busy, mounted);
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
        if (revolverReload!.Active) hold = revolverReload.Hold(hold);

        if (!kit.Visible) return [];

        int slot = (int)kit.Showing;
        if (slot < 0 || slot >= equipment.Length) return [];
        ulong weaponObjectId = FirstId + (ulong)slot;
        factBuffer[0] = new(weaponObjectId, false, 0, hold, equipment[slot], true, RenderLayer.Viewmodel, ShadowCasting.None);
        int count = 1;
        if (revolverReload.ShowLoader && loader is not null)
        {
            factBuffer[1] = new(FirstId + 20, false, 0, hold, loader, true, RenderLayer.Viewmodel, ShadowCasting.None);
            count = 2;
        }

        UpdatePoses(hold, carry, eyes, player, seconds, weaponObjectId, guardHeight);
        effects!.Present(hold, seconds);
        return factBuffer.AsSpan(0, count);
    }

    private void UpdatePoses(Transform hold, Transform carry, Vector3 eyes, PlayerBody player, double seconds, ulong weaponObjectId, float guardHeight)
    {
        if (kit.Showing == FieldItem.Carbine)
        {
            hands ??= engine.Animation.CreateInstance(new(equipment[0], FirstId));
            if (carbineShot!.Discharge)
            {
                effects!.Fire(hands, carry, eyes, player, seconds, FieldItem.Carbine);
                carbineShot.Presented();
            }
            var pose = support!.Pose(hold, kit.ThumbRoll, inertDoor!, eyes, player.Forward, player.ViewFov, carbineShot);
            if (!pose.IsEmpty) engine.Animation.SetPose(new(hands, default, pose));
        }
        else if (ActiveFlint is { } flint)
        {
            int slot = (int)kit.Showing;
            ref AnimationInstance? grip = ref (flint.Pistol ? ref flintGrip : ref flintStock);
            grip ??= engine.Animation.CreateInstance(new(equipment[slot], weaponObjectId));
            engine.Animation.SetPose(new(grip, default, flint.Pose(hold, kit.ThumbRoll)));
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
        else if (kit.Showing == FieldItem.Pickaxe && (restorePick || pick!.Active || pickArms is null))
        {
            const int p = (int)FieldItem.Pickaxe;
            pickArms ??= engine.Animation.CreateInstance(new(equipment[p], FirstId + (ulong)p));
            engine.Animation.SetPose(new(pickArms, default, pick!.Pose(hold)));
            restorePick = pick.Active;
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
            if (revolverReload!.ShowLoader && loader is not null)
            {
                loadHand ??= engine.Animation.CreateInstance(new(loader, FirstId + 20));
                engine.Animation.SetPose(new(loadHand, default, revolverReload.Left));
            }
            restorePistol = revolverReload.Active || revolverShot.Active || revolverShot.Whip.Active;
        }
    }

    private static FieldItem ItemFromName(string name) => name switch
    {
        "pistol" => FieldItem.Pistol,
        "pickaxe" => FieldItem.Pickaxe,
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

    private RenderResource Open(string file, TextureColorSpace space = TextureColorSpace.Srgb) =>
        Own(engine.Graphics.OpenResource(new RenderResourceRequest(file, TextureFilter.NearestMipmapped, TextureWrap.Clamp, space)).Handle);

    private Appearance Load(string name, Material[] finishes, out RenderResource model)
    {
        using ContentReference source = engine.Content.OpenReference(new($"atelier/{name}.glb"));
        model = Own(engine.Animation.OpenAnimatedMeshFromContent(new(source)));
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
