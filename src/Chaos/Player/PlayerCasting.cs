using System.Numerics;
using Chaos.Field;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Presentation;
using static Chaos.World.ChaosSpells;
using HandMask = RustyWorlds.Actors.Hands;

namespace Chaos.Player;

/// <summary>The player's spell selection and input edges. Worlds owns every cast and payment.</summary>
internal sealed class PlayerCasting
{
    private static InputAction Key(string name, string label, ActionControl key, ControllerButton button = ControllerButton.None,
        ActionControl second = default) => new("spell-" + name, label, key, button) { Group = "Magic", SecondKey = second };

    internal static readonly InputAction Weave = Key("weave", "Cast with current equipment", KeyboardControl.KeyG, ControllerButton.Button4);
    internal static readonly InputAction Prepare = Key("prepare", "Ready or cancel with current equipment", KeyboardControl.KeyT, ControllerButton.Button5);
    internal static readonly InputAction Toggle = Key("hands", "Draw or stow spell hands", KeyboardControl.KeyV, ControllerButton.Button3);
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
    internal static readonly InputAction[] Actions = [Toggle, Cast, Ready, Weave, Prepare, Previous, Next, ChangeHand, SpellFolio.BookKey, SpellFolio.WheelKey, .. Slots];

    private readonly ChaosWorld world;
    private readonly Hotbar spells;
    private readonly CastHands[] hands = [CastHands.Right, CastHands.Both, CastHands.Both, CastHands.Left];
    private static readonly Refusal Drawing = new(RefusalKind.NotReady, "The casting hand is busy.");
    private readonly Presses presses;
    private bool endOnRelease;
    private Vector3 direction;
    internal bool Readying { get; private set; }
    internal bool Selected => world.Armory.SpellHands;
    internal string Name => spells[spells.Chosen!.Value]!.Value.To!;
    private CastHands? selectedHand;
    internal CastHands Hands => world.Spells[Name].Needs == HandMask.Both ? CastHands.Both
        : selectedHand ?? hands[spells.Chosen!.Value - 1];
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
    internal static HandMask Mask(CastHands hand) => hand switch
    {
        CastHands.Left => HandMask.Left, CastHands.Right => HandMask.Right, _ => HandMask.Both
    };

    internal HandMask Need(string name) => Mask(Folio.Hand(name));
    internal bool RequiresStow => !Selected && world.Armory.Selected != "fists" && world.Spells[Name].Needs == HandMask.Both;

    // One spell command, alongside a separate weapon command. Doing's
    // aggregate view can show the shot even while the other hand holds a ward.
    internal static HandState SpellHand(Doing doing)
    {
        HandState left = doing.Of(HandMask.Left);
        return left.Ready?.Cast is not null || left.Attack?.Cast is not null ? left : doing.Of(HandMask.Right);
    }

    internal HandState Current => Doing is { } doing ? SpellHand(doing) : default;
    internal Attack? Casting => Current switch
    {
        { Ready.Cast: not null } ready => ready.Ready,
        { Attack.Cast: not null } active => active.Attack,
        _ => null
    };
    internal bool Occupied => Casting is not null;
    internal bool Busy => Occupied && Current.Is != DoingIs.Recovery;

    internal PlayerCasting(ChaosWorld world, SpellSelections? saved)
    {
        this.world = world;
        presses = new(TryCast, static _ => null);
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
        presses.Forget();
        endOnRelease = Readying = false;
        if (Casting is not Attack cast || !Busy) return;
        if (!world.Strikes.PutsAway(world.Player, deed: cast.Deed)) world.Strikes.LetsGo(world.Player, deed: cast.Deed);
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
            Cancel();
            world.SetPlayerGuard(false);
            world.Armory.SetSpellHands(true);
        }
        if (world.Ledger.FateOf(world.Player) != Fate.Alive) { Cancel(); return true; }

        if (Selected)
        {
            int move = controls.Pressed(Previous) ? -1 : controls.Pressed(Next) ? 1 : 0;
            if (move != 0) { Cancel(); selectedHand = null; spells.Go(move); }
            for (int i = 0; i < Slots.Length; i++)
                if (controls.Pressed(Slots[i]) && i + 1 != spells.Chosen)
                {
                    Cancel();
                    selectedHand = null;
                    spells.Press(i + 1);
                }
            if (controls.Pressed(ChangeHand) && !Occupied && world.Spells[Name].Needs != HandMask.Both)
                Prefer(Name, Hands switch
                {
                    CastHands.Both => CastHands.Left, CastHands.Left => CastHands.Right, _ => CastHands.Both
                });
        }

        var cast = Selected ? Cast : Weave;
        var ready = Selected ? Ready : Prepare;
        if (controls.Pressed(ready)) Request(ready: true, aim);
        else if (controls.Pressed(cast)) Request(ready: false, aim);
        // After loading, the old control set reports lost keys. A paid
        // channel or a held command depends on those keys, a tap does not.
        if (controls.Dropped(cast) || controls.Dropped(ready))
        {
            if (presses.Kept is not null || Readying || Casting?.Cast?.Keeps is not null) Cancel();
        }
        else if (controls.Released(cast) && world.Spells[Name].Every > 0)
        {
            ReleaseChannel();
        }
        return Selected;
    }

    internal bool PressedCast(PlayerControls controls) => controls.Pressed(Selected ? Cast : Weave);
    internal bool PressedReady(PlayerControls controls) => controls.Pressed(Selected ? Ready : Prepare);

    // Preserve release/drop edges for an already active cast while ground loading holds input,
    // and reconcile held channel state before the first resumed step independently of buffered presses.
    internal void ReconcileHold(PlayerControls controls)
    {
        var cast = Selected ? Cast : Weave;
        var ready = Selected ? Ready : Prepare;
        if (controls.Dropped(cast) || controls.Dropped(ready))
        {
            if (presses.Kept is not null || Readying || Casting?.Cast?.Keeps is not null) Cancel();
            return;
        }
        if (Casting is Attack kept && kept.Cast?.Keeps is not null && (controls.Released(cast) || !controls.Held(cast)))
            world.Strikes.LetsGo(world.Player, deed: kept.Deed);
    }

    // The ground gate may admit a channel press after the key has gone up.
    internal void BeginBuffered(bool ready, PlayerControls controls, Vector3 aim)
    {
        if (world.Ledger.FateOf(world.Player) != Fate.Alive) return;
        Request(ready, aim);
        if (!ready && world.Spells[Name].Every > 0 && !controls.Held(Selected ? Cast : Weave))
            ReleaseChannel();
    }

    private void Request(bool ready, Vector3 aim)
    {
        if (ready)
        {
            if (Busy || presses.Kept is not null || world.Spells[Name].Every > 0) Cancel();
            else Queue("ready", aim);
        }
        else if (Casting is Attack held && (Current.Ready is not null || (Readying && Busy)))
            world.Strikes.LetsGo(world.Player, aim, deed: held.Deed);
        else if (!Busy) Queue("cast", aim);
    }

    private void ReleaseChannel()
    {
        if (presses.Kept is { Do: "cast" }) endOnRelease = true;
        else if (Casting is Attack kept) world.Strikes.LetsGo(world.Player, deed: kept.Deed);
    }

    private void Queue(string action, Vector3 aim)
    {
        if (RequiresStow) return;
        presses.Forget();
        endOnRelease = false;
        direction = aim;
        presses.Press(new Asked(action, world.Armory.Grip));
    }

    internal void Step(float seconds, Vector3 aim)
    {
        if (presses.Kept is null) return;
        direction = aim;
        presses.Stepped(seconds);
    }

    private Refusal? TryCast(Asked request)
    {
        var armory = world.Armory;
        if (request.To != armory.Grip || world.Ledger.FateOf(world.Player) != Fate.Alive || Doing is not { } doing)
            return null;
        if (!armory.Grips.Sample(HandMask.Right).IsDrawn || Current is { Is: DoingIs.Recovery, Attack.Cast: not null })
            return Drawing;

        HandMask need = Need(Name);
        if (armory.IsReloading && doing.IsFree(need) && world.FocusOf(world.Player) >= world.Spells[Name].Cost)
            armory.CancelReload();
        if (!armory.Grips.CanAct(HandMask.Right, doing, need))
            return doing.Of(need).Is == DoingIs.Recovery ? Drawing : null;

        Readying = request.Do == "ready";
        spells.Use();
        endOnRelease = false;
        return null;
    }

    private void Begin(string name)
    {
        if (!world.Spells.Begin(world.Player, name, direction, hold: Readying))
        {
            Readying = false;
            return;
        }
        if (endOnRelease && Casting is Attack cast) world.Strikes.LetsGo(world.Player, deed: cast.Deed);
    }

    internal FpsInputFrame Movement(FpsInputFrame frame)
    {
        if (!Busy) return frame;
        return frame with
        {
            SprintHeld = false, JumpPressed = false, JumpHeld = false,
            Movement = Casting?.Name == Beam ? frame.Movement * .35f : frame.Movement
        };
    }

    internal string Hint(PlayerControls keys)
    {
        var d = Current;
        string name = Casting?.Name ?? Name;
        var spell = world.Spells[name];
        double focus = world.FocusOf(world.Player);
        var cast = Selected ? Cast : Weave;
        var ready = Selected ? Ready : Prepare;
        string action = d.Ready is not null ? $"Ready · {keys.Label(cast)} release · {keys.Label(ready)} cancel"
            : d.Is == DoingIs.Keeping ? "Channelling"
            : d.Is == DoingIs.Recovery && Occupied ? "Recovering"
            : Busy ? Readying ? "Gathering" : "Casting"
            : focus < spell.Cost ? $"Needs {spell.Cost:0.#} focus"
            : spell.Every > 0 ? $"Hold {keys.Label(cast)} to channel"
            : $"{keys.Label(cast)} cast · {keys.Label(ready)} ready";
        return $"{char.ToUpperInvariant(name[0]) + name[1..]} · {Casting?.Hands ?? Need(name)} · {focus:0} focus · {action}";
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
