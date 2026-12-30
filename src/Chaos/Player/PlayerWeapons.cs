using Chaos.Range;
using Chaos.World;
using RustyWorlds.Actors;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;

namespace Chaos.Player;

/// <summary>The trigger has its own early press, independent of the spell key.
/// Only a press made during a draw follows the grip through recovery.</summary>
internal sealed class PlayerWeapons
{
    private static readonly Refusal Drawing = new(RefusalKind.NotReady, "The grip is changing.");
    private static readonly Asked Primary = new("primary");
    private static readonly Asked Melee = new("melee");
    private readonly ChaosWorld world;
    private readonly Presses presses;
    private Gaze gaze;

    internal PlayerWeapons(ChaosWorld world)
    {
        this.world = world;
        presses = new(Attack, WaitForDraw);
        world.Armory.ForgetTrigger = presses.Forget;
    }

    internal void Clear() => presses.Forget();

    internal void Press(bool primary, Gaze aim)
    {
        gaze = aim;
        presses.Forget();
        presses.Press(primary ? Primary : Melee);
    }

    internal void Step(float seconds, Gaze aim)
    {
        if (presses.Kept is null) return;
        gaze = aim;
        presses.Stepped(seconds);
    }

    // The bayonet can change during the draw. Check and start the stroke
    // with the equipment in hand when the buffered press is retried.
    private WeaponSpec Resolve(Asked request) =>
        world.Weapons.Get(request == Primary ? world.Armory.PrimaryDeed() : world.Armory.MeleeDeed());

    private Refusal? WaitForDraw(Asked request)
    {
        var doing = world.TryDoingOf(world.Player);
        if (doing is null || world.Armory.SpellHands) return null;
        if (!world.Armory.Grips.Sample(Hands.Right).IsDrawn) return Drawing;
        return doing.Of(Resolve(request).Needs).Is == DoingIs.Recovery ? Drawing : null;
    }

    private Refusal? Attack(Asked request)
    {
        var armory = world.Armory;
        var doing = world.TryDoingOf(world.Player);
        if (armory.SpellHands || doing is null) return null;
        if (!armory.Grips.Sample(Hands.Right).IsDrawn) return Drawing;

        var spec = Resolve(request);
        // A bash can take over a regrip. Do not cancel an ongoing
        // reload for an ordinary trigger squeeze on that same gun.
        if (armory.IsReloading && !spec.IsShot && doing.IsFree(spec.Needs))
            armory.CancelReload();
        if (armory.Grips.CanAct(Hands.Right, doing, spec.Needs))
            world.BeginPlayerAttack(spec.Id, gaze.Forward, gaze.Eyes);
        return null;
    }
}
