using System.Numerics;
using System.Text.Json.Serialization;
using Chaos.Field;
using Chaos.Range;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;
using static Chaos.World.ChaosSpells;

namespace Chaos.Player;

// Only the player's choices travel through a save. A screen, pointer or
// highlighted sector never survives loading and cannot release a spell.
internal sealed record SpellSelections(string Selected, Dictionary<string, CastHands> Hands,
    string?[] Slots, CastHands? SelectedHand);

internal enum SpellScreen { Closed, Book, Wheel }
internal enum HandChoice { Free, One, Support, Pair }

internal sealed class SpellFolio
{
    internal const int Count = 8;
    internal const double WheelSpeed = .15;
    internal static readonly InputAction BookKey = new("spellbook", "Spellbook", KeyboardControl.KeyB, ControllerButton.Button10) { Group = "Magic" };
    internal static readonly InputAction WheelKey = new("spell-wheel", "Quick wheel", KeyboardControl.KeyF, ControllerButton.Button13) { Group = "Magic" };
    private static readonly UiIntent Intent = new("chaos.spells", "chaos.spells.v1");
    private readonly ChaosWorld world;
    private readonly PlayerCasting casting;
    private readonly Hotbar wheel;
    private Vector2 pointer;
    private bool usingStick;
    private CastHands? preview;

    internal SpellScreen Screen { get; private set; }
    internal bool Open => Screen != SpellScreen.Closed;
    internal int Highlight { get; private set; }
    internal string Inspected { get; private set; }
    internal string? At(int slot) => slot is >= 1 and <= Count ? wheel[slot]?.To : null;
    internal string? Candidate => Screen == SpellScreen.Book ? Inspected : At(Highlight);

    internal SpellFolio(ChaosWorld world, PlayerCasting casting, SpellSelections? saved)
    {
        this.world = world;
        this.casting = casting;
        Inspected = casting.Name;
        wheel = new Hotbar(Count, asked => Choose(asked.To!), static _ => null);
        string?[] places = saved?.Slots ?? [Bolt, null, Fireball, null, Beam, null, Shield, null];
        for (int i = 0; i < Math.Min(places.Length, Count); i++)
            if (places[i] is string id && Names.Contains(id) && Find(id) == 0)
                wheel.Put(i + 1, new Asked("cast", id));
    }

    private int Find(string id)
    {
        for (int i = 1; i <= Count; i++)
            if (At(i) == id) return i;
        return 0;
    }

    internal HandChoice Grip => casting.Selected ? HandChoice.Free
        : world.Armory.Selected == "fists" ? HandChoice.Pair
        : world.Weapons.Get(world.Armory.PrimaryDeed()).Needs == Hands.Right ? HandChoice.One
        : HandChoice.Support;

    internal CastHands Hand(string id) => world.Spells[id].Needs == Hands.Both ? CastHands.Both : Grip switch
    {
        HandChoice.Pair => CastHands.Both,
        HandChoice.Support => CastHands.Left,
        HandChoice.One => casting.Preferred(id) == CastHands.Left ? CastHands.Left : CastHands.Right,
        _ => id == casting.Name ? casting.Hands : casting.Preferred(id)
    };

    private bool Allows(CastHands hand) => Candidate is string id && world.Spells[id].Needs != Hands.Both &&
        (Grip == HandChoice.Free || Grip == HandChoice.One && hand != CastHands.Both);

    private void SetHand(CastHands hand)
    {
        if (Candidate is not string id || !Allows(hand)) return;
        if (Screen == SpellScreen.Wheel) preview = hand;
        else casting.Prefer(id, hand);
    }

    private void CycleHand()
    {
        if (Candidate is not string id) return;
        CastHands current = preview ?? Hand(id);
        SetHand(current == CastHands.Left ? CastHands.Right :
            current == CastHands.Right && Grip == HandChoice.Free ? CastHands.Both : CastHands.Left);
    }

    internal void Show(SpellScreen screen)
    {
        casting.Cancel();
        world.SetPlayerGuard(false);
        world.Armory.Handling.ClearBuffer();
        Screen = screen;
        Inspected = casting.Name;
        Highlight = screen == SpellScreen.Book ? Find(Inspected) : 0;
        preview = null;
        pointer = default;
        usingStick = false;
    }

    internal void Close()
    {
        Screen = SpellScreen.Closed;
        Highlight = 0;
        preview = null;
    }

    private void Choose(string id)
    {
        if (!Names.Contains(id)) return;
        if (preview is CastHands chosen && Allows(chosen)) casting.Prefer(id, chosen);
        casting.Choose(id, Hand(id));
        Close();
    }

    private void Assign(int slot, string id)
    {
        if (slot is < 1 or > Count || !Names.Contains(id)) return;
        int old = Find(id);
        if (old == 0) wheel.Put(slot, new Asked("cast", id));
        else if (old != slot) wheel.Swap(old, slot);
        Inspected = id;
        Point(slot);
    }

    private void Point(int slot)
    {
        if (Highlight != slot) preview = null;
        Highlight = slot;
    }

    private void Browse(string id)
    {
        if (!Names.Contains(id)) return;
        Inspected = id;
        Point(Find(id));
    }

    internal void Read(in ProductInputEvent input)
    {
        if (!Open || !Intent.TryRead(input, SpellFolioJson.Default.FolioRequest, out FolioRequest? request)) return;
        if (request.Act == "close") { Close(); return; }
        if (Screen != SpellScreen.Book) return;
        int slot = request.Slot;
        switch (request.Act)
        {
            case "browse" when request.Id is string id: Browse(id); break;
            case "assign" when request.Id is string id: Assign(slot, id); break;
            case "remove" when slot is >= 1 and <= Count: wheel.Put(slot, null); break;
            case "select": Choose(Inspected); break;
            case "hand" when Enum.TryParse(request.Id, out CastHands hand) && Enum.IsDefined(hand): SetHand(hand); break;
        }
    }

    internal void Input(PlayerControls controls, PhysicalInputState keys, bool opening)
    {
        if (!Open) return;
        if (keys.Pressed(KeyboardControl.Escape) || keys.Pressed(ControllerButton.Button1) ||
            keys.Pressed(KeyboardControl.Backspace) || (Screen == SpellScreen.Wheel && controls.Dropped(WheelKey)))
        {
            Close();
            return;
        }
        if (Screen == SpellScreen.Wheel)
        {
            if (keys.Pressed(PointerButton.Secondary)) { Close(); return; }
            Vector2 stick = new(keys.Axis(ControllerAxis.Axis2), keys.Axis(ControllerAxis.Axis3));
            if (stick.LengthSquared() > .14f)
            {
                usingStick = true;
                Aim(stick);
            }
            else if (keys.PointerDelta != default)
            {
                if (usingStick) pointer = default;
                usingStick = false;
                pointer += keys.PointerDelta;
                if (pointer.LengthSquared() > 10000) pointer = Vector2.Normalize(pointer) * 100;
                if (pointer.Length() < 14) Point(0);
                else Aim(pointer);
            }
        }
        if (!opening && controls.Pressed(BookKey))
        {
            if (Screen == SpellScreen.Book) Close();
            else Show(SpellScreen.Book);
            return;
        }

        bool Pressed(KeyboardControl key, ControllerButton pad) => keys.Pressed(key) || keys.Pressed(pad);
        int horizontal = Pressed(KeyboardControl.ArrowRight, ControllerButton.Button15) ? 1 :
            Pressed(KeyboardControl.ArrowLeft, ControllerButton.Button14) ? -1 : 0;
        bool confirm = Pressed(KeyboardControl.Enter, ControllerButton.Button0);
        if (Screen == SpellScreen.Book)
        {
            int step = Pressed(KeyboardControl.ArrowDown, ControllerButton.Button13) ? 1 :
                Pressed(KeyboardControl.ArrowUp, ControllerButton.Button12) ? -1 : 0;
            if (step != 0) Browse(Names[(Array.IndexOf(Names, Inspected) + step + Names.Length) % Names.Length]);
            if (keys.Pressed(ControllerButton.Button4)) horizontal = -1;
            if (keys.Pressed(ControllerButton.Button5)) horizontal = 1;
            if (horizontal != 0) Point(NextSlot(horizontal));
            if (keys.Pressed(ControllerButton.Button2) && Highlight > 0) Assign(Highlight, Inspected);
            if (Highlight > 0 && (keys.Pressed(KeyboardControl.Delete) || keys.Pressed(ControllerButton.Button3)))
                wheel.Put(Highlight, null);
            if (confirm) { Choose(Inspected); return; }
        }
        else
        {
            if (controls.Pressed(PlayerCasting.Previous)) horizontal = -1;
            if (controls.Pressed(PlayerCasting.Next)) horizontal = 1;
            if (horizontal != 0)
            {
                for (int i = 0; i < Count; i++)
                {
                    Point(NextSlot(horizontal));
                    if (At(Highlight) is not null) break;
                }
            }
        }
        for (int i = 1; i <= Count; i++)
        {
            if (!keys.Pressed(KeyboardControl.Digit1 + (uint)(i - 1))) continue;
            if (Screen == SpellScreen.Book) Assign(i, Inspected);
            else Point(i);
        }
        if (controls.Pressed(PlayerCasting.ChangeHand)) CycleHand();
        if (Screen == SpellScreen.Wheel && (controls.Released(WheelKey) || confirm))
        {
            if (At(Highlight) is not null) wheel.Press(Highlight);
            else Close();
        }
    }

    private int NextSlot(int by) => Highlight == 0 ? (by > 0 ? 1 : Count) : (Highlight - 1 + by + Count) % Count + 1;

    private void Aim(Vector2 vector)
    {
        float angle = MathF.Atan2(vector.X, -vector.Y);
        Point(((int)MathF.Round(angle * Count / MathF.Tau) + Count) % Count + 1);
    }

    internal string?[] Slots() => Enumerable.Range(1, Count).Select(At).ToArray();

    internal uint Write(UiValueBuilder v, PlayerControls keys)
    {
        uint[] list = new uint[Names.Length];
        for (int i = 0; i < Names.Length; i++)
        {
            string id = Names[i];
            var s = world.Spells[id];
            var hand = Candidate == id && preview.HasValue ? preview.Value : Hand(id);
            var power = world.Spells.Power(PlayerCasting.Mask(hand));
            list[i] = v.Object(("id", v.String(id)), ("slot", v.Number(Find(id))),
                ("hand", v.String(hand.ToString())), ("requiresBoth", v.Boolean(s.Needs == Hands.Both)),
                ("power", v.Number(Math.Round(power * 100))),
                ("cost", v.Number(s.Cost)), ("warning", v.Number(s.Warning)),
                ("damage", v.Number(s.Damage * power)), ("reach", v.Number(s.Reach)), ("radius", v.Number(s.Radius)),
                ("every", v.Number(s.Every)), ("longest", v.Number(s.Longest)),
                ("facing", v.Number(id == Shield ? Math.Round(world.Spells.ShieldArc(power) * 360 / Math.PI) : 0)));
        }
        return v.Object(("mode", v.String(Screen == SpellScreen.Book ? "book" : "wheel")),
            ("spells", v.Array(list)), ("selected", v.String(casting.Name)), ("inspected", v.String(Inspected)),
            ("point", v.Number(Highlight)), ("focus", v.Number(Math.Round(world.FocusOf(world.Player), 1))),
            ("maximum", v.Number(world.Living.Amount(world.Player, world.Living.Focus.Track, maximum: true))),
            ("grip", v.String(Grip.ToString())), ("weapon", v.String(casting.Selected ? "Spell hands" : ChaosArmory.DisplayItemName(world.Armory.Selected))),
            ("bookKey", v.String(keys.Label(BookKey))), ("wheelKey", v.String(keys.Label(WheelKey))),
            ("handKey", v.String(keys.Label(PlayerCasting.ChangeHand))), ("drawKey", v.String(PlayerCasting.ToggleKey(keys))),
            ("castKey", v.String(keys.Label(PlayerCasting.Weave))), ("controller", v.Boolean(keys.OnController)));
    }
}

internal sealed record FolioRequest(string Act, string? Id = null, int Slot = 0);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(FolioRequest))]
internal sealed partial class SpellFolioJson : JsonSerializerContext;
