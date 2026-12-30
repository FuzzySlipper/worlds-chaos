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
        string deed = primary ? world.Armory.PrimaryDeed() : world.Armory.MeleeDeed();
        presses.Forget();
        presses.Press(new Asked(deed));
    }

    internal void Step(float seconds, Gaze aim)
    {
        if (presses.Kept is null) return;
        gaze = aim;
        presses.Stepped(seconds);
    }

    private Refusal? WaitForDraw(Asked request)
    {
        var doing = world.TryDoingOf(world.Player);
        if (doing is null || world.Armory.SpellHands) return null;
        var need = world.Weapons.Get(request.Do).Needs;
        if (!world.Armory.Grips.Sample(Hands.Right).IsDrawn) return Drawing;
        return doing.Of(need).Is == DoingIs.Recovery ? Drawing : null;
    }

    private Refusal? Attack(Asked request)
    {
        var armory = world.Armory;
        var doing = world.TryDoingOf(world.Player);
        if (armory.SpellHands || doing is null) return null;
        if (!armory.Grips.Sample(Hands.Right).IsDrawn) return Drawing;

        var spec = world.Weapons.Get(request.Do);
        // A bash can take over a regrip. Do not cancel an ongoing
        // reload for an ordinary trigger squeeze on that same gun.
        if (armory.IsReloading && !spec.IsShot && doing.IsFree(spec.Needs))
            armory.CancelReload();
        if (armory.Grips.CanAct(Hands.Right, doing, spec.Needs))
            world.BeginPlayerAttack(spec.Id, gaze.Forward, gaze.Eyes);
        return null;
    }
}
