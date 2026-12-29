using Chaos.World;
using Rusty.Engine.Debugging;
using RustyWorlds.Developing;
using static Chaos.World.ChaosSpells;

namespace Chaos.Range;

internal sealed partial class ChaosRangeDebugModule
{
    private string tuningSpell = Bolt;

    private void MageControls(PageLines page, ChaosWorld w)
    {
        page.Under("Range mage");
        if (w.Mage.Active)
        {
            page.Says(MageStatus());
            page.Button("End mage duel", "range.mage.stop");
        }
        page.Choice("Mage casts", w.Mage.Only ?? "all", Names.Prepend("all").Select(n => (n, $"range.mage.only {n}")));
        var t = w.Mage.Tuning;
        void Slider(string label, string field, double value, double min, double max, double step, string unit) =>
            page.Slider(label, $"range.mage.set {field} {PageLines.Value}", value, min, max, step, unit);
        Slider("Casting distance", "distance", t.Distance, 3, 14, .5, "m");
        Slider("Wait between spells", "wait", t.Wait, 0, 10, .1, "s");
        Slider("Extra wait up to", "extra", t.ExtraWait, 0, 5, .1, "s");
        Slider("Fireball chance", "fireball", t.FireballChance * 100, 0, 100, 5, "%");
        Slider("Beam chance", "beam", t.BeamChance * 100, 0, 100, 5, "%");
        Slider("Try a shield", "shield", t.ShieldChance * 100, 0, 100, 5, "%");
        Slider("Mage weight", "weight", t.Weight, .2, 4, .1, "");
        page.Choice("Tune spell", tuningSpell, Names.Select(n => (n, $"range.mage.tune {n}")));
        var spell = w.Spells[tuningSpell];
        Slider("Cast", tuningSpell + ".warning", spell.Warning, .1, 4, .05, "s");
        Slider("Recover", tuningSpell + ".recovery", spell.Recovery, .1, 3, .05, "s");
        Slider("Focus per payment", tuningSpell + ".cost", spell.Cost, 0, 40, .5, "");
        if (tuningSpell != Shield) Slider("Damage", tuningSpell + ".damage", spell.Damage, .1, 20, .1, "hp");
        if (spell.Every > 0)
        {
            Slider("Time between beats", tuningSpell + ".every", spell.Every, .05, 2, .05, "s");
            Slider("Longest channel", tuningSpell + ".longest", spell.Longest, .5, 30, .5, "s");
        }
        else Slider("Flight speed", tuningSpell + ".speed", spell.Speed, 4, 60, 1, "m/s");
        if (tuningSpell == Beam)
        {
            Slider("Beam reach", "beam.reach", spell.Reach, 3, 30, .5, "m");
            Slider("Beam turn", "beam.turn", spell.Turn, 0, 360, 5, "°/s");
        }
        if (tuningSpell == Fireball) Slider("Burst radius", "fireball.radius", spell.Radius, .5, 5, .1, "m");
        page.Button("Restore spell defaults", "range.mage.defaults");
    }

    [DebugCommand("range.mage.start", Description = "Visit the firing range and duel one mage using the current weapon.")]
    public string StartMage()
    {
        jumpToRange();
        var w = getWorld();
        w.Mage.Start();
        w.SetNotice("Range mage · Dodge the beam and fireball. A stagger interrupts his cast.");
        return MageStatus();
    }

    [DebugCommand("range.mage.stop", Description = "Dismiss the range mage and disarm his practice shots.")]
    public string StopMage()
    {
        getWorld().Mage.Stop();
        return "Mage duel ended.";
    }

    [DebugCommand("range.mage", Description = "Show the range mage's action, target and resources.")]
    public string MageStatus()
    {
        var w = getWorld();
        var id = w.Mage.Who;
        if (!w.Mage.Active || w.TryDoingOf(id) is not { } doing) return "Mage duel off.";
        float distance = System.Numerics.Vector3.Distance(w.PlayerSceneFeet, w.Roster.StandingOf(id).Feet);
        int flying = 0;
        foreach (ref readonly var shot in w.Strikes.Shots)
            if (shot.By == id && !w.Spells.Stopped(shot.Attack)) flying++;
        return FormattableString.Invariant($"Mage {doing.Is} {doing.Attack?.Name} {doing.Into:0.00}s · {distance:0.0}m · HP {w.HealthOf(id):0.##} · focus {w.FocusOf(id):0.#} · you {w.PlayerHealth:0.##} hp · {flying} flying");
    }

    [DebugCommand("range.mage.only", Description = "Choose all, bolt, fireball, beam or shield for the next cast.")]
    public string MageOnly(string spell)
    {
        if (spell != "all" && !Names.Contains(spell)) return "Choose all, bolt, fireball, beam or shield.";
        getWorld().Mage.Choose(spell == "all" ? null : spell);
        return $"Mage casts {spell}.";
    }

    [DebugCommand("range.mage.tune", Description = "Select a spell for the Range sliders.")]
    public string MageTune(string spell)
    {
        if (Names.Contains(spell)) tuningSpell = spell;
        return tuningSpell;
    }

    [DebugCommand("range.mage.defaults", Description = "Restore the original spell and mage numbers.")]
    public string MageDefaults()
    {
        getWorld().Spells.Defaults();
        return MageOnly("all");
    }

    [DebugCommand("range.mage.set", Description = "Adjust a mage dial or spell field, e.g. beam.turn 40.")]
    public string MageSet(string field, float value)
    {
        if (!float.IsFinite(value)) return "Choose a finite number.";
        var spells = getWorld().Spells;
        var mage = spells.Book.Mage;
        float In(float low, float high) => Math.Clamp(value, low, high);
        float share = In(0, 100) / 100;
        int dot = field.IndexOf('.');
        if (dot > 0 && spells.Book.Spells.TryGetValue(field[..dot], out var s))
        {
            var changed = field[(dot + 1)..] switch
            {
                "warning" => s with { Warning = In(.1f, 4) },
                "recovery" => s with { Recovery = In(.1f, 3) },
                "cost" => s with { Cost = In(0, 40) },
                "damage" when field[..dot] != Shield => s with { Damage = In(.1f, 20) },
                "speed" when s.Speed > 0 => s with { Speed = In(4, 60) },
                "every" when s.Every > 0 => s with { Every = In(.05f, 2) },
                "longest" when s.Every > 0 => s with { Longest = In(.5f, 30) },
                "reach" when field == "beam.reach" => s with { Reach = In(3, 30) },
                "turn" when field == "beam.turn" => s with { Turn = In(0, 360) },
                "radius" when field == "fireball.radius" => s with { Radius = In(.5f, 5) },
                _ => null
            };
            if (changed is null) return "Unknown spell dial.";
            spells.Book.Spells[field[..dot]] = changed;
        }
        else
        {
            var changed = field switch
            {
                "distance" => mage with { Distance = In(3, 14) },
                "wait" => mage with { Wait = In(0, 10) },
                "extra" => mage with { ExtraWait = In(0, 5) },
                "weight" => mage with { Weight = In(.2f, 4) },
                "fireball" => mage with { FireballChance = share, BeamChance = Math.Min(1 - share, mage.BeamChance) },
                "beam" => mage with { BeamChance = share, FireballChance = Math.Min(1 - share, mage.FireballChance) },
                "shield" => mage with { ShieldChance = share },
                _ => null
            };
            if (changed is null) return "Unknown mage dial.";
            spells.Tune(changed);
        }
        return $"Changed {field}.";
    }
}
