using System.Numerics;
using Chaos.Field;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;
using static Chaos.World.ChaosSpells;

namespace Chaos.Player;

/// <summary>The player's spell selection and input edges. Worlds owns every cast and payment.</summary>
internal sealed class PlayerCasting
{
    private static InputAction Key(string name, string label, ActionControl key, ControllerButton button = ControllerButton.None,
        ActionControl second = default) => new("spell-" + name, label, key, button) { Group = "Magic", SecondKey = second };

    private static readonly InputAction Toggle = Key("hands", "Draw or stow spell hands", KeyboardControl.KeyV, ControllerButton.Button3);
    private static readonly InputAction Cast = Key("cast", "Cast or channel", PointerButton.Primary, ControllerButton.Button7, KeyboardControl.KeyU);
    private static readonly InputAction Ready = Key("ready", "Ready or cancel spell", PointerButton.Secondary, ControllerButton.Button6, KeyboardControl.KeyQ);
    internal static readonly InputAction Previous = Key("previous", "Previous spell", KeyboardControl.KeyZ, ControllerButton.Button4);
    internal static readonly InputAction Next = Key("next", "Next spell", KeyboardControl.KeyX, ControllerButton.Button5);
    internal static readonly InputAction ChangeHand = Key("hand", "Change casting hand", KeyboardControl.KeyO, ControllerButton.Button11);
    private static readonly InputAction[] Slots =
    [
        Key(Bolt, "Select bolt", KeyboardControl.Digit1), Key(Fireball, "Select fireball", KeyboardControl.Digit2),
        Key(Beam, "Select beam", KeyboardControl.Digit3), Key(Shield, "Select shield", KeyboardControl.Digit4)
    ];
    internal static readonly InputAction[] Actions = [Toggle, Cast, Ready, Previous, Next, ChangeHand, SpellFolio.BookKey, SpellFolio.WheelKey, .. Slots];

    private readonly ChaosWorld world;
    private readonly Hotbar spells;
    private readonly CastHands[] hands = [CastHands.Right, CastHands.Both, CastHands.Both, CastHands.Left];
    private enum Press { Cast, Ready }
    private Press? pending;
    private bool endOnRelease;
    private Vector3 direction;
    internal bool Readying { get; private set; }
    internal bool Selected => world.Armory.SpellHands;
    internal string Name => spells[spells.Chosen!.Value]!.Value.To!;
    private CastHands? selectedHand;
    internal CastHands Hands => selectedHand ?? hands[spells.Chosen!.Value - 1];
    internal SpellFolio Folio { get; }
    internal CastHands Preferred(string id) => hands[Array.IndexOf(Names, id)];

    internal void Prefer(string id, CastHands hand)
    {
        hands[Array.IndexOf(Names, id)] = hand;
        if (Name == id) selectedHand = null;
    }

    internal void Choose(string id, CastHands hand)
    {
        Cancel();
        spells.Press(Array.IndexOf(Names, id) + 1);
        selectedHand = hand == Preferred(id) ? null : hand;
    }

    internal SpellSelections Save() => new(Name, Names.ToDictionary(id => id, Preferred), Folio.Slots(), selectedHand);
    private Doing? Doing => world.TryDoingOf(world.Player);
    internal bool Busy => Doing is { Ready: not null } or { IsUnderWay: true, Attack.Cast: not null } or { Is: DoingIs.Keeping };

    internal PlayerCasting(ChaosWorld world, SpellSelections? saved)
    {
        this.world = world;
        spells = new Hotbar(Names.Length, asked => Begin(asked.To!), static _ => null,
            new HotbarState(Names.Select(name => (Asked?)new Asked("cast", name)).ToArray(), 1))
        {
            GoesInHand = static (_, _) => true
        };
        if (saved is not null)
        {
            foreach (string id in Names)
                if (saved.Hands.TryGetValue(id, out var hand) && Enum.IsDefined(hand)) Prefer(id, hand);
            if (Names.Contains(saved.Selected))
                Choose(saved.Selected, saved.SelectedHand ?? Preferred(saved.Selected));
        }
        Folio = new(world, this, saved);
    }

    // A switch or UI handoff never releases a readied projectile.
    internal void Cancel()
    {
        pending = null;
        endOnRelease = Readying = false;
        if (!Busy) return;
        if (!world.Strikes.PutsAway(world.Player)) world.Strikes.LetsGo(world.Player);
    }

    internal void Stow()
    {
        Cancel();
        world.Armory.SetSpellHands(false);
    }

    internal bool Input(PlayerControls controls, Vector3 aim)
    {
        if (controls.Pressed(Toggle))
        {
            if (Selected) { Stow(); return true; }
            if (world.Ledger.FateOf(world.Player) != Fate.Alive) return true;
            world.SetPlayerGuard(false);
            world.Armory.SetSpellHands(true);
        }
        if (!Selected) return false;
        if (world.Ledger.FateOf(world.Player) != Fate.Alive) { Cancel(); return true; }

        int move = controls.Pressed(Previous) ? -1 : controls.Pressed(Next) ? 1 : 0;
        if (move != 0) { Cancel(); selectedHand = null; spells.Go(move); }
        for (int i = 0; i < Slots.Length; i++)
            if (controls.Pressed(Slots[i]) && i + 1 != spells.Chosen)
            {
                Cancel();
                selectedHand = null;
                spells.Press(i + 1);
            }
        if (controls.Pressed(ChangeHand) && !Busy && Doing?.Is == DoingIs.Free)
            Prefer(Name, Hands switch
            {
                CastHands.Both => CastHands.Left, CastHands.Left => CastHands.Right, _ => CastHands.Both
            });

        if (controls.Pressed(Ready))
        {
            if (Busy || pending is not null || world.Spells[Name].Every > 0) Cancel();
            else pending = Press.Ready;
        }
        else if (controls.Pressed(Cast))
        {
            if (Doing?.Ready is not null || (Readying && Busy)) world.Strikes.LetsGo(world.Player, aim);
            else if (!Busy) pending = Press.Cast;
        }
        if (controls.Dropped(Cast) || controls.Dropped(Ready)) Cancel();
        else if (controls.Released(Cast) && world.Spells[Name].Every > 0)
        {
            if (pending == Press.Cast) endOnRelease = true;
            else if (Busy) world.Strikes.LetsGo(world.Player);
        }
        TryPending(aim);
        return true;
    }

    internal void TryPending(Vector3 aim)
    {
        if (pending is null) return;
        if (!Selected || world.Ledger.FateOf(world.Player) != Fate.Alive) { Cancel(); return; }
        if (!world.Armory.Handling.Drawn || Doing?.Is == DoingIs.Recovery) return;
        direction = aim;
        spells.Use();
        pending = null;
        endOnRelease = false;
    }

    private void Begin(string name)
    {
        Readying = pending == Press.Ready;
        if (!world.Spells.Begin(world.Player, name, direction, hold: Readying))
        {
            Readying = false;
            return;
        }
        if (endOnRelease) world.Strikes.LetsGo(world.Player);
    }

    internal FpsInputFrame Movement(FpsInputFrame frame)
    {
        if (!Busy) return frame;
        return frame with
        {
            SprintHeld = false, JumpPressed = false, JumpHeld = false,
            Movement = Name == Beam ? frame.Movement * .35f : frame.Movement
        };
    }

    internal string Hint(PlayerControls keys)
    {
        var d = Doing;
        var spell = world.Spells[Name];
        double focus = world.FocusOf(world.Player);
        string action = d?.Ready is not null ? $"Ready · {keys.Label(Cast)} release · {keys.Label(Ready)} cancel"
            : d?.Is == DoingIs.Keeping ? "Channelling"
            : Busy ? Readying ? "Gathering" : "Casting"
            : focus < spell.Cost ? $"Needs {spell.Cost:0.#} focus"
            : spell.Every > 0 ? $"Hold {keys.Label(Cast)} to channel"
            : $"{keys.Label(Cast)} cast · {keys.Label(Ready)} ready";
        return $"{char.ToUpperInvariant(Name[0]) + Name[1..]} · {Hands} · {focus:0} focus · {action}";
    }

    internal static string ToggleKey(PlayerControls keys) => keys.Label(Toggle);

    internal static string Controls(PlayerControls keys) =>
        $"{keys.Label(Previous)} / {keys.Label(Next)} select · {keys.Label(Cast)} cast or hold channel · " +
        $"{keys.Label(Ready)} ready / cancel · {keys.Label(ChangeHand)} change hands · {keys.Label(Toggle)} return to weapon";

    internal HotbarHudSlot[] Hud(PlayerControls keys)
    {
        double focus = world.FocusOf(world.Player);
        var slots = new HotbarHudSlot[spells.Count];
        for (int i = 0; i < slots.Length; i++)
        {
            string name = spells[i + 1]!.Value.To!;
            Spell spec = world.Spells[name];
            string text = char.ToUpperInvariant(name[0]) + name[1..];
            slots[i] = new(i + 1, keys.Label(Slots[i]), text, $"{spec.Cost:0.#}" + (spec.Every > 0 ? "/tick" : ""),
                Pictures.AddressOf($"pictures/{name}.svg"), focus < spec.Cost ? "Not enough focus" : "", spells.Chosen == i + 1, false);
        }
        return slots;
    }
}
