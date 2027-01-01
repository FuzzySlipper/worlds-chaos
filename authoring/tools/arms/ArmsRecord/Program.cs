using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Chaos.Field;
using Chaos.Range;
using Rusty.Engine;

// ArmsRecord <content folder> <output folder>
// One take for each pose and action: the weapon's place in view space and every joint of its model, in that model's space.
string content = args[0], output = args[1];
Directory.CreateDirectory(output);
Recorder recorder = new(Path.Combine(content, "atelier"));
Takes.All(recorder);
recorder.Save(output);
Console.WriteLine($"{recorder.Count} takes, {recorder.Frames} frames");

internal sealed class Rig
{
    private readonly Vector3[] rest;
    internal AnimationJointInfo[] Joints { get; }
    internal string Name { get; }

    internal Rig(string folder, string name)
    {
        Name = name;
        byte[] raw = File.ReadAllBytes(Path.Combine(folder, name + ".glb"));
        JsonNode glb = JsonNode.Parse(raw.AsSpan(20, BitConverter.ToInt32(raw, 12)))!;
        JsonArray nodes = glb["nodes"]!.AsArray();
        int[] skin = glb["skins"]![0]!["joints"]!.AsArray().Select(n => (int)n!).ToArray();
        Joints = new AnimationJointInfo[skin.Length];
        rest = new Vector3[skin.Length];
        uint[] parent = Enumerable.Repeat(uint.MaxValue, skin.Length).ToArray();
        for (int i = 0; i < skin.Length; i++)
            foreach (JsonNode? child in nodes[skin[i]]!["children"]?.AsArray() ?? [])
                if (Array.IndexOf(skin, (int)child!) is >= 0 and int at) parent[at] = (uint)i;
        for (int i = 0; i < skin.Length; i++)
        {
            JsonNode node = nodes[skin[i]]!;
            if (node["rotation"] is not null || node["scale"] is not null) throw new InvalidDataException($"{name}: {node["name"]} is turned at rest");
            float[] move = node["translation"]?.AsArray().Select(v => (float)v!).ToArray() ?? [0, 0, 0];
            rest[i] = new(move[0], move[1], move[2]);
            Joints[i] = new((string)node["name"]!, parent[i]);
            if (parent[i] != uint.MaxValue && parent[i] >= i) throw new InvalidDataException($"{name}: a joint comes before its parent");
        }
    }

    // What the Engine does with these overrides: every joint after its parent, a placed joint where it is put.
    internal (Vector3 At, Quaternion Turn, float Scale)[] Evaluate(ReadOnlySpan<JointOverride> overrides)
    {
        var model = new (Vector3 At, Quaternion Turn, float Scale)[rest.Length];
        for (int i = 0; i < rest.Length; i++)
        {
            var up = Joints[i].Parent == uint.MaxValue ? (At: Vector3.Zero, Turn: Quaternion.Identity, Scale: 1f) : model[Joints[i].Parent];
            Vector3 at = up.At + Vector3.Transform(rest[i] * up.Scale, up.Turn);
            Quaternion turn = up.Turn;
            float scale = up.Scale;
            foreach (ref readonly JointOverride o in overrides)
            {
                if (o.Joint != i) continue;
                if (o.OverrideRotation)
                {
                    Quaternion to = o.Space == PoseSpace.Model ? o.Rotation : up.Turn * o.Rotation;
                    turn = Quaternion.Normalize(Quaternion.Slerp(turn, to, o.Weight));
                }
                if (o.OverrideTranslation)
                    at = Vector3.Lerp(at, o.Space == PoseSpace.Model ? o.Translation : up.At + Vector3.Transform(o.Translation * up.Scale, up.Turn), o.Weight);
                if (o.OverrideScale) scale = up.Scale * float.Lerp(1, o.Scale, o.Weight);
            }
            model[i] = (at, turn, scale);
        }
        return model;
    }
}

internal readonly record struct Shot(Transform Hold, ReadOnlyMemory<JointOverride> Joints);

internal sealed class Recorder(string folder)
{
    private readonly Dictionary<string, Rig> rigs = [];
    private readonly List<(string Name, string Model, float[] Times, List<float> Data, bool Loop, Dictionary<string, float> Cues)> takes = [];
    internal int Count => takes.Count;
    internal int Frames => takes.Sum(t => t.Times.Length);

    internal Rig Rig(string name) => rigs.TryGetValue(name, out Rig? rig) ? rig : rigs[name] = new(folder, name);

    internal void Pose(string name, string model, Func<Shot> at) => Take(name, model, [0], _ => at());

    /// <summary>Steps an action from its start to its end, and keeps each frame.</summary>
    internal void Action(string name, string model, float length, Action<float> step, Func<Shot> at, Dictionary<string, float>? cues = null, bool loop = false, float rate = 240)
    {
        int count = (int)MathF.Round(length * rate);
        float dt = length / count;
        // The last frame is the pose just before the action ends, which is where it ends.
        float[] times = Enumerable.Range(0, count + 1).Select(i => i * dt).ToArray();
        Take(name, model, times, i =>
        {
            if (i > 0) step(i == count && !loop ? dt * .999f : dt);
            return at();
        }, loop, cues);
    }

    private void Take(string name, string model, float[] times, Func<int, Shot> at, bool loop = false, Dictionary<string, float>? cues = null)
    {
        Rig rig = Rig(model);
        List<float> data = new(times.Length * (rig.Joints.Length + 1) * 8);
        void Put(Vector3 p, Quaternion q, float s) => data.AddRange([p.X, p.Y, p.Z, q.X, q.Y, q.Z, q.W, s]);
        for (int i = 0; i < times.Length; i++)
        {
            Shot shot = at(i);
            Put(shot.Hold.Translation, shot.Hold.Rotation, 1);
            foreach (var (p, q, s) in rig.Evaluate(shot.Joints.Span)) Put(p, q, s);
        }
        takes.Add((name, model, times, data, loop, cues ?? []));
    }

    internal void Save(string output)
    {
        using FileStream bytes = File.Create(Path.Combine(output, "takes.bin"));
        JsonArray list = [];
        foreach (var take in takes)
        {
            list.Add(new JsonObject
            {
                ["name"] = take.Name,
                ["model"] = take.Model,
                ["offset"] = bytes.Position,
                ["length"] = take.Times[^1],
                ["frames"] = take.Times.Length,
                ["loop"] = take.Loop,
                ["cues"] = new JsonObject(take.Cues.Select(c => KeyValuePair.Create(c.Key, (JsonNode?)c.Value))),
            });
            bytes.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(take.Data)));
        }
        JsonObject models = new(rigs.Select(r => KeyValuePair.Create(r.Key, (JsonNode?)new JsonArray(r.Value.Joints.Select(j => (JsonNode?)j.Id).ToArray()))));
        File.WriteAllText(Path.Combine(output, "takes.json"),
            new JsonObject { ["models"] = models, ["takes"] = list }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
    }
}

internal static class Takes
{
    private const float Lens = FieldKit.VerticalFieldOfView;

    private static Transform Held(FieldItem item, bool aim = false, float guard = 0, bool bayonet = false)
    {
        FieldKit kit = new(item);
        kit.Pose(1, 0, false, aim, bayonet, advanceDraw: false, guardHeight: 0, includeSway: false);
        return kit.Pose(1, 0, false, aim, bayonet, advanceDraw: false, guardHeight: guard, includeSway: false);
    }

    internal static void All(Recorder to)
    {
        Sabre(to);
        Tools(to);
        Fists(to);
        Carbine(to);
        Flintlocks(to);
        Revolver(to);
        OpenHands(to);
    }

    private static void Sabre(Recorder to)
    {
        Transform carry = Held(FieldItem.Sword);
        // ChaosCountryArms turns the raised sabre a little further into a ward.
        Transform raised = Held(FieldItem.Sword, aim: true, guard: 1);
        Transform ward = new(raised.Translation + Vector3.Transform(new(-.12f, -.03f, -.04f), raised.Rotation),
            raised.Rotation * Quaternion.CreateFromYawPitchRoll(.14f, -.08f, .58f), Vector3.One);
        to.Pose("sabre_idle", "sword", () => new(carry, new Chaos.Field.Sabre(to.Rig("sword").Joints).Pose(carry)));
        to.Pose("sabre_guard", "sword", () => new(ward, new Chaos.Field.Sabre(to.Rig("sword").Joints).Pose(ward)));
        foreach (SwordStroke stroke in Enum.GetValues<SwordStroke>())
        {
            Chaos.Field.Sabre sabre = new(to.Rig("sword").Joints);
            sabre.Begin(stroke);
            to.Action($"sabre_{stroke.ToString().ToLowerInvariant()}", "sword", sabre.Duration, sabre.Step, () => At(sabre.Hold(carry), sabre.Pose),
                new() { ["contact"] = sabre.Contact, ["link"] = sabre.Contact + .16f });
        }
        // A second cut carried straight on from the first.
        foreach ((SwordStroke first, SwordStroke next) in new[] { (SwordStroke.Forehand, SwordStroke.Backhand), (SwordStroke.Backhand, SwordStroke.Forehand) })
        {
            Chaos.Field.Sabre sabre = new(to.Rig("sword").Joints);
            sabre.Begin(first);
            float link = sabre.Contact + .16f;
            for (int i = 0; i < 100; i++) sabre.Step(link / 100);
            sabre.Step(.0001f);
            sabre.Begin(next);
            to.Action($"sabre_{next.ToString().ToLowerInvariant()}_linked", "sword", sabre.Duration, sabre.Step, () => At(sabre.Hold(carry), sabre.Pose),
                new() { ["contact"] = sabre.Contact, ["link"] = link });
        }
    }

    private static Shot At(Transform hold, Func<Transform, ReadOnlyMemory<JointOverride>> pose) => new(hold, pose(hold).ToArray());

    private static void Tools(Recorder to)
    {
        Transform carry = Held(FieldItem.Pickaxe), block = Held(FieldItem.Pickaxe, aim: true, guard: 1);
        PickaxeSwing pick = new(to.Rig("pickaxe").Joints);
        to.Pose("pickaxe_idle", "pickaxe", () => At(carry, h => pick.Pose(h)));
        to.Pose("pickaxe_guard", "pickaxe", () => At(block, h => pick.Pose(h, 1)));
        pick.Input(press: true, hold: false);
        to.Action("pickaxe_swing", "pickaxe", PickaxeSwing.Duration, pick.Step, () => At(pick.Hold(carry), h => pick.Pose(h)),
            new() { ["catch"] = PickaxeSwing.Catch, ["contact"] = PickaxeSwing.Contact, ["gather"] = PickaxeSwing.Gather });

        Transform low = Held(FieldItem.Sledgehammer), cross = Held(FieldItem.Sledgehammer, aim: true, guard: 1);
        SledgehammerSwing sledge = new(to.Rig("sledgehammer").Joints);
        to.Pose("sledge_idle", "sledgehammer", () => At(low, h => sledge.Pose(h)));
        to.Pose("sledge_guard", "sledgehammer", () => At(cross, h => sledge.Pose(h, 1)));
        sledge.Begin(SledgeStroke.Overhead);
        to.Action("sledge_overhead", "sledgehammer", SledgehammerSwing.Duration, sledge.Step, () => At(sledge.Hold(low), h => sledge.Pose(h)),
            new() { ["catch"] = SledgehammerSwing.Catch, ["contact"] = SledgehammerSwing.Contact, ["gather"] = SledgehammerSwing.Gather });
        SledgehammerSwing sweep = new(to.Rig("sledgehammer").Joints);
        sweep.Begin(SledgeStroke.Sweep);
        to.Action("sledge_sweep", "sledgehammer", SledgehammerSwing.SweepDuration, sweep.Step, () => At(sweep.Hold(low), h => sweep.Pose(h)),
            new() { ["contact"] = SledgehammerSwing.SweepContact });
    }

    private static void Fists(Recorder to)
    {
        Transform none = Held(FieldItem.Fists);
        to.Pose("fists_idle", "fists", () => At(none, h => new Chaos.Field.Fists(to.Rig("fists").Joints).Pose(h, 0)));
        to.Pose("fists_guard", "fists", () => At(none, h => new Chaos.Field.Fists(to.Rig("fists").Joints).Pose(h, 1)));
        to.Pose("fists_offguard", "fists", () => At(none, h => new Chaos.Field.Fists(to.Rig("fists").Joints).Pose(h, 1, offHandOnly: true)));
        foreach (Punch punch in Enum.GetValues<Punch>())
        {
            Chaos.Field.Fists fists = new(to.Rig("fists").Joints);
            fists.Begin(punch);
            to.Action($"fists_{punch.ToString().ToLowerInvariant()}", "fists", fists.Duration, fists.Step, () => At(none, h => fists.Pose(h, 0)),
                new() { ["contact"] = fists.Contact });
        }
    }

    private static ReadOnlyMemory<JointOverride> Carbine(SupportHand hand, CarbineShot shot, Transform hold, float aim, float guard = 0) =>
        hand.Pose(hold, aim, null, Vector3.Zero, -Vector3.UnitZ, Lens, shot, guard);

    private static void Carbine(Recorder to)
    {
        ReadOnlyMemory<AnimationJointInfo> rig = to.Rig("carbine").Joints;
        Transform carry = Held(FieldItem.Carbine), sights = Held(FieldItem.Carbine, aim: true), block = Held(FieldItem.Carbine, aim: true, guard: 1);
        foreach (bool blade in new[] { false, true })
        {
            string with = blade ? "_bayonet" : "";
            Transform ready = Held(FieldItem.Carbine, bayonet: blade);
            (SupportHand, CarbineShot) Fresh()
            {
                SupportHand hand = new(rig);
                hand.Bayonet.SetMounted(blade);
                return (hand, new(rig));
            }
            {
                var (hand, shot) = Fresh();
                to.Pose($"carbine_idle{with}", "carbine", () => At(ready, h => Carbine(hand, shot, h, 0)));
            }
            {
                var (hand, shot) = Fresh();
                shot.BeginReload(blade);
                to.Action($"carbine_reload{with}", "carbine", CarbineShot.ReloadDuration, shot.Step, () => At(shot.Hold(ready, 0), h => Carbine(hand, shot, h, 0)),
                    new() { ["feed"] = GunReload.Feed - GunReload.CarbineStart, ["rammed"] = GunReload.Rammed - GunReload.CarbineStart, ["capped"] = GunReload.Capped - GunReload.CarbineStart }, rate: 120);
            }
            {
                var (hand, shot) = Fresh();
                hand.Melee.Begin(mounted: blade);
                to.Action(blade ? "carbine_thrust" : "carbine_stock", "carbine", hand.Melee.Duration, hand.Melee.Step,
                    () => At(hand.Melee.Hold(ready), h => Carbine(hand, shot, h, 0)), new() { ["contact"] = hand.Melee.Contact });
            }
        }
        foreach ((bool aim, bool blade) in new[] { (false, false), (true, false), (false, true) })
        {
            SupportHand hand = new(rig);
            hand.Bayonet.SetMounted(blade);
            CarbineShot shot = new(rig);
            Transform from = aim ? sights : blade ? Held(FieldItem.Carbine, bayonet: true) : carry;
            float thumb = aim ? 1 : 0;
            if (aim) to.Pose("carbine_aim", "carbine", () => At(sights, h => Carbine(new(rig), new(rig), h, 1)));
            shot.Begin();
            to.Action(aim ? "carbine_aim_fire" : blade ? "carbine_fire_bayonet" : "carbine_fire", "carbine", CarbineShot.Duration, shot.Step, () => At(shot.Hold(from, thumb), h => Carbine(hand, shot, h, thumb)),
                new() { ["fire"] = CarbineShot.Strike });
        }
        to.Pose("carbine_guard", "carbine", () => At(block, h => Carbine(new(rig), new(rig), h, 1, 1)));
        foreach (bool fix in new[] { true, false })
        {
            // The armory has already changed its mind when the hands start, so the rifle waits in the carry it will end in.
            SupportHand fit = new(rig);
            fit.Bayonet.SetMounted(!fix);
            fit.Bayonet.Begin();
            Transform end = Held(FieldItem.Carbine, bayonet: fix);
            to.Action(fix ? "carbine_fix_bayonet" : "carbine_unfix_bayonet", "carbine", fix ? RifleBayonet.Duration : RifleBayonet.Duration / RifleBayonet.Unfix,
                fit.Bayonet.Step, () => At(fit.Bayonet.Hold(end), h => Carbine(fit, new(rig), h, 0)), rate: 120);
        }
    }

    private static void Flintlocks(Recorder to)
    {
        foreach (bool pistol in new[] { true, false })
        {
            string model = pistol ? "flint-pistol" : "flint-rifle", name = pistol ? "flintpistol" : "flintrifle";
            FieldItem item = pistol ? FieldItem.FlintPistol : FieldItem.FlintRifle;
            ReadOnlyMemory<AnimationJointInfo> rig = to.Rig(model).Joints;
            Transform carry = Held(item), sights = Held(item, aim: true), block = Held(item, aim: true, guard: 1);
            to.Pose($"{name}_idle", model, () => At(carry, h => new FlintlockShot(rig, pistol).Pose(h, 0)));
            to.Pose($"{name}_aim", model, () => At(sights, h => new FlintlockShot(rig, pistol).Pose(h, 1)));
            to.Pose($"{name}_guard", model, () => At(block, h => new FlintlockShot(rig, pistol).Pose(h, 1, 1)));
            foreach (bool aim in new[] { false, true })
            {
                FlintlockShot shot = new(rig, pistol);
                shot.Begin();
                Transform from = aim ? sights : carry;
                float thumb = aim ? 1 : 0;
                to.Action($"{name}{(aim ? "_aim" : "")}_fire", model, FlintlockShot.Duration, shot.Step, () => At(shot.Hold(from, thumb), h => shot.Pose(h, thumb)),
                    new() { ["fire"] = FlintlockShot.Strike });
            }
            foreach (bool blade in pistol ? new[] { false } : new[] { false, true })
            {
                FlintlockShot loading = new(rig, pistol);
                loading.Rifle?.Bayonet.SetMounted(blade);
                Transform ready = Held(item, bayonet: blade);
                loading.BeginReload();
                to.Action($"{name}_reload{(blade ? "_bayonet" : "")}", model, loading.ReloadDuration, loading.Step, () => At(loading.Hold(ready, 0), h => loading.Pose(h, 0)), rate: 120);
            }
            if (pistol)
            {
                FlintlockShot gun = new(rig, pistol);
                gun.Whip!.Begin();
                to.Action($"{name}_whip", model, gun.Whip.Duration, gun.Whip.Step, () => At(gun.Whip.Hold(carry), h => gun.Pose(h, 0)), new() { ["contact"] = gun.Whip.Contact });
            }
            else
            {
                Transform fixedCarry = Held(item, bayonet: true);
                foreach (bool thrust in new[] { false, true })
                {
                    FlintlockShot gun = new(rig, pistol);
                    gun.Rifle!.Bayonet.SetMounted(thrust);
                    gun.Rifle.Melee.Begin(mounted: thrust);
                    Transform ready = thrust ? fixedCarry : carry;
                    to.Action($"{name}_{(thrust ? "thrust" : "stock")}", model, gun.Rifle.Melee.Duration, gun.Rifle.Melee.Step,
                        () => At(gun.Rifle.Melee.Hold(ready), h => gun.Pose(h, 0)), new() { ["contact"] = gun.Rifle.Melee.Contact });
                }
                FlintlockShot fixedShot = new(rig, pistol);
                fixedShot.Rifle!.Bayonet.SetMounted(true);
                fixedShot.Begin();
                to.Action($"{name}_fire_bayonet", model, FlintlockShot.Duration, fixedShot.Step, () => At(fixedShot.Hold(fixedCarry, 0), h => fixedShot.Pose(h, 0)),
                    new() { ["fire"] = FlintlockShot.Strike });
                foreach (bool fix in new[] { true, false })
                {
                    FlintlockShot fit = new(rig, pistol);
                    fit.Rifle!.Bayonet.SetMounted(!fix);
                    fit.Rifle.Bayonet.Begin();
                    Transform end = fix ? fixedCarry : carry;
                    to.Action($"{name}_{(fix ? "fix" : "unfix")}_bayonet", model, fix ? RifleBayonet.Duration : RifleBayonet.Duration / RifleBayonet.Unfix,
                        fit.Rifle.Bayonet.Step, () => At(fit.Rifle.Bayonet.Hold(end), h => fit.Pose(h, 0)), rate: 120);
                }
                to.Pose($"{name}_idle_bayonet", model, () => At(fixedCarry, h =>
                {
                    FlintlockShot gun = new(rig, pistol);
                    gun.Rifle!.Bayonet.SetMounted(true);
                    return gun.Pose(h, 0);
                }));
            }
        }
    }

    private static void Revolver(Recorder to)
    {
        ReadOnlyMemory<AnimationJointInfo> gun = to.Rig("pistol").Joints, tool = to.Rig("loader").Joints;
        Transform carry = Held(FieldItem.Pistol), sights = Held(FieldItem.Pistol, aim: true), block = Held(FieldItem.Pistol, aim: true, guard: 1);
        ReadOnlyMemory<JointOverride> Still()
        {
            RevolverReload still = new(gun, tool);
            still.Pose(carry);
            return still.Gun;
        }
        to.Pose("revolver_idle", "pistol", () => At(carry, _ => Still()));
        to.Pose("revolver_aim", "pistol", () => At(sights, _ => Still()));
        to.Pose("revolver_guard", "pistol", () => At(block, _ => Still()));
        foreach (bool aim in new[] { false, true })
        {
            RevolverShot shot = new(gun, new RevolverCylinder());
            shot.Begin();
            Transform from = aim ? sights : carry;
            to.Action(aim ? "revolver_aim_fire" : "revolver_fire", "pistol", RevolverShot.Duration, shot.Step, () => At(shot.Hold(from, aim ? 1 : 0), _ => shot.Pose()),
                new() { ["fire"] = RevolverShot.Strike });
        }
        RevolverShot hit = new(gun, new RevolverCylinder());
        hit.Whip.Begin();
        to.Action("revolver_whip", "pistol", hit.Whip.Duration, hit.Whip.Step, () => At(hit.Whip.Hold(carry), hit.WhipPose), new() { ["contact"] = hit.Whip.Contact });

        // The left hand and the loader are a model of their own, drawn where the gun is.
        Dictionary<string, float> cues = new() { ["eject"] = GunReload.Eject, ["seat"] = GunReload.Seat };
        RevolverReload right = new(gun, tool), left = new(gun, tool);
        right.Begin();
        left.Begin();
        to.Action("revolver_reload", "pistol", RevolverReload.Duration, right.Step, () => At(right.Hold(carry), h => { right.Pose(h); return right.Gun; }), cues);
        ReadOnlyMemory<JointOverride> last = default;
        to.Action("revolver_reload_left", "loader", RevolverReload.Duration, left.Step, () => At(left.Hold(carry), h =>
        {
            left.Pose(h);
            if (left.ShowLoader) last = left.Left.ToArray();
            return left.ShowLoader ? last : new[] { JointOverride.LocalScale(0, 0) };
        }), cues);
    }

    private static void OpenHands(Recorder to)
    {
        ReadOnlyMemory<AnimationJointInfo> rig = to.Rig("casting").Joints;
        Transform none = Held(FieldItem.Spell);
        foreach (CastHands hands in Enum.GetValues<CastHands>())
        {
            string with = hands == CastHands.Both ? "" : "_" + hands.ToString().ToLowerInvariant();
            SpellCast Fresh()
            {
                SpellCast cast = new(rig);
                cast.Select(hands);
                return cast;
            }
            to.Pose($"cast_idle{with}", "casting", () => At(none, h => Fresh().Pose(h)));
            foreach (CastMotion motion in Enum.GetValues<CastMotion>())
            {
                SpellCast cast = Fresh();
                cast.Begin(motion);
                bool loop = motion == CastMotion.Channel;
                if (loop) cast.Step(SpellCast.Period, held: true);
                to.Action($"cast_{motion.ToString().ToLowerInvariant()}{with}", "casting", loop ? SpellCast.Period : cast.Duration,
                    dt => cast.Step(dt, held: true), () => At(none, h => cast.Pose(h)), loop ? null : new() { ["release"] = cast.Release }, loop);
            }
        }
        HandAction bomb = new(rig);
        to.Pose("bomb_idle", "casting", () => At(none, h => bomb.Pose(h)));
        to.Pose("bomb_carry", "casting", () => At(none, h => bomb.Pose(h, carryingIdle: true)));
        bomb.Begin(HandMotion.Throw);
        to.Action("bomb_throw", "casting", bomb.Duration, dt => bomb.Step(dt, held: false), () => At(bomb.Hold(none), h => bomb.Pose(h)), new() { ["release"] = HandAction.Release });
    }
}
