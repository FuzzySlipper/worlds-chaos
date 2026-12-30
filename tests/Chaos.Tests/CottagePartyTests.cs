using System.Numerics;
using Chaos.Field;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;

namespace Chaos.Tests;

public sealed class CottagePartyTests(CottagePartyTests.ReadOnlyCottageFixture readOnly)
    : IClassFixture<CottagePartyTests.ReadOnlyCottageFixture>
{
    public sealed class ReadOnlyCottageFixture : IDisposable
    {
        internal static EngineTestHost CreateHost() => CountryWeaponInput.CreateHost();

        private readonly EngineTestHost host;
        private readonly ChaosProduct game;

        public ReadOnlyCottageFixture()
        {
            host = CreateHost();
            game = host.Call(engine => ChaosProduct.CreateCountry(engine, includeTrees: false));
            Cottage = host.Call(_ => game.Country.StartCottage());
        }

        internal Chaos.Voxels.ChaosCottage Cottage { get; }
        internal EngineTestHost Host => host;
        internal Chaos.Voxels.ChaosVoxelCountry Country => game.Country;

        public void Dispose()
        {
            host.Call(_ => game.Dispose());
            host.Dispose();
        }
    }
    [Fact]
    public void Raising_the_inspected_rifle_clears_the_thumb_and_keeps_both_sights_on_axis()
    {
        FieldKit gun = new();
        gun.ToggleInspect();
        Transform turned = gun.Pose(.6f, 1, false, false);
        Assert.True(turned.Rotation.Y > .35f);
        Transform aimed = gun.Pose(.6f, 2, true, true);
        Assert.False(gun.Inspecting);
        Assert.Equal(1f, gun.ThumbRoll);
        foreach (float z in new[] { -.0465f, -.52f })
        {
            Vector3 sight = Vector3.Transform(new Vector3(0, .0272f, z), aimed.Rotation) + aimed.Translation;
            Assert.Equal(0, sight.X, .0001f);
            Assert.Equal(0, sight.Y, .0001f);
        }
        gun.ToggleSling();
        gun.Pose(.5f, 3, true, false);
        Assert.False(gun.Visible);
        gun.ToggleInspect();
        gun.Pose(.6f, 4, false, false);
        Assert.True(gun.Visible && gun.Inspecting);
    }

    [Fact]
    public void Cycling_keeps_the_inspection_pose_and_swaps_only_below_the_frame()
    {
        FieldKit kit = new();
        kit.ToggleInspect();
        kit.Pose(1, 0, false, false);
        foreach (FieldItem next in new[] { FieldItem.Pistol, FieldItem.Pickaxe, FieldItem.Sledgehammer, FieldItem.Bomb, FieldItem.FlintPistol, FieldItem.FlintRifle, FieldItem.Spell, FieldItem.Hands, FieldItem.Fists, FieldItem.Sword, FieldItem.Carbine })
        {
            FieldItem old = kit.Showing;
            kit.Cycle(1);
            kit.Pose(.08f, 1, false, false);
            Assert.Equal(old, kit.Showing);
            kit.Pose(.12f, 1.12, false, false);
            Assert.False(kit.Visible);
            Assert.Equal(next, kit.Showing);
            Transform inspect = kit.Pose(.4f, 1.52, false, false);
            Assert.True(kit.Visible && kit.Inspecting);
            Transform ready = kit.Pose(.6f, 2.12, false, true);
            Assert.False(kit.Inspecting);
            Assert.NotEqual(inspect.Rotation, ready.Rotation);
            if (next == FieldItem.Pistol)
            {
                Assert.Equal(Quaternion.Identity, ready.Rotation);
                Assert.Equal(new Vector3(0, -.111f, -.466f), ready.Translation);
            }
            kit.ToggleInspect();
            kit.Pose(1, 3.12, false, false);
        }
        kit.ToggleSling();
        kit.Pose(.5f, 4, false, false);
        kit.Cycle(-1);
        kit.Pose(.5f, 4.5, false, false);
        kit.Pose(.5f, 5, false, false);
        Assert.True(kit.Visible);
        Assert.Equal(FieldItem.Sword, kit.Showing);
    }

    private static EngineTestHost AtCottage() => ReadOnlyCottageFixture.CreateHost();

    [Fact]
    public void Guard_covers_each_grip_pauses_and_leaves_guns_ready_on_release()
    {
        using EngineTestHost host = AtCottage();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;
            void Press(KeyboardControl key) => UpdateStudy(game, ref tick, key);
            void Guard(InputEdge edge, KeyboardControl key = KeyboardControl.KeyG)
            {
                var facts = new ProductUpdateFacts(ProductLifecycleState.Running, 1, 1, 0, tick++, 60, 1, 0, 1.0 / 60);
                game.Update(new ProductUpdate(facts, [
                    new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = edge }
                ]));
            }
            void Run(int frames)
            {
                for (int i = 0; i < frames; i++) game.Step(default, 1f / 60);
                tick += (ulong)frames;
                Press(KeyboardControl.None);
            }

            foreach (string site in new[] { "carbine", "flint-rifle", "reload", "flint-pistol", "pickaxe", "sword", "fists" })
            {
                game.GoTo(site);
                Guard(InputEdge.Pressed);
                Run(4);
                float lifting = game.Guard;
                Assert.InRange(lifting, .01f, .98f);
                Press(KeyboardControl.KeyJ);
                lifting = game.Guard;
                Run(25);
                Assert.Equal(lifting, game.Guard);
                Press(KeyboardControl.KeyN);
                Assert.True(game.Guard > lifting);
                Press(KeyboardControl.KeyJ);
                Run(20);
                Assert.Equal(1, game.Guard);
                if (site != "sword" && site != "fists")
                {
                    Press(KeyboardControl.KeyU);
                    Press(KeyboardControl.Enter);
                    Press(KeyboardControl.KeyO);
                    Assert.False(game.Shot!.Active || game.Flint?.Active == true || game.PistolShot!.Active);
                    Assert.False(game.Melee!.Active || game.Bayonet!.Active || game.Whip!.Active || game.Pick!.Active);
                }
                Guard(InputEdge.Released);
                Run(16);
                Assert.Equal(0, game.Guard);
                if (site is "carbine" or "flint-rifle" or "reload" or "flint-pistol")
                {
                    Press(KeyboardControl.KeyU);
                    Assert.True(game.Shot!.Active || game.Flint?.Active == true || game.PistolShot!.Active);
                }
            }

            Guard(InputEdge.Pressed, KeyboardControl.KeyQ);
            Run(10);
            var fists = game.Fists!;
            Press(KeyboardControl.KeyU);
            Assert.Equal(Punch.Jab, fists.Stroke);
            Run(14);
            Press(KeyboardControl.KeyU);
            Run(14);
            Assert.Equal(Punch.Cross, fists.Stroke);
            Run(14);
            Press(KeyboardControl.Enter);
            Run(17);
            Assert.True(fists.Active && fists.Stroke == Punch.Hook);
            Run(40);
            Assert.False(fists.Active);
            Assert.Equal(1, game.Guard);
            Guard(InputEdge.Released, KeyboardControl.KeyQ);
            Press(KeyboardControl.KeyR);
            Run(35);
            Press(KeyboardControl.KeyU);
            Assert.False(fists.Active);
        });
    }

    [Fact]
    public void Hand_actions_pause_hold_release_and_cancel_without_using_ammo()
    {
        using EngineTestHost host = AtCottage();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            game.GoTo("hands");
            HandAction hand = game.HandAction!;
            PracticeBall ball = game.PracticeBall!;
            var before = game.World.Armory.Save();
            ulong tick = 0;
            void Press(KeyboardControl key) => UpdateStudy(game, ref tick, key);
            void Aim(InputEdge edge)
            {
                var facts = new ProductUpdateFacts(ProductLifecycleState.Running, 1, 1, 0, tick++, 60, 1, 0, 1.0 / 60);
                game.Update(new ProductUpdate(facts, [
                    new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyQ, Edge = edge }
                ]));
            }
            void Run(int frames)
            {
                for (int i = 0; i < frames; i++) game.Step(default, 1f / 60);
                tick += (ulong)frames;
                Press(KeyboardControl.None);
            }

            Press(KeyboardControl.KeyE);
            Press(KeyboardControl.Enter);
            Assert.True(hand.Active && hand.Motion == HandMotion.Use && !hand.Carrying);
            Run(54);
            Press(KeyboardControl.KeyO);
            Aim(InputEdge.Pressed);
            Run(66);
            Assert.True(hand.Left && hand.Carrying && !ball.Flying);
            Assert.Equal(HandAction.Ready, hand.Time);
            Press(KeyboardControl.KeyR);
            Run(22);
            Assert.False(hand.Active || ball.Flying);
            Aim(InputEdge.Released);
            Press(KeyboardControl.KeyR);
            for (int i = 0; i < 38; i++) Press(KeyboardControl.None);
            Aim(InputEdge.Pressed);
            Run(42);
            Aim(InputEdge.Released);
            Run(10);
            Assert.True(ball.Flying && !hand.Carrying);
            Press(KeyboardControl.KeyJ);
            Transform paused = ball.Pose();
            Run(12);
            Assert.Equal(paused, ball.Pose());
            Press(KeyboardControl.KeyN);
            Assert.NotEqual(paused, ball.Pose());
            Press(KeyboardControl.KeyJ);
            Run(60);
            Assert.False(ball.Flying);
            Press(KeyboardControl.Enter);
            Run(46);
            Assert.True(ball.Flying);
            game.GoTo("carbine");
            Press(KeyboardControl.None);
            Assert.False(hand.Active || ball.Flying);
            Assert.Equal(before, game.World.Armory.Save());
        });
    }

    [Fact]
    public void Hand_action_grip_follows_either_palm_and_hands_off_once_even_across_a_long_step()
    {
        readOnly.Host.Call(engine =>
        {
            using ContentReference source = engine.Content.OpenReference(new("atelier/casting.glb"));
            using RenderResource model = engine.Animation.OpenAnimatedMeshFromContent(new(source));
            using Appearance look = engine.Animation.CreateAnimatedMeshAppearance(new(model));
            using AnimationInstance instance = engine.Animation.CreateInstance(new(look, 1));
            var rig = engine.Animation.ReadJoints(model);
            int Joint(string name) => (int)AnimationJoints.IndexOf(rig.Span, name);
            Transform origin = new(Vector3.Zero, Quaternion.Identity, Vector3.One);
            HandAction hand = new(rig);
            FieldKit kit = new(FieldItem.Hands);
            kit.ToggleInspect();
            Transform inspect = kit.Pose(1, .3, false, false);
            Transform[] Sample()
            {
                engine.Animation.SetPose(new(instance, default, hand.Pose(origin)));
                return engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfClip(instance, "", 0, origin))
                    .ToArray().Select(j => j.World).ToArray();
            }
            foreach (string side in new[] { "Right", "Left" })
            {
                var rest = Sample();
                hand.Begin(HandMotion.Use);
                Assert.Equal(inspect, hand.Hold(inspect));
                hand.Swap();
                Assert.Equal(side == "Left", hand.Left);
                hand.Step(HandAction.Contact, false);
                var use = Sample();
                int palm = Joint(side + " palm");
                Vector3 socket = new(hand.Left ? .0475f : -.0475f, .0017f, -.0845f);
                Vector3 centre = use[palm].Translation + Vector3.Transform(socket, use[palm].Rotation);
                Assert.True(centre.Z < -.54f && new Vector2(centre.X, centre.Y).Length() < .025f);
                Assert.True(Vector3.Distance(centre, hand.Prop(hand.Hold(inspect)).Translation) < .0001f);
                Assert.Equal(0, use[Joint(hand.Left ? "Right palm" : "Left palm")].Scale.X);
                Assert.Equal(0, use[Joint("Spark 0")].Scale.X);
                Assert.False(hand.Carrying || hand.Releasing);
                hand.Step(1, false);
                Assert.Equal(rest, Sample());

                hand.Begin(HandMotion.Throw, hold: true);
                Assert.False(hand.ShowProp);
                Assert.Equal(inspect, hand.Hold(inspect));
                hand.Step(2, true);
                Assert.True(hand.ShowProp && !hand.Releasing);
                Assert.Equal(HandAction.Ready, hand.Time);
                var raised = Sample();
                Transform prop = hand.Prop(origin);
                Assert.True(Vector3.Distance(prop.Translation,
                    raised[palm].Translation + Vector3.Transform(socket, raised[palm].Rotation)) < .0001f);
                for (int i = 0; i < 4; i++)
                    Assert.InRange(Vector3.Distance(raised[Joint(side + $" tip {i}")].Translation, prop.Translation), .035f, .049f);
                hand.Step(HandAction.Release - hand.Time, false);
                Assert.True(hand.Releasing && !hand.Carrying);
                Transform release = hand.Prop(origin);
                hand.Presented();
                hand.Step(1, false);
                Assert.False(hand.Active || hand.Releasing);
                Assert.Equal(inspect, hand.Hold(inspect));
                Assert.Equal(rest, Sample());
                hand.Begin(HandMotion.Throw);
                hand.Step(HandAction.Release + .13f, false);
                Assert.True(hand.Releasing);
                Assert.Equal(release, hand.Prop(origin));
                hand.Presented();
                hand.Step(1, false);
                hand.Swap();
            }
        });
    }

    [Fact]
    public void Hand_action_launch_preserves_the_camera_projection_then_falls_and_rebases_in_world_space()
    {
        Vector3 eyes = new(4, 1.7f, -3);
        Vector3 forward = Vector3.Normalize(new Vector3(.6f, .21f, -.35f));
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        Vector3 up = Vector3.Cross(right, forward);
        Transform grip = new(new(.08f, .05f, -.54f), Quaternion.Identity, Vector3.One);
        foreach (float fov in new[] { 70f, 93f })
        {
            PracticeBall ball = new();
            ball.Launch(grip, eyes, forward, fov, 0);
            Transform start = ball.Pose();
            Vector3 d = start.Translation - eyes;
            Vector2 scene = new(Vector3.Dot(d, right), Vector3.Dot(d, up));
            scene /= Vector3.Dot(d, forward) * MathF.Tan(fov * MathF.PI / 360);
            float lens = MathF.Tan(FieldKit.VerticalFieldOfView * MathF.PI / 360);
            Assert.True(Vector2.Distance(scene, new Vector2(.08f, .05f) / (.54f * lens)) < .0001f);
            Assert.Equal(1 / lens, start.Scale.X / MathF.Tan(fov * MathF.PI / 360), .0001f);
            ball.Step(.1f);
            Vector3 a = ball.Pose().Translation;
            ball.Step(.1f);
            Vector3 b = ball.Pose().Translation;
            Assert.True(Vector3.Dot(a - start.Translation, forward) > .8f);
            Assert.Equal(-.0981f, b.Y - 2 * a.Y + start.Translation.Y, .0001f);
            Vector3 shift = new(64, 0, -64);
            ball.Shift(shift);
            Assert.True(Vector3.Distance(b + shift, ball.Pose().Translation) < .0001f);
        }
    }

    [Fact]
    public void Spell_gestures_preserve_handedness_and_channel_seamlessly_with_either_or_both_hands()
    {
        readOnly.Host.Call(engine =>
        {
            using ContentReference source = engine.Content.OpenReference(new("atelier/casting.glb"));
            using RenderResource model = engine.Animation.OpenAnimatedMeshFromContent(new(source));
            using Appearance look = engine.Animation.CreateAnimatedMeshAppearance(new(model));
            using AnimationInstance instance = engine.Animation.CreateInstance(new(look, 1));
            var rig = engine.Animation.ReadJoints(model);
            int Joint(string name) => (int)AnimationJoints.IndexOf(rig.Span, name);
            SpellCast spell = new(rig);
            Transform hold = new(Vector3.Zero, Quaternion.Identity, Vector3.One);
            Transform[] Sample()
            {
                engine.Animation.SetPose(new(instance, default, spell.Pose(hold)));
                return engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfClip(instance, "", 0, hold))
                    .ToArray().Select(joint => joint.World).ToArray();
            }

            foreach (CastHands hands in Enum.GetValues<CastHands>())
            foreach (CastMotion motion in Enum.GetValues<CastMotion>())
            {
                spell.Select(hands);
                var rest = Sample();
                spell.Begin(motion);
                bool loop = motion == CastMotion.Channel;
                spell.Step(loop ? SpellCast.Enter : spell.Release, held: true);
                var cast = Sample();
                Assert.True(cast[Joint("Spark 0")].Scale.X > 0);
                Assert.True(spell.Light.W < 0);
                foreach (string side in new[] { "Left", "Right" })
                {
                    bool visible = hands == CastHands.Both || hands.ToString() == side;
                    Transform palm = cast[Joint(side + " palm")];
                    Assert.Equal(visible ? 1 : 0, palm.Scale.X, .0001f);
                    if (!visible) continue;
                    Vector3 elbow = cast[Joint(side + " forearm")].Translation;
                    Assert.Equal(.236f, Vector3.Distance(elbow, palm.Translation), .0001f);
                    Vector3 index = cast[Joint(side + " finger 0")].Translation;
                    Vector3 little = cast[Joint(side + " finger 3")].Translation;
                    Vector3 thumb = cast[Joint(side + " thumb")].Translation;
                    Vector3 normal = Vector3.Cross(index - palm.Translation, index - little);
                    Assert.Equal(side == "Left" ? 1 : -1, MathF.Sign(Vector3.Dot(normal, thumb - palm.Translation)));
                    int tip = Joint(side + " tip 0");
                    Assert.True(Vector3.Distance(rest[tip].Translation, cast[tip].Translation) > .065f);
                }
                if (loop)
                {
                    spell.Step(SpellCast.Period * .5f, held: true);
                    var half = Sample();
                    int wrist = Joint(hands == CastHands.Left ? "Left palm" : "Right palm");
                    Assert.True(Vector3.Distance(cast[wrist].Translation, half[wrist].Translation) > .02f);
                    spell.Step(SpellCast.Period * .5f, held: true);
                    var repeat = Sample();
                    for (int i = 0; i < cast.Length; i++)
                        Assert.True(Vector3.Distance(cast[i].Translation, repeat[i].Translation) < .0001f);
                    spell.Step(.317f, held: true);
                    var before = Sample();
                    spell.Step(1f / 60, held: false);
                    Assert.True(Vector3.Distance(before[wrist].Translation, Sample()[wrist].Translation) < .02f);
                }
                spell.Step(loop ? SpellCast.Exit : spell.Duration, held: false);
                Assert.False(spell.Active);
                Assert.Equal(rest, Sample());
                Assert.Equal(0, spell.Light.W);
            }
        });
    }

    [Fact]
    public void Spell_inputs_lock_the_chosen_hands_and_release_the_channel_on_stow()
    {
        using EngineTestHost host = AtCottage();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            game.GoTo("spell");
            SpellCast spell = game.Spell!;
            ulong tick = 0;
            void Press(KeyboardControl key) => UpdateStudy(game, ref tick, key);
            void Run(int frames)
            {
                for (int i = 0; i < frames; i++) game.Step(default, 1f / 60);
                tick += (ulong)frames;
            }
            Press(KeyboardControl.KeyO);
            Assert.Equal(CastHands.Left, spell.Hands);
            Press(KeyboardControl.KeyU);
            Press(KeyboardControl.KeyO);
            Press(KeyboardControl.Enter);
            Assert.True(spell.Active && spell.Motion == CastMotion.Quick && spell.Hands == CastHands.Left);
            Run(36);
            Press(KeyboardControl.KeyO);
            Press(KeyboardControl.Enter);
            Assert.True(spell.Active && spell.Motion == CastMotion.Long && spell.Hands == CastHands.Right);
            Press(KeyboardControl.KeyJ);
            float frozen = spell.Time;
            Run(12);
            Assert.Equal(frozen, spell.Time);
            Press(KeyboardControl.KeyN);
            Assert.Equal(frozen + 1f / 30, spell.Time);
            Press(KeyboardControl.KeyJ);
            Run(102);
            Press(KeyboardControl.KeyO);
            var facts = new ProductUpdateFacts(ProductLifecycleState.Running, 1, 1, 0, tick++, 60, 1, 0, 1.0 / 60);
            game.Update(new ProductUpdate(facts, [
                new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyQ, Edge = InputEdge.Pressed }
            ]));
            Run(5);
            Assert.True(spell.Active && spell.Motion == CastMotion.Channel && spell.Hands == CastHands.Both);
            Press(KeyboardControl.KeyR);
            Run(11);
            Assert.False(spell.Active);
            Assert.True(engine.PowderSmoke.Read().IsEmpty);
        });
    }

    [Fact]
    public void Fists_alternate_centre_the_knuckles_and_return_to_cover()
    {
        readOnly.Host.Call(engine =>
        {
            using ContentReference source = engine.Content.OpenReference(new("atelier/fists.glb"));
            using RenderResource model = engine.Animation.OpenAnimatedMeshFromContent(new(source));
            using Appearance look = engine.Animation.CreateAnimatedMeshAppearance(new(model));
            using AnimationInstance instance = engine.Animation.CreateInstance(new(look, 1));
            var rig = engine.Animation.ReadJoints(model);
            int Joint(string name) => (int)AnimationJoints.IndexOf(rig.Span, name);
            int[] gloves = [Joint("Left fist"), Joint("Right fist")];
            int[] elbows = [Joint("Left forearm"), Joint("Right forearm")];
            var fists = new Fists(rig);
            FieldKit kit = new(FieldItem.Fists);
            kit.ToggleInspect();
            Transform hold = kit.Pose(1, .3, false, false);
            foreach (float guard in new[] { 0f, 1f })
            {
                fists.Reset();
                var idle = fists.Pose(hold, guard).ToArray();
                foreach (Punch punch in new[] { Punch.Jab, Punch.Cross, Punch.Hook, Punch.Jab })
                {
                    fists.Begin(hook: punch == Punch.Hook);
                    Assert.Equal(punch, fists.Stroke);
                    int contact = (int)MathF.Round(fists.Contact * 60);
                    int striking = punch == Punch.Jab ? 0 : 1;
                    Quaternion[] previous = [idle[1].Rotation, idle[5].Rotation];
                    for (int frame = 0; fists.Active; frame++)
                    {
                        var pose = fists.Pose(hold, guard);
                        engine.Animation.SetPose(new(instance, default, pose));
                        var joints = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfClip(instance, "", 0, hold)).Span;
                        for (int i = 0; i < 2; i++)
                        {
                            Transform glove = joints[gloves[i]].World;
                            Vector3 back = Vector3.Transform(Vector3.UnitZ, glove.Rotation);
                            Vector3 elbow = joints[elbows[i]].World.Translation;
                            Assert.True(Vector3.Distance(glove.Translation + .236f * back, elbow) < .0002f,
                                $"Bent wrist on {punch} frame {frame}, hand {i}");
                            Assert.True(MathF.Abs(Quaternion.Dot(previous[i], pose.Span[1 + 4 * i].Rotation)) > .90f,
                                $"Glove flipped on {punch} frame {frame}, hand {i}");
                            previous[i] = pose.Span[1 + 4 * i].Rotation;
                            Vector3 tip = glove.Translation - .102f * back;
                            if (i == striking && frame == contact)
                                Assert.True(tip.Z < -.44f && new Vector2(tip.X, tip.Y).Length() < .001f);
                            if (i == striking && frame == contact - 4) Assert.True(MathF.Abs(tip.X) > .10f);
                        }
                        fists.Step(1f / 60);
                    }
                    Assert.Equal(idle, fists.Pose(hold, guard).ToArray());
                }
            }
            Transform origin = new(Vector3.Zero, Quaternion.Identity, Vector3.One);
            engine.Animation.SetPose(new(instance, default, fists.Pose(origin, 1, offHandOnly: true)));
            var block = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfClip(instance, "", 0, origin)).Span;
            Assert.Equal(0, block[gloves[1]].World.Scale.X);
            Assert.Equal(1, block[gloves[0]].World.Scale.X);
            Assert.True(block[gloves[0]].World.Translation.Y > 0);
        });
    }

    [Fact]
    public void Gun_flashes_project_to_the_barrel_with_either_lens_and_hold()
    {
        Vector3 eyes = new(5, 1.65f, -4);
        Vector3 forward = Vector3.Normalize(new Vector3(-.4f, .25f, .8f));
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        Vector3 up = Vector3.Cross(right, forward);
        foreach (float fov in new[] { 75f, 93f })
        foreach (var (item, barrelEnd) in new[] { (FieldItem.Carbine, new Vector3(0, 0, -.5642f)),
            (FieldItem.Pistol, new Vector3(0, .0939f, -.26545f)), (FieldItem.FlintPistol, new Vector3(0, 0, -.32f)),
            (FieldItem.FlintRifle, new Vector3(0, 0, -.79f)) })
        foreach (var (inspect, aim) in new[] { (false, false), (false, true), (true, false) })
        {
            FieldKit kit = new(item);
            if (inspect) kit.ToggleInspect();
            Transform hold = kit.Pose(.6f, 0, false, aim);
            var (muzzle, direction, _, _) = ShotEffects.Barrel(hold, eyes, forward, fov, item);
            Assert.Equal(1, direction.Length(), .0001f);
            Vector3 offset = muzzle - eyes;
            Vector2 flash = new(Vector3.Dot(offset, right), Vector3.Dot(offset, up));
            flash /= Vector3.Dot(offset, forward) * MathF.Tan(fov * MathF.PI / 360);
            Vector3 tip = hold.Translation + Vector3.Transform(barrelEnd, hold.Rotation);
            Vector2 barrel = new Vector2(tip.X, tip.Y) / (-tip.Z * MathF.Tan(FieldKit.VerticalFieldOfView * MathF.PI / 360));
            Assert.True(Vector2.Distance(flash, barrel) < .0001f);
            if (aim) Assert.True(Vector3.Distance(forward, direction) < .0001f);
        }
    }

    private static void UpdateStudy(ChaosProduct game, ref ulong tick, KeyboardControl key)
    {
        var facts = new ProductUpdateFacts(ProductLifecycleState.Running, 1, 1, 0, tick++, 60, 1, 1, 1.0 / 60);
        game.Update(new ProductUpdate(facts, key == KeyboardControl.None ? [] : [
            new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Pressed },
            new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Released }
        ]));
    }

    [Fact]
    public void Flintlocks_scrape_then_light_the_pan_before_recoil_and_smoke()
    {
        using EngineTestHost host = AtCottage();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;
            void Press(KeyboardControl key) => UpdateStudy(game, ref tick, key);
            foreach (bool pistol in new[] { true, false })
            {
                game.GoTo(pistol ? "flint-pistol" : "flint-rifle");
                var shot = game.Flint!;
                Assert.Equal(pistol, shot.Pistol);
                Assert.True(shot.ReloadDuration > CarbineShot.ReloadDuration);
                Assert.True(FlintlockShot.Duration < 1f);
                Press(KeyboardControl.KeyJ);
                Press(KeyboardControl.KeyU);
                Assert.True(shot.Firing && !shot.Reloading);
                game.Step(default, .25f);
                Assert.Equal(0, shot.Time);
                for (int i = 0; i < 5; i++) Press(KeyboardControl.KeyN);
                Assert.True(engine.PowderSmoke.Read().IsEmpty);
                Press(KeyboardControl.KeyN);
                var smoke = engine.PowderSmoke.Read().ToArray();
                Assert.NotEmpty(smoke);
                Press(KeyboardControl.KeyU);
                Assert.Equal(smoke, engine.PowderSmoke.Read().ToArray());
                Press(KeyboardControl.KeyJ);
                game.Step(default, 1);
                Press(KeyboardControl.None);
                Assert.False(shot.Active);
                Assert.True(shot.Spent);

                // Reload is triggered separately with K and cancelled smoothly with K.
                Press(KeyboardControl.KeyK);
                Assert.True(shot.Reloading && !shot.Firing);
                game.Step(default, .75f);
                game.Step(default, .75f);
                Press(KeyboardControl.KeyK);
                Assert.True(shot.CancellingReload);
                game.Step(default, .4f);
                Press(KeyboardControl.None);
                Assert.False(shot.Active);
                Assert.True(shot.Spent);

                Press(KeyboardControl.KeyK);
                Assert.True(shot.Reloading);
                for (int i = 0; i < 12; i++) game.Step(default, 1);
                Press(KeyboardControl.None);
                Assert.False(shot.Active);
                Assert.False(shot.Spent);

                // One long step must deliver every effect, in order, once.
                shot.Begin();
                shot.Step(.23f);
                Assert.True(shot.Sparks && shot.PanFlash && shot.Discharge);
                shot.Presented();
                shot.Step(.01f);
                Assert.False(shot.Sparks || shot.PanFlash || shot.Discharge);
            }
        });
    }

    [Fact]
    public void Flintlocks_prime_with_the_flask_and_recover_the_original_grasp()
    {
        readOnly.Host.Call(engine =>
        {
            foreach (var (pistol, mounted) in new[] { (true, false), (false, false), (false, true) })
            {
                string path = pistol ? "atelier/flint-pistol.glb" : "atelier/flint-rifle.glb";
                using ContentReference source = engine.Content.OpenReference(new(path));
                using RenderResource model = engine.Animation.OpenAnimatedMeshFromContent(new(source));
                using Appearance look = engine.Animation.CreateAnimatedMeshAppearance(new(model));
                using AnimationInstance instance = engine.Animation.CreateInstance(new(look, 1));
                var rig = engine.Animation.ReadJoints(model);
                var shot = new FlintlockShot(rig, pistol);
                if (mounted)
                {
                    shot.Rifle!.Bayonet.Begin();
                    shot.Rifle.Bayonet.Step(RifleBayonet.Duration);
                }
                int Joint(string name) => (int)AnimationJoints.IndexOf(rig.Span, name);
                int cock = Joint("Cock"), steel = Joint("Frizzen"), flask = Joint("Priming flask");
                int rod = Joint("Ramrod"), dust = Joint("Priming dust"), palm = Joint("Support palm");
                foreach (var (inspect, aim) in new[] { (false, false), (true, false), (false, true) })
                {
                    var kit = new FieldKit(pistol ? FieldItem.FlintPistol : FieldItem.FlintRifle);
                    if (inspect) kit.ToggleInspect();
                    Transform ready = kit.Pose(1, 0, false, aim, mounted);
                    Quaternion? previous = null;
                    int priming = 0;
                    shot.Begin();
                    for (int frame = 0; shot.Active; frame++)
                    {
                        Transform hold = shot.Hold(ready, kit.ThumbRoll);
                        var pose = shot.Pose(hold, kit.ThumbRoll);
                        engine.Animation.SetPose(new(instance, default, pose));
                        var joints = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfClip(instance, "", 0, hold)).Span;
                        if (!pistol) Assert.Equal(mounted ? 1 : 0, joints[Joint("Sword bayonet")].World.Scale.X, .001f);
                        if (frame == 8)
                        {
                            Assert.Equal(ready, hold);
                            Assert.True((Quaternion.Conjugate(hold.Rotation) * joints[cock].World.Rotation).X < -.36f);
                            Assert.True((Quaternion.Conjugate(hold.Rotation) * joints[steel].World.Rotation).X < -.32f);
                        }
                        Assert.Equal(0, joints[dust].World.Scale.X);
                        Assert.Equal(0, joints[flask].World.Scale.X);
                        shot.Step(1f / 60);
                    }
                    Assert.True(shot.Spent);
                    Assert.Equal(ready, shot.Hold(ready, kit.ThumbRoll));
                    var spentPose = shot.Pose(ready, kit.ThumbRoll);
                    Assert.True(spentPose.Span[0].Rotation.X < -.18f);
                    Assert.True(spentPose.Span[1].Rotation.X < -.6f);

                    shot.BeginReload();
                    for (int frame = 0; shot.Active; frame++)
                    {
                        Transform hold = shot.Hold(ready, kit.ThumbRoll);
                        var pose = shot.Pose(hold, kit.ThumbRoll);
                        engine.Animation.SetPose(new(instance, default, pose));
                        var joints = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfClip(instance, "", 0, hold)).Span;
                        if (!pistol) Assert.Equal(mounted ? 1 : 0, joints[Joint("Sword bayonet")].World.Scale.X, .001f);
                        if (pose.Length > SupportGlove.Count)
                        {
                            CheckArm(pose.Span[^SupportGlove.Count..], hold, planted: false);
                            Quaternion now = joints[palm].World.Rotation;
                            if (previous.HasValue)
                                Assert.True(MathF.Abs(Quaternion.Dot(previous.Value, now)) > .97f,
                                    $"Palm flipped on {path} frame {frame}, inspect={inspect}, aim={aim}");
                            previous = now;
                        }
                        if (joints[dust].World.Scale.X > 0)
                        {
                            priming++;
                            Assert.Equal(1, joints[flask].World.Scale.X, .001f);
                            var lid = Quaternion.Conjugate(hold.Rotation) * joints[steel].World.Rotation;
                            Assert.True(Vector3.Transform(Vector3.UnitY, lid).Z < -.99f, $"Lid angle {lid}, {path} {frame}");
                            Vector3 rack = hold.Translation + Vector3.Transform(new Vector3(0, -.0218f, -.04f), hold.Rotation);
                            Assert.True(Vector3.Distance(joints[rod].World.Translation, rack) < .0001f);
                            var mouth = joints[flask].World.Translation;
                            Vector3 pan = hold.Translation + Vector3.Transform(FlintlockShot.Pan, hold.Rotation);
                            Assert.InRange(Vector3.Distance(pan, mouth), .022f, .029f);
                        }
                        shot.Step(1f / 60);
                    }
                    Assert.False(shot.Spent);
                    Assert.InRange(priming, 20, 26);
                    Assert.Equal(ready, shot.Hold(ready, kit.ThumbRoll));
                    var end = shot.Pose(ready, kit.ThumbRoll);
                    Assert.Equal(Quaternion.Identity, end.Span[0].Rotation);
                    Assert.Equal(Quaternion.Identity, end.Span[1].Rotation);
                }
            }
        });
    }

    [Fact]
    public void Carbine_strikes_the_pin_once_recoils_and_restores_the_aiming_hand()
    {
        using EngineTestHost host = AtCottage();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;
            void Update(KeyboardControl key = KeyboardControl.None) => UpdateStudy(game, ref tick, key);

            game.GoTo("carbine");
            Update(KeyboardControl.None);
            CarbineShot shot = game.Shot!;
            using ContentReference source = engine.Content.OpenReference(new("atelier/carbine.glb"));
            using RenderResource model = engine.Animation.OpenAnimatedMeshFromContent(new(source));
            using Appearance appearance = engine.Animation.CreateAnimatedMeshAppearance(new(model));
            using AnimationInstance instance = engine.Animation.CreateInstance(new(appearance, 1));
            var rig = engine.Animation.ReadJoints(model);
            int Joint(string name) => (int)AnimationJoints.IndexOf(rig.Span, name);
            int pin = Joint("Firing pin"), hammer = Joint("Hammer"), trigger = Joint("Trigger"), finger = Joint("Shooting index"), cap = Joint("Copper cap");
            SupportHand hand = new(rig);
            Transform aim = new FieldKit().Pose(1, 0, false, true);
            JointPose[] Sample()
            {
                var pose = hand.Pose(aim, 1, game.Latch!, game.Player.Eyes, game.Player.Forward, 75, shot);
                if (!pose.IsEmpty) engine.Animation.SetPose(new(instance, default, pose));
                return engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfClip(instance, "", 0, aim)).ToArray();
            }
            var ready = Sample();
            Update(KeyboardControl.KeyJ);
            Update(KeyboardControl.KeyU);
            Assert.True(shot.Firing && !shot.Reloading);
            Update(KeyboardControl.KeyN);
            Update(KeyboardControl.KeyN);
            Assert.True(engine.PowderSmoke.Read().IsEmpty);
            Assert.Equal(aim, shot.Recoil(aim, 1));
            Update(KeyboardControl.KeyN);
            var strike = Sample();
            Assert.True(strike[pin].World.Translation.Y < ready[pin].World.Translation.Y - .004f);
            Assert.True(strike[hammer].World.Rotation.X < -.15f);
            // From the screw to the centre of the hammer face in carbine.glb.
            Vector3 face = strike[hammer].World.Translation +
                Vector3.Transform(new Vector3(.0061f, .0371f, -.0225f), strike[hammer].World.Rotation);
            Assert.True(Vector3.Distance(face, strike[pin].World.Translation) < .001f);
            Assert.True(strike[trigger].World.Rotation.X < -.1f);
            Assert.True(strike[finger].World.Rotation.Y > .07f);
            var smoke = engine.PowderSmoke.Read().ToArray();
            Assert.NotEmpty(smoke);
            Update(KeyboardControl.KeyU);
            Update(KeyboardControl.KeyE);
            Assert.False(game.Latch!.Active);
            Assert.Equal(smoke, engine.PowderSmoke.Read().ToArray());
            Update(KeyboardControl.KeyN);
            Update(KeyboardControl.KeyN);
            Assert.True(shot.Recoil(aim, 1).Translation.Z > aim.Translation.Z + .02f);
            Assert.True(shot.Recoil(aim, 1).Rotation.X > 0);
            Assert.True(shot.Recoil(aim, 1).Rotation.X < shot.Recoil(aim, 0).Rotation.X);
            Update(KeyboardControl.KeyJ);
            for (int i = 0; i < MathF.Ceiling(CarbineShot.Duration * 60); i++) game.Step(default, 1f / 60);
            Update();
            Assert.False(shot.Active);
            Assert.True(shot.Spent);
            var spent = Sample();
            Assert.Equal(0, spent[cap].World.Scale.X);
            Assert.True(spent[hammer].World.Rotation.X < -.03f);

            // Triggering reload with K plays the full muzzle-loading sequence and restores ready pose.
            Update(KeyboardControl.KeyK);
            Assert.True(shot.Reloading && !shot.Firing);
            for (int i = 0; i < MathF.Ceiling(CarbineShot.ReloadDuration * 60) + 1; i++) game.Step(default, 1f / 60);
            Update();
            Assert.False(shot.Active);
            Assert.False(shot.Spent);
            Assert.Equal(ready, Sample());
            Vector3 shift = new(64, 0, -64);
            game.Effects!.Shift(shift);
            Assert.True(Vector3.Distance(smoke[0].At + shift, engine.PowderSmoke.Read().Span[0].At) < .0001f);
            game.GoTo("latch");
            Update(KeyboardControl.None);
            Assert.True(engine.PowderSmoke.Read().IsEmpty);
            Update(KeyboardControl.KeyE);
            Update(KeyboardControl.KeyU);
            Assert.False(shot.Active);
            game.GoTo("reload");
            Update(KeyboardControl.KeyU);
            Assert.False(shot.Active);
        });
    }

    [Fact]
    public void Carbine_bayonet_waits_for_free_hands_and_stays_fixed_through_swaps_and_firing()
    {
        using EngineTestHost host = AtCottage();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;
            void Update(KeyboardControl key = KeyboardControl.None) => UpdateStudy(game, ref tick, key);
            void Run(int steps)
            {
                for (int i = 0; i < steps; i++) game.Step(default, 1f / 60);
                tick += (ulong)steps;
                Update();
            }

            game.GoTo("latch");
            Update(KeyboardControl.None);
            Update(KeyboardControl.KeyE);
            Update(KeyboardControl.KeyO);
            RifleBayonet blade = game.Bayonet!;
            Assert.True(game.Latch!.Active);
            Assert.False(blade.Active);

            game.GoTo("carbine");
            Update(KeyboardControl.None);
            Update(KeyboardControl.KeyJ);
            Update(KeyboardControl.KeyO);
            Run(160);
            Assert.True(blade.Active && !blade.Mounted);
            Update(KeyboardControl.KeyU);
            Assert.False(game.Shot!.Active);
            Update(KeyboardControl.KeyJ);
            Run(160);
            Assert.True(blade.Mounted && !blade.Active);
            Update(KeyboardControl.KeyX);
            for (int i = 0; i < 40; i++) Update();
            Update(KeyboardControl.KeyO);
            Assert.False(blade.Active);
            Update(KeyboardControl.KeyZ);
            for (int i = 0; i < 40; i++) Update();
            Update(KeyboardControl.KeyU);
            Update(KeyboardControl.KeyO);
            Assert.True(game.Shot.Active && !blade.Active);
            Run(440);
            Assert.True(blade.Mounted && !game.Shot.Active);
            Update(KeyboardControl.KeyO);
            Assert.True(blade.Active);
            Run(140);
            Assert.False(blade.Mounted || blade.Active);
        });
    }

    [Fact]
    public void Pickaxe_grips_the_haft_drives_the_point_and_levers_it_out_before_recovery()
    {
        readOnly.Host.Call(engine =>
        {
            using ContentReference source = engine.Content.OpenReference(new("atelier/pickaxe.glb"));
            using RenderResource model = engine.Animation.OpenAnimatedMeshFromContent(new(source));
            using Appearance look = engine.Animation.CreateAnimatedMeshAppearance(new(model));
            using AnimationInstance instance = engine.Animation.CreateInstance(new(look, 1));
            var rig = engine.Animation.ReadJoints(model);
            int Joint(string name) => (int)AnimationJoints.IndexOf(rig.Span, name);
            int palm = Joint("Support palm"), grip = Joint("Sliding grip"), elbow = Joint("Shooting forearm");
            var pick = new PickaxeSwing(rig);
            foreach (var (inspect, brace) in new[] { (false, false), (true, false), (false, true) })
            {
                FieldKit kit = new(FieldItem.Pickaxe);
                if (inspect) kit.ToggleInspect();
                Transform ready = kit.Pose(1, 0, false, brace);
                pick.Input(press: true, hold: false);
                for (int frame = 0; pick.Active; frame++)
                {
                    Transform hold = pick.Hold(ready);
                    var pose = pick.Pose(hold);
                    CheckArm(pose.Span[^SupportGlove.Count..], hold, planted: false);
                    engine.Animation.SetPose(new(instance, default, pose));
                    var joints = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfClip(instance, "", 0, hold)).Span;
                    Vector3 World(Vector3 local) => hold.Translation + Vector3.Transform(local, hold.Rotation);
                    Vector3 hand = joints[grip].World.Translation;
                    Vector3 wrist = hand + Vector3.Transform(new Vector3(.022684f, -.0184f, .04346f), hold.Rotation);
                    Assert.Equal(.236f, Vector3.Distance(wrist, joints[elbow].World.Translation), .0001f);
                    if (pick.Time is >= PickaxeSwing.Catch and <= PickaxeSwing.Gather)
                    {
                        Vector3 support = joints[palm].World.Translation;
                        Assert.True(Vector3.Distance(support, World(PickaxeSwing.Anchor)) < .0001f);
                        Assert.InRange(Vector3.Distance(hand, support), .12f, .28f);
                    }
                    Vector3 point = World(PickaxeSwing.Point);
                    if (frame == 31) Assert.True(point.Y > .35f);
                    if (frame is >= 36 and <= 50)
                    {
                        Assert.True(Vector3.Distance(point, new(0, 0, -1.022f)) < .001f);
                        Assert.True(Vector3.Distance(hand, hold.Translation) > .145f);
                    }
                    if (frame == 61) Assert.True(point.Z > -.85f);
                    pick.Step(1f / 60);
                }
                Assert.Equal(ready, pick.Hold(ready));
                Assert.Equal(JointOverride.LocalScale((uint)Joint("Lower hand"), 0), Assert.Single(pick.Pose(ready).ToArray()));
            }
        });
    }

    [Fact]
    public void Pickaxe_holds_the_lower_grip_between_blows_and_releases_on_stow()
    {
        using EngineTestHost host = AtCottage();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            game.GoTo("pickaxe");
            PickaxeSwing pick = game.Pick!;
            ulong tick = 0;
            void Press(KeyboardControl key) => UpdateStudy(game, ref tick, key);
            void Button(InputEdge edge)
            {
                var facts = new ProductUpdateFacts(ProductLifecycleState.Running, 1, 1, 0, tick++, 60, 1, 1, 1.0 / 60);
                game.Update(new ProductUpdate(facts, [
                    new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyU, Edge = edge }
                ]));
            }
            void Run(int frames)
            {
                for (int i = 0; i < frames; i++) game.Step(default, 1f / 60);
                tick += (ulong)frames;
                Press(KeyboardControl.None);
            }

            Press(KeyboardControl.KeyJ);
            Button(InputEdge.Pressed);
            Run(20);
            Assert.True(pick.Active);
            Assert.Equal(0, pick.Time);
            Press(KeyboardControl.KeyN);
            Assert.Equal(1f / 30, pick.Time);
            Press(KeyboardControl.KeyJ);
            Run(80);
            Assert.InRange(pick.Time, PickaxeSwing.Catch, PickaxeSwing.Release);
            Button(InputEdge.Released);
            Run(80);
            Assert.False(pick.Active);

            Press(KeyboardControl.KeyU);
            Run(44);
            Press(KeyboardControl.KeyU);
            Press(KeyboardControl.KeyU);
            Run(39);
            Assert.InRange(pick.Time, PickaxeSwing.Catch, PickaxeSwing.Release);
            Run(80);
            Assert.False(pick.Active);
            Press(KeyboardControl.KeyU);
            Run(45);
            Press(KeyboardControl.KeyU);
            Press(KeyboardControl.KeyR);
            Run(52);
            Assert.False(pick.Active || game.Shot!.Active || game.Sabre!.Active);
        });
    }

    [Fact]
    public void Sabre_alternates_cuts_and_accepts_one_deliberate_follow_up_after_contact()
    {
        using EngineTestHost host = AtCottage();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;
            void Press(KeyboardControl key) => UpdateStudy(game, ref tick, key);
            void Run(int frames)
            {
                for (int i = 0; i < frames; i++) game.Step(default, 1f / 60);
                tick += (ulong)frames;
                Press(KeyboardControl.None);
            }

            game.GoTo("sword");
            Sabre sabre = game.Sabre!;
            Press(KeyboardControl.KeyJ);
            Press(KeyboardControl.KeyU);
            Run(30);
            Assert.True(sabre.Active && sabre.Stroke == SwordStroke.Forehand);
            Assert.Equal(0, sabre.Time);
            Press(KeyboardControl.KeyN);
            Assert.Equal(1f / 30, sabre.Time);
            Press(KeyboardControl.KeyJ);
            Run(19);
            Press(KeyboardControl.KeyU);
            Press(KeyboardControl.Enter);
            Assert.Equal(SwordStroke.Forehand, sabre.Stroke);
            Run(12);
            Assert.Equal(SwordStroke.Backhand, sabre.Stroke);
            Run(16);
            Press(KeyboardControl.Enter);
            Run(10);
            Assert.True(sabre.Active && sabre.Stroke == SwordStroke.Thrust);
            Assert.False(game.Melee!.Active || game.Shot!.Active);
            Run(50);
            Assert.False(sabre.Active);
            Press(KeyboardControl.KeyU);
            Assert.Equal(SwordStroke.Forehand, sabre.Stroke);
            Run(20);
            Press(KeyboardControl.KeyU);
            Press(KeyboardControl.KeyR);
            Run(35);
            Press(KeyboardControl.Enter);
            Assert.False(sabre.Active);
        });
    }

    [Fact]
    public void Sabre_passes_the_edge_through_centre_and_extends_the_point_without_losing_the_grip()
    {
        readOnly.Host.Call(engine =>
        {
            using ContentReference source = engine.Content.OpenReference(new("atelier/sword.glb"));
            using RenderResource model = engine.Animation.OpenAnimatedMeshFromContent(new(source));
            using Appearance look = engine.Animation.CreateAnimatedMeshAppearance(new(model));
            using AnimationInstance instance = engine.Animation.CreateInstance(new(look, 1));
            var rig = engine.Animation.ReadJoints(model);
            int elbow = (int)AnimationJoints.IndexOf(rig.Span, "Shooting forearm");
            var sword = new Sabre(rig);
            foreach (var (inspect, guard) in new[] { (false, false), (true, false), (false, true) })
            {
                FieldKit kit = new(FieldItem.Sword);
                if (inspect) kit.ToggleInspect();
                Transform ready = kit.Pose(1, 0, false, guard);
                foreach (var stroke in new[] { SwordStroke.Forehand, SwordStroke.Backhand, SwordStroke.Thrust })
                {
                    bool thrust = stroke == SwordStroke.Thrust;
                    sword.Begin(thrust);
                    Assert.Equal(stroke, sword.Stroke);
                    int contact = (int)MathF.Round(60 * sword.Contact);
                    Quaternion previous = ready.Rotation;
                    for (int frame = 0; sword.Active; frame++)
                    {
                        Transform hold = sword.Hold(ready);
                        engine.Animation.SetPose(new(instance, default, sword.Pose(hold)));
                        var joints = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfClip(instance, "", 0, hold)).Span;
                        Vector3 World(Vector3 local) => hold.Translation + Vector3.Transform(local, hold.Rotation);
                        Assert.Equal(.236f, Vector3.Distance(World(new(.020116f, -.0184f, .03854f)), joints[elbow].World.Translation), .0001f);
                        float dot = MathF.Abs(Quaternion.Dot(previous, joints[elbow].World.Rotation));
                        Assert.True(dot > .95f, $"Elbow snapped at {stroke} frame {frame} ({dot}, inspect={inspect}, guard={guard})");
                        previous = joints[elbow].World.Rotation;
                        Vector3 end = World(thrust ? Sabre.Point : Sabre.Edge);
                        if (frame == contact)
                        {
                            Assert.True(end.Z < (thrust ? -1.4f : -1f));
                            Assert.True(new Vector2(end.X, end.Y).Length() < .001f);
                        }
                        if (thrust && frame == contact - 4) Assert.True(end.Z > -1.2f);
                        if (!thrust && Math.Abs(frame - contact) == 1)
                        {
                            float direction = stroke == SwordStroke.Forehand ? -1 : 1;
                            Assert.True(end.X * direction * (frame - contact) > .17f);
                        }
                        sword.Step(1f / 60);
                    }
                    Assert.Equal(ready, sword.Hold(ready));
                }

                // A late press should continue from this exact recovery pose,
                // including the elbow, rather than jumping back to guard.
                foreach (bool thrust in new[] { false, false, true })
                {
                    Transform before = sword.Hold(ready);
                    var arm = sword.Pose(before).Span[0];
                    sword.Begin(thrust);
                    Transform after = sword.Hold(ready);
                    Assert.True(Vector3.Distance(before.Translation, after.Translation) < .0001f);
                    Assert.Equal(1, MathF.Abs(Quaternion.Dot(before.Rotation, after.Rotation)), .0001f);
                    var continued = sword.Pose(after).Span[0];
                    Assert.True(Vector3.Distance(arm.Translation, continued.Translation) < .0001f);
                    sword.Step(.64f);
                }
                sword.Reset();
            }
        });
    }

    [Fact]
    public void Carbine_melee_uses_the_fitted_end_and_reserves_both_hands_until_recovery()
    {
        using EngineTestHost host = AtCottage();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;
            void Press(KeyboardControl key) => UpdateStudy(game, ref tick, key);
            void Run(float seconds)
            {
                int steps = (int)MathF.Ceiling(seconds * 60) + 1;
                for (int i = 0; i < steps; i++) game.Step(default, 1f / 60);
                tick += (ulong)steps;
                Press(KeyboardControl.None);
            }

            game.GoTo("carbine");
            Press(KeyboardControl.None);
            RifleMelee stroke = game.Melee!;
            Press(KeyboardControl.KeyJ);
            Press(KeyboardControl.Enter);
            Run(stroke.Duration);
            Assert.True(stroke.Active && !stroke.Thrust);
            Assert.Equal(0, stroke.Time);
            Press(KeyboardControl.KeyN);
            Press(KeyboardControl.Enter);
            Press(KeyboardControl.KeyU);
            Press(KeyboardControl.KeyO);
            Assert.Equal(1f / 30, stroke.Time);
            Assert.False(game.Shot!.Active || game.Bayonet!.Active);
            Press(KeyboardControl.KeyJ);
            Run(stroke.Duration);
            Assert.False(stroke.Active);
            Press(KeyboardControl.KeyO);
            Press(KeyboardControl.Enter);
            Assert.False(stroke.Active);
            Run(RifleBayonet.Duration);
            Press(KeyboardControl.Enter);
            Assert.True(stroke.Active && stroke.Thrust);
            Run(stroke.Duration);
            Assert.True(game.Bayonet!.Mounted);
            Assert.True(engine.PowderSmoke.Read().IsEmpty);
            Press(KeyboardControl.KeyU);
            Press(KeyboardControl.Enter);
            Assert.True(game.Shot.Active && !stroke.Active);
            game.GoTo("carbine");
            Press(KeyboardControl.None);
            Press(KeyboardControl.Enter);
            Assert.True(stroke.Active);
            game.GoTo("latch");
            Press(KeyboardControl.None);
            Assert.False(stroke.Active);
            Press(KeyboardControl.KeyE);
            Press(KeyboardControl.Enter);
            Assert.True(game.Latch!.Active && !stroke.Active);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rifle_melee_centres_the_striking_end_and_keeps_the_grips_through_recovery(bool flintlock)
    {
        readOnly.Host.Call(engine =>
        {
            using ContentReference source = engine.Content.OpenReference(new(flintlock ? "atelier/flint-rifle.glb" : "atelier/carbine.glb"));
            using RenderResource model = engine.Animation.OpenAnimatedMeshFromContent(new(source));
            using Appearance look = engine.Animation.CreateAnimatedMeshAppearance(new(model));
            using AnimationInstance instance = engine.Animation.CreateInstance(new(look, 1));
            var rig = engine.Animation.ReadJoints(model);
            int Joint(string name) => (int)AnimationJoints.IndexOf(rig.Span, name);
            int support = Joint("Support palm"), right = Joint("Shooting forearm"), blade = Joint("Sword bayonet");
            int[] arms = [Joint("Elbow"), Joint("Upper sleeve"), right, Joint("Shooting upper sleeve")];
            var hand = flintlock ? null : new SupportHand(rig);
            var flint = flintlock ? new FlintlockShot(rig, pistol: false) : null;
            var door = new CottageLatch(readOnly.Country, readOnly.Cottage);
            var stroke = flint?.Rifle?.Melee ?? hand!.Melee;
            var bayonet = flint?.Rifle?.Bayonet ?? hand!.Bayonet;

            foreach (bool mounted in new[] { false, true })
            foreach (var (inspect, aim) in new[] { (false, false), (true, false), (false, true) })
            {
                if (mounted != bayonet.Mounted)
                {
                    bayonet.Begin();
                    bayonet.Step(RifleBayonet.Duration);
                }
                var kit = new FieldKit(flintlock ? FieldItem.FlintRifle : FieldItem.Carbine);
                if (inspect) kit.ToggleInspect();
                Transform ready = kit.Pose(1, 0, false, aim, mounted);
                Quaternion[] previous = arms.Select(_ => ready.Rotation).ToArray();
                stroke.Begin(mounted);
                int contactFrame = (int)MathF.Round(stroke.Contact * 60);
                float extra = flintlock ? .2258f : 0;
                bool reachedContact = false;
                for (int frame = 0; stroke.Active; frame++)
                {
                    Transform hold = stroke.Hold(ready);
                    var pose = flint?.Pose(hold, kit.ThumbRoll) ?? hand!.Pose(hold, kit.ThumbRoll, door, Vector3.Zero, -Vector3.UnitZ, 75);
                    CheckArm(pose.Span[^RifleMelee.JointCount..], hold, planted: false);
                    engine.Animation.SetPose(new(instance, default, pose));
                    var joints = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfClip(instance, "", 0, hold)).Span;
                    Vector3 World(Vector3 local) => hold.Translation + Vector3.Transform(local, hold.Rotation);
                    Assert.True(Vector3.Distance(World(SupportGlove.Grip), joints[support].World.Translation) < .0001f);
                    Assert.Equal(.236f, Vector3.Distance(World(new(.0674f, -.0748f, .097f)), joints[right].World.Translation), .0001f);
                    Assert.Equal(mounted ? 1 : 0, joints[blade].World.Scale.X, .001f);
                    for (int i = 0; i < arms.Length; i++)
                    {
                        Quaternion turn = joints[arms[i]].World.Rotation;
                        float dot = MathF.Abs(Quaternion.Dot(previous[i], turn));
                        Assert.True(dot > .95f, $"Arm joint {i} snapped on frame {frame} ({dot}, thrust={mounted}, inspect={inspect}, aim={aim})");
                        previous[i] = turn;
                    }
                    Vector3 tip = World(mounted ? stroke.Point : stroke.Heel);
                    // At 60 Hz the point must still be drawn back four frames
                    // before contact, or the heel well to the right five frames out.
                    if (frame == contactFrame - (mounted ? 4 : 5))
                        Assert.True(mounted ? tip.Z > -1.25f - extra : tip.X > .30f);
                    if (frame == contactFrame)
                    {
                        Assert.True(tip.Z < (mounted ? -1.50f - extra : -.55f));
                        Assert.True(new Vector2(tip.X, tip.Y).Length() < .001f);
                        reachedContact = true;
                    }
                    stroke.Step(1f / 60);
                }
                Assert.True(reachedContact);
                Transform recovered = stroke.Hold(ready);
                Assert.True(Vector3.Distance(ready.Translation, recovered.Translation) < .0001f);
                Assert.Equal(1, MathF.Abs(Quaternion.Dot(ready.Rotation, recovered.Rotation)), .0001f);
                var rest = flint?.Pose(ready, kit.ThumbRoll) ?? hand!.Pose(ready, kit.ThumbRoll, door, Vector3.Zero, -Vector3.UnitZ, 75);
                Assert.Equal(flintlock ? 10 + SupportGlove.Count : 2, rest.Length);
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rifle_bayonet_follows_the_glove_then_the_barrel_in_both_directions(bool flintlock)
    {
        readOnly.Host.Call(engine =>
        {
            using ContentReference source = engine.Content.OpenReference(new(flintlock ? "atelier/flint-rifle.glb" : "atelier/carbine.glb"));
            using RenderResource model = engine.Animation.OpenAnimatedMeshFromContent(new(source));
            using Appearance appearance = engine.Animation.CreateAnimatedMeshAppearance(new(model));
            using AnimationInstance instance = engine.Animation.CreateInstance(new(appearance, 1));
            var rig = engine.Animation.ReadJoints(model);
            int Joint(string name) => (int)AnimationJoints.IndexOf(rig.Span, name);
            int blade = Joint("Sword bayonet"), catchStud = Joint("Bayonet catch"), palm = Joint("Support palm");
            var hand = flintlock ? null : new SupportHand(rig);
            var flint = flintlock ? new FlintlockShot(rig, pistol: false) : null;
            var door = new CottageLatch(readOnly.Country, readOnly.Cottage);
            var bayonet = flint?.Rifle?.Bayonet ?? hand!.Bayonet;
            foreach (var (inspect, aim) in new[] { (false, false), (false, true), (true, false) })
            {
                var kit = new FieldKit(flintlock ? FieldItem.FlintRifle : FieldItem.Carbine);
                if (inspect) kit.ToggleInspect();
                Transform Carry() => kit.Pose(1, 0, false, aim, bayonet.Mounted);
                Transform start = Carry();
                foreach (bool fixing in new[] { true, false })
                {
                    Quaternion previous = Carry().Rotation;
                    bool carried = false, pressed = false;
                    bayonet.Begin();
                    for (int frame = 0; bayonet.Active; frame++)
                    {
                        Transform hold = bayonet.Hold(Carry());
                        var pose = flint?.Pose(hold, kit.ThumbRoll) ?? hand!.Pose(hold, kit.ThumbRoll, door, Vector3.Zero, -Vector3.UnitZ, 75);
                        CheckArm(pose.Span[^SupportGlove.Count..], hold, bayonet.Reach == 1);
                        engine.Animation.SetPose(new(instance, default, pose));
                        var joints = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfClip(instance, "", 0, hold)).Span;
                        var glove = joints[palm].World;
                        var hilt = joints[blade].World;
                        Assert.True(MathF.Abs(Quaternion.Dot(previous, glove.Rotation)) > .98f,
                            $"Palm snapped on frame {frame} (fixing={fixing}, inspect={inspect}, aim={aim})");
                        previous = glove.Rotation;
                        if (bayonet.Mounted)
                        {
                            // Ring centre, measured from the hilt in bayonet.mjs.
                            Vector3 ring = hilt.Translation + Vector3.Transform(new Vector3(-.052f, 0, -.0724f), hilt.Rotation);
                            Vector3 barrel = hold.Translation + Vector3.Transform(new Vector3(0, 0, flintlock ? -.7827f : -.5569f), hold.Rotation);
                            Assert.True(Vector3.Distance(ring, barrel) < .0001f);
                        }
                        else if (hilt.Scale.X > 0 && bayonet.Reach == 1)
                        {
                            carried = true;
                            Assert.True(Vector3.Distance(glove.Translation, hilt.Translation) < .0001f);
                        }
                        Vector3 stud = Vector3.Transform(joints[catchStud].World.Translation - hilt.Translation, Quaternion.Conjugate(hilt.Rotation));
                        if (stud.Y < -.004f) pressed = true;
                        bayonet.Step(1f / 60);
                    }
                    Assert.True(carried && pressed);
                    Assert.Equal(fixing, bayonet.Mounted);
                    if (aim) Assert.Equal(start, Carry());
                    var rest = flint?.Pose(Carry(), kit.ThumbRoll) ?? hand!.Pose(Carry(), kit.ThumbRoll, door, Vector3.Zero, -Vector3.UnitZ, 75);
                    Assert.Equal(JointOverride.LocalScale((uint)blade, fixing ? 1 : 0), rest.Span[flintlock ? 9 : 1]);
                }
                Assert.Equal(start, Carry());
            }
        });
    }

    [Fact]
    public void Carbine_reload_moves_the_props_with_the_left_hand_and_returns_to_the_stock()
    {
        readOnly.Host.Call(engine =>
        {
            using ContentReference source = engine.Content.OpenReference(new("atelier/carbine.glb"));
            using RenderResource model = engine.Animation.OpenAnimatedMeshFromContent(new(source));
            using Appearance appearance = engine.Animation.CreateAnimatedMeshAppearance(new(model));
            using AnimationInstance instance = engine.Animation.CreateInstance(new(appearance, 1));
            var rig = engine.Animation.ReadJoints(model);
            int Joint(string name) => (int)AnimationJoints.IndexOf(rig.Span, name);
            int rod = Joint("Ramrod"), cap = Joint("Copper cap"), paper = Joint("Paper cartridge");
            int palm = Joint("Support palm"), pin = Joint("Firing pin");
            var door = new CottageLatch(readOnly.Country, readOnly.Cottage);
            var hand = new SupportHand(rig);
            var shot = new CarbineShot(rig);
            Transform carry = new FieldKit().Pose(1, 0, false, false);
            JointPose[] At(float time, bool reloadPhase = false)
            {
                shot.Step(time - shot.Time);
                Transform hold = shot.Active ? shot.Hold(carry, 0) : carry;
                var pose = hand.Pose(hold, 0, door, Vector3.Zero, -Vector3.UnitZ, 75, shot);
                if (reloadPhase && shot.Active)
                {
                    float curve = CarbineReload.Start + time;
                    CheckArm(pose.Span[^SupportGlove.Count..], hold, curve is > .85f and < 6.65f);
                }
                if (!pose.IsEmpty) engine.Animation.SetPose(new(instance, default, pose));
                return engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfClip(instance, "", 0, hold)).ToArray();
            }

            shot.Begin();
            var start = At(0);
            var strike = At(.1f);
            Assert.Equal(strike[pin].World.Translation, strike[cap].World.Translation);
            Assert.Equal(0, At(CarbineShot.Duration - .02f)[paper].World.Scale.X);
            var fired = At(CarbineShot.Duration);
            Assert.False(shot.Active);
            Assert.True(shot.Spent);
            Assert.Equal(0, fired[cap].World.Scale.X);
            Assert.True(Vector3.Distance(start[rod].World.Translation, fired[rod].World.Translation) < .0001f);

            shot.BeginReload();
            var roll = At(1.65f - CarbineReload.Start, reloadPhase: true);
            Assert.Equal(0, roll[cap].World.Scale.X);
            Assert.True(Vector3.Distance(roll[paper].World.Translation, roll[palm].World.Translation) < .08f);
            Assert.Equal(0, At(2.2f - CarbineReload.Start, reloadPhase: true)[paper].World.Scale.X);
            var raised = At(3.26f - CarbineReload.Start, reloadPhase: true);
            var down = At(3.54f - CarbineReload.Start, reloadPhase: true);
            Vector3 Stroke(JointPose[] pose) => pose[palm].World.Translation - pose[rod].World.Translation;
            Assert.True(Vector3.Distance(Stroke(raised), Stroke(down)) < .025f);
            Assert.True(raised[rod].World.Translation.Y > down[rod].World.Translation.Y + .18f);
            Assert.True(At(3.76f - CarbineReload.Start, reloadPhase: true)[palm].World.Translation.Y > down[palm].World.Translation.Y + .2f);
            var fetched = At(6.31f - CarbineReload.Start, reloadPhase: true);
            Assert.Equal(1, fetched[cap].World.Scale.X, .001f);
            Assert.True(Vector3.Distance(fetched[cap].World.Translation, fetched[palm].World.Translation) < .055f);
            var seated = At(6.52f - CarbineReload.Start, reloadPhase: true);
            Assert.True(Vector3.Distance(seated[pin].World.Translation, seated[cap].World.Translation) < .0001f);
            Vector3 Rack(JointPose[] pose) => Vector3.Transform(pose[rod].World.Translation - pose[pin].World.Translation,
                Quaternion.Conjugate(pose[pin].World.Rotation));
            Assert.True(Vector3.Distance(Rack(start), Rack(seated)) < .0001f);
            var ready = At(CarbineShot.ReloadDuration, reloadPhase: true);
            Assert.False(shot.Active);
            Assert.False(shot.Spent);
            Assert.True(Vector3.Distance(start[rod].World.Translation, ready[rod].World.Translation) < .0001f);

            // Follow the palm through the grip changes and back under the stock.
            // In particular, a half turn can otherwise flip the interpolation arc.
            foreach (bool mounted in new[] { false, true })
            foreach (var (inspect, aim) in new[] { (false, false), (false, true), (true, false) })
            {
                var kit = new FieldKit();
                if (inspect) kit.ToggleInspect();
                if (mounted && !hand.Bayonet.Mounted)
                {
                    hand.Bayonet.Begin();
                    hand.Bayonet.Step(RifleBayonet.Duration);
                }
                carry = kit.Pose(1, 0, false, aim, mounted);
                Quaternion previous = carry.Rotation;
                shot.BeginReload(mounted);
                for (int frame = 0; shot.Active; frame++)
                {
                    Transform hold = shot.Hold(carry, kit.ThumbRoll);
                    var pose = hand.Pose(hold, kit.ThumbRoll, door, Vector3.Zero, -Vector3.UnitZ, 75, shot);
                    Quaternion current = hold.Rotation * pose.Span[^SupportGlove.Count].Rotation;
                    Assert.True(MathF.Abs(Quaternion.Dot(previous, current)) > .98f,
                        $"Palm snapped on frame {frame} (inspect={inspect}, aim={aim})");
                    previous = current;
                    shot.Step(1f / 60);
                }
            }
        });
    }

    [Fact]
    public void A_visit_loads_the_cast_and_releases_the_portrait_camera_on_return_to_the_cottage()
    {
        using EngineTestHost host = AtCottage();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong step = 0;
            void Frame(ReadOnlySpan<ProductInputEvent> events)
            {
                ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, step++, 60, 1, 0, 1.0 / 60);
                game.Update(new ProductUpdate(facts, events));
            }
            void Press(KeyboardControl key) => Frame([
                new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Pressed },
                new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Released }
            ]);
            game.GoTo("party");
            Press(KeyboardControl.None);
            Press(KeyboardControl.KeyP);
            Assert.InRange(game.Player.PortraitFov!.Value, 14, 19);
            Press(KeyboardControl.KeyE);
            Press(KeyboardControl.KeyI);
            Assert.Null(game.Player.PortraitFov);
            Press(KeyboardControl.KeyP);
            Press(KeyboardControl.KeyX);
            Assert.Null(game.Player.PortraitFov);
            for (int i = 0; i < 36; i++) Frame([]);
            Press(KeyboardControl.KeyZ);
            for (int i = 0; i < 36; i++) Frame([]);
            Press(KeyboardControl.KeyP);
            game.GoTo("cottage");
            Press(KeyboardControl.None);
            Assert.Null(game.Player.PortraitFov);
            Assert.True(game.World.IsOnValley);
        });
    }

    [Fact]
    public void Cottage_table_stops_a_walker_and_leaves_an_aisle_to_the_window_seat()
    {
        using EngineTestHost host = AtCottage();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;
            game.GoTo("latch");
            UpdateStudy(game, ref tick, KeyboardControl.None);
            var country = game.Country;
            var house = country.Cottage!;
            Vector3 floor = country.LocalFromWorld(house.WorldX, house.FloorY + .125, house.WorldZ);
            float Walk(float x)
            {
                game.Player.Place(floor + new Vector3(x, 0, -.85f), 180, onFloor: true);
                var forward = new FpsInputFrame { Movement = Vector2.UnitY };
                for (int step = 0; step < 80; step++) game.Step(forward, 1f / 60);
                return game.Player.Feet.Z - floor.Z;
            }
            Assert.InRange(Walk(0), -.15f, .25f);
            Assert.InRange(Walk(-1.2f), 1.2f, 1.6f);
        });
    }

    [Fact]
    public void The_street_study_keeps_one_usable_latch_and_restores_the_rural_visit()
    {
        using var host = AtCottage();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            var reference = game.Country.StartCottage();
            var hinge = reference.HingeWorld;
            Assert.Contains("station", game.CompareQuayHouse("list"));
            Assert.Same(reference, game.Country.Cottage);
            Assert.Contains("houses=3", game.CompareQuayHouse("station"));
            Assert.Equal(hinge, game.Country.Cottage!.HingeWorld);
            Assert.True(game.Country.Cottage!.Plan.IsUrban);
            game.GoTo("latch");
            var station = game.Country.Cottage!;
            Assert.Equal("station", station.Plan.RoomLayout);
            Assert.Contains(station.SiteBounds, box => box.Min.X == -46 && box.Min.Z == 21 && box.Max.Y == 17);
            Assert.Equal(12 + station.SiteBounds.Count + station.StreetSteps, game.Latch!.ObstacleCount);
            Assert.Contains("houses=4", game.CompareQuayHouse("railway_cut"));
            Assert.Null(game.Latch);
            Assert.Contains("comparison=mapmaker/gallery", game.CompareVeranda("gallery"));
            Assert.Contains("home=mapmaker", game.PreviewHome("seeded"));
            Assert.Equal(hinge, game.Country.Cottage!.HingeWorld);
        });
    }

    [Fact]
    public void Porte_walk_reaches_the_same_customs_door_in_both_seasons()
    {
        using var host = AtCottage();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            var country = game.Country;
            var original = country.StartCottage().HingeWorld;
            var valleyHarbour = country.Atmosphere.Harbour;
            Assert.NotNull(valleyHarbour);
            Assert.False(valleyHarbour.Frozen);
            Vector3? customs = null;
            foreach (string season in (string[])["summer", "winter"])
            {
                Assert.Contains("entrance=customs", game.VisitPorte(season));
                var quay = country.Cottage!;
                Assert.NotNull(quay.Harbour);
                Assert.Equal(season == "winter", quay.Harbour.Frozen);
                Assert.Equal(quay.Harbour, country.Atmosphere.Harbour);
                customs ??= quay.HingeWorld;
                Assert.Equal(customs.Value, quay.HingeWorld);
                var door = game.Latch!;
                var start = game.Player.Feet;
                var forward = new FpsInputFrame { Movement = new(0, 1) };
                for (int j = 0; j < 780 && game.Player.Feet.Z < door.Approach.Z; j++)
                    game.Step(forward, 1f / 60);
                var end = game.Player.Feet;
                Assert.True(Vector3.Distance(end, door.Approach) < .5f && end.Z - start.Z > 33,
                    $"{season} ended at {end} from {start}, wanted {door.Approach}");
                Assert.True(end.Y - start.Y > 1.6f);
            }
            Assert.Contains("home=mapmaker", game.PreviewHome("seeded"));
            Assert.Equal(original, country.Cottage!.HingeWorld);
            Assert.Empty(country.Cottage!.SiteBounds);
            Assert.Null(country.Cottage!.Harbour);
            Assert.Equal(valleyHarbour, country.Atmosphere.Harbour);
        });
    }

    [Fact]
    public void Caravan_walk_reaches_the_hall_from_the_ruts_and_restores_the_clearing()
    {
        using var host = AtCottage();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            Assert.Contains("entrance=council", game.VisitCaravan());
            var country = game.Country;
            var camp = country.Cottage!;
            Assert.True(camp.IsCamp);
            Assert.True(camp.ExcludesTree(camp.WorldX + 24, camp.WorldZ - 30));
            var door = game.Latch!;
            var first = game.Player.Feet;
            var forward = new FpsInputFrame { Movement = new(0, 1) };
            for (int frame = 0; frame < 720 && game.Player.Feet.Z < door.Approach.Z; frame++)
                game.Step(forward, 1f / 60);
            var end = game.Player.Feet;
            Assert.True(end.Z - first.Z > 28 && Vector3.Distance(end, door.Approach) < .5f,
                $"Stopped at {end} from {first}, target {door.Approach}");
            Assert.Contains("home=mapmaker", game.PreviewHome("seeded"));
            Assert.False(country.Cottage!.HasWideClearing);
            Assert.False(country.Cottage!.ExcludesTree(camp.WorldX + 24, camp.WorldZ - 30));
            Assert.Empty(country.Cottage!.SiteBounds);
        });
    }

    [Fact]
    public void Painted_heights_walk_from_the_outer_steps_to_the_summit_door()
    {
        using var host = AtCottage();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            Assert.Contains("stairs=2", game.VisitFort());
            var country = game.Country;
            var fort = country.Cottage!;
            var door = game.Latch!;
            Assert.True(fort.IsFort);
            Assert.InRange(fort.HingeWorld.Y - fort.FloorY, .18, .19);
            Assert.InRange(fort.HingeWorld.Z - fort.WorldZ, -2.32, -2.31);
            var forward = new FpsInputFrame { Movement = new(0, 1) };
            var first = game.Player.Feet;
            for (int frame = 0; frame < 1200 && game.Player.Feet.Z < door.Approach.Z; frame++)
                game.Step(forward, 1f / 60);
            var end = game.Player.Feet;
            Assert.True(Vector3.Distance(end, door.Approach) < .5f,
                $"Stopped at {end} from {first}, target {door.Approach}");
            Assert.True(end.Y - first.Y > 6);
            Assert.Contains("home=mapmaker", game.PreviewHome("seeded"));
            Assert.Empty(country.Cottage!.SiteBounds);
        });
    }

    [Fact]
    public void Reedbank_extends_the_landing_only_for_a_complete_canal_frontage()
    {
        using var host = AtCottage();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            Assert.Contains("houses=4", game.CompareQuayHouse("reedbank"));
            var shop = game.Country.Cottage!;
            var walk = Assert.IsType<Chaos.Voxels.ChaosCottage.CanalWalk>(shop.ShopWalk);
            Assert.True(walk.Left < -200 && walk.Right > 160);
            Assert.Equal(2, walk.Lamps.Length);
            Assert.Equal((-3, -98), shop.StreetTread(0));
            game.GoTo("latch");
            var latch = game.Latch!;
            Assert.Equal(12 + shop.SiteBounds.Count + shop.StreetSteps + 3 + walk.Lamps.Length, latch.ObstacleCount);
            var boxes = new CharacterObstacle[latch.ObstacleCount];
            latch.Place(boxes);
            Assert.DoesNotContain(default(CharacterObstacle), boxes);
            Assert.Contains("houses=3", game.CompareQuayHouse("post"));
            Assert.Null(game.Country.Cottage!.ShopWalk);
            Assert.Equal((-3, -66), game.Country.Cottage!.StreetTread(0));
        });
    }

    [Fact]
    public void Night_shift_shares_one_latch_and_drops_the_machinery_on_return_to_the_cottage()
    {
        using var host = AtCottage();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            Assert.Contains("houses=3", game.CompareQuayHouse("night_shift"));
            var cottage = game.Country.Cottage!;
            Assert.Equal("lift", cottage.Plan.Id);
            double x = cottage.ClearingX - 13, z = cottage.WorldZ - 12;
            Assert.True(cottage.ExcludesTree(x, z));
            Assert.True(cottage.WithShift([], 1.25, 0, 0).Length > 0);
            game.GoTo("latch");
            Assert.Equal(12 + cottage.SiteBounds.Count + cottage.StreetSteps, game.Latch!.ObstacleCount);
            Assert.Contains("home=mapmaker", game.PreviewHome("seeded"));
            Assert.True(game.Country.Cottage!.WithShift([], 1.25, 0, 0).IsEmpty);
            Assert.False(game.Country.Cottage!.ExcludesTree(x, z));
        });
    }

    [Fact]
    public void Switching_cottages_rebuilds_the_latch_and_only_blocks_a_tower_when_present()
    {
        using EngineTestHost host = AtCottage();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            var cottage = game.Country.StartCottage();
            Assert.Equal("mapmaker", cottage.Plan.Id);
            Assert.Contains("fieldoffice", game.PreviewHome("list"));
            Assert.Same(cottage, game.Country.Cottage);
            game.GoTo("latch");
            int withTower = game.Latch!.ObstacleCount;
            var entrance = cottage.HingeWorld;

            Assert.Contains("home=fieldoffice", game.PreviewHome("fieldoffice"));
            Assert.Null(game.Latch);
            game.GoTo("latch");
            var office = game.Country.Cottage!;
            Assert.False(office.Plan.Form.Turret);
            Assert.Equal("fieldoffice", office.Plan.RoomLayout);
            Assert.Equal(10 + office.SiteBounds.Count, game.Latch!.ObstacleCount);
            Assert.Equal(entrance, game.Country.Cottage!.HingeWorld);
            Assert.Contains("home=mapmaker", game.PreviewHome("seeded"));
            game.GoTo("latch");
            Assert.Equal(withTower, game.Latch!.ObstacleCount);
        });
    }

    [Fact]
    public void Door_click_commits_once_and_the_player_can_walk_through_the_opening()
    {
        using EngineTestHost host = AtCottage();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;
            void Press(KeyboardControl key)
            {
                var facts = new ProductUpdateFacts(ProductLifecycleState.Running, 1, 1, 0, tick++, 60, 1, 0, 1.0 / 60);
                game.Update(new ProductUpdate(facts, [
                    new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Pressed },
                    new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Released }
                ]));
            }
            void Run(int steps, float walk = 0)
            {
                FpsInputFrame input = new() { Movement = new(0, walk) };
                for (int i = 0; i < steps; i++) game.Step(input, 1f / 60);
                tick += (ulong)steps;
            }

            game.GoTo("latch");
            Press(KeyboardControl.None);
            CottageLatch door = game.Latch!;
            float start = game.Player.Feet.Z;
            Run(32, 1);
            Assert.InRange(game.Player.Feet.Z - start, .35f, .60f);

            game.GoTo("latch");
            Press(KeyboardControl.None);
            Press(KeyboardControl.KeyE);
            Run(66);
            Assert.True(door.Active);
            Transform pressed = door.Lever;
            Press(KeyboardControl.KeyE);
            Assert.True(door.Returning);
            Run(36);
            Assert.False(door.Active);
            Assert.NotEqual(pressed, door.Lever);
            Assert.Equal(0f, door.Angle);

            Press(KeyboardControl.KeyE);
            Run(79);
            Assert.True(door.Angle > 0);
            Press(KeyboardControl.KeyE);
            Assert.True(door.Returning);
            Run(86);
            Assert.False(door.Active);
            Assert.True(door.Angle > 1.4f);
            Run(32, 1);
            Assert.True(game.Player.Feet.Z > start + 1.6f);
            Run(230);
            Assert.True(door.Angle > 1.4f);
            Run(42, -1);
            Run(150);
            Assert.True(game.Player.Feet.Z < start + .4f);
            Assert.Equal(0f, door.Angle);
            game.GoTo("latch");
            Press(KeyboardControl.None);
            Press(KeyboardControl.KeyJ);
            Press(KeyboardControl.KeyE);
            Run(30);
            Assert.Equal(0f, door.Time);
            Press(KeyboardControl.KeyN);
            Assert.Equal(1f / 30, door.Time);
            Press(KeyboardControl.KeyJ);
            Run(41);
            game.Player.LookBy(100, 0);
            Press(KeyboardControl.KeyH);
            Assert.True(door.Returning);
            Run(40);
            Assert.False(door.Active);
            Assert.Equal(0f, door.Angle);
        });
    }

    [Fact]
    public void Glove_tracks_the_moving_handle_across_both_lenses_and_leaves_no_overrides_on_the_support_hand()
    {
        readOnly.Host.Call(engine =>
        {
            using ContentReference source = engine.Content.OpenReference(new("atelier/carbine.glb"));
            using RenderResource model = engine.Animation.OpenAnimatedMeshFromContent(new(source));
            using Appearance appearance = engine.Animation.CreateAnimatedMeshAppearance(new(model));
            using AnimationInstance instance = engine.Animation.CreateInstance(new(appearance, 1));
            var rig = engine.Animation.ReadJoints(model);
            var hand = new SupportHand(rig);
            uint palm = AnimationJoints.IndexOf(rig.Span, "Support palm");
            uint finger = AnimationJoints.IndexOf(rig.Span, "Finger 3");
            uint little = AnimationJoints.IndexOf(rig.Span, "Finger 0");
            uint thumb = AnimationJoints.IndexOf(rig.Span, "Support thumb");
            uint thumbTip = AnimationJoints.IndexOf(rig.Span, "Thumb tip");
            uint elbow = AnimationJoints.IndexOf(rig.Span, "Elbow");
            uint shootingThumb = AnimationJoints.IndexOf(rig.Span, "Shooting thumb");
            var door = new CottageLatch(readOnly.Country, readOnly.Cottage);
            var kit = new FieldKit();

            void CheckGrip(Transform hold, ReadOnlyMemory<JointOverride> overrides, int frame)
            {
                engine.Animation.SetPose(new(instance, default, overrides));
                var pose = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfClip(instance, "", 0, hold));
                Vector3 At(uint joint) => pose.Span[(int)joint].World.Translation;
                Vector3 first = At(finger), last = At(little);
                Assert.True(Vector3.Distance(At(thumb), first) < Vector3.Distance(At(thumb), last));
                if (frame is 32 or 112) // Open palm on the way out and back.
                    Assert.True(ScreenX(At(thumbTip)) < ScreenX(first));
                if (frame is < 53 or > 92) return;

                // The thumb and index wrap the upper end of the wooden spindle.
                Assert.True(first.Y > last.Y && At(thumbTip).Y > last.Y);
                // Measure the actual bend from the knuckles and elbow in the posed mesh.
                Vector3 wrist = At(palm) + Vector3.Transform(WristOffset, pose.Span[(int)palm].World.Rotation);
                Vector3 along = Vector3.Normalize((first + last) / 2 - wrist);
                Vector3 inward = Vector3.Normalize(Vector3.Cross(along, first - last));
                Vector3 arm = Vector3.Normalize(At(elbow) - wrist);
                // Leave a few degrees for refitting the wrist to the handle after the turn.
                Assert.InRange(Vector3.Dot(arm, inward), -.42f, .70f); // 25° back, 44° toward the palm
                Assert.InRange(Vector3.Dot(arm, Vector3.Cross(inward, along)), -.27f, .27f); // 16° sideways
            }

            foreach (var (offset, fov) in new[] { (new Vector3(0, 1.65f, 0), 75f),
                (new Vector3(-.25f, 1.65f, 0), 75f), (new Vector3(.22f, .95f, .14f), 93f) })
            {
                Vector3 eye = door.Approach + offset;
                Vector3 look = Vector3.Normalize(door.Handle - eye + new Vector3(-.12f, .09f, 0));
                Assert.False(door.Begin(eye - look, look));
                Assert.True(door.Begin(eye, look));
                for (int frame = 0; frame < 160; frame++)
                {
                    Transform hold = SupportHand.Lower(kit.Pose(1f / 60, frame / 60d, true, false), door);
                    var pose = hand.Pose(hold, 0, door, eye, look, fov);
                    if (door.Active)
                    {
                        CheckArm(pose.Span[^SupportGlove.Count..], hold, frame is >= 53 and <= 92);
                        CheckGrip(hold, pose, frame);
                    }
                    if (frame == 24)
                        Assert.True(MathF.Abs(pose.ToArray().Single(p => p.Joint == finger).Rotation.Z) > .15f);
                    if (frame is >= 53 and <= 92)
                    {
                        Vector3 centre = pose.ToArray().Single(p => p.Joint == palm).Translation;
                        Vector3 inView = Vector3.Transform(centre, hold.Rotation) + hold.Translation;
                        Vector3 right = Vector3.Normalize(Vector3.Cross(look, Vector3.UnitY));
                        Vector3 up = Vector3.Cross(right, look);
                        Vector3 delta = door.Handle - eye;
                        Vector2 handle = new(Vector3.Dot(delta, right), Vector3.Dot(delta, up));
                        handle /= Vector3.Dot(delta, look) * MathF.Tan(fov * MathF.PI / 360);
                        Vector2 glove = new Vector2(inView.X, inView.Y) / (-inView.Z * MathF.Tan(FieldKit.VerticalFieldOfView * MathF.PI / 360));
                        Assert.True(Vector2.Distance(handle, glove) < .001f);
                    }
                    if (frame == (int)MathF.Ceiling(CottageLatch.Regrip * 60))
                        Assert.Equal(new[] { shootingThumb, AnimationJoints.IndexOf(rig.Span, "Sword bayonet") },
                            pose.ToArray().Select(j => j.Joint));
                    door.Step(1f / 60, door.Approach);
                }
                Assert.False(door.Active);
                door.Reset();
            }
        });
    }

    private static readonly Vector3 WristOffset = new(-.021f, -.065f, .0298f);
    private static float ScreenX(Vector3 p) => p.X / -p.Z;

    // Reconstruct the wrist from the fitted grasp and the shoulder from
    // the upper sleeve independently of the hand placement code.
    private static float CheckArm(ReadOnlySpan<JointOverride> arm, Transform hold, bool planted)
    {
        Vector3 wrist = arm[0].Translation + Vector3.Transform(WristOffset, arm[0].Rotation);
        Vector3 elbow = arm[2].Translation;
        Assert.Equal(elbow, arm[3].Translation);
        Assert.Equal(elbow, arm[4].Translation);
        Vector3 bind = new(-.059f, -.185f, .132f);
        Assert.Equal(bind.Length(), Vector3.Distance(wrist, elbow), .0001f);
        Assert.True(Vector3.Distance(elbow - wrist, Vector3.Transform(bind, arm[2].Rotation)) < .0001f);
        Vector3 up = Vector3.Transform(Vector3.Normalize(bind), arm[3].Rotation);
        if (planted)
        {
            Vector3 shoulder = hold.Translation + Vector3.Transform(elbow + .322f * up, hold.Rotation);
            Assert.True(Vector3.Distance(shoulder, new(-.306f, -.198f, -.127f)) < .0001f);
        }
        return Vector3.Dot(Vector3.Normalize(elbow - wrist), up);
    }

    [Fact]
    public void Rifle_fittings_are_independent_and_the_flintlock_reserves_both_hands()
    {
        using EngineTestHost host = AtCottage();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;
            void Press(KeyboardControl key) => UpdateStudy(game, ref tick, key);
            void Run(float seconds)
            {
                int steps = (int)MathF.Ceiling(seconds * 60) + 1;
                for (int i = 0; i < steps; i++) game.Step(default, 1f / 60);
                tick += (ulong)steps;
                Press(KeyboardControl.None);
            }

            game.GoTo("flint-rifle");
            var blade = game.Bayonet!;
            var stroke = game.Melee!;
            Press(KeyboardControl.Enter);
            Assert.True(stroke.Active && !stroke.Thrust);
            Press(KeyboardControl.KeyO);
            Assert.False(blade.Active);
            Run(stroke.Duration);
            Press(KeyboardControl.KeyO);
            Press(KeyboardControl.KeyU);
            Assert.True(blade.Active && !game.Flint!.Active);
            Run(RifleBayonet.Duration);
            game.GoTo("carbine");
            Assert.False(game.Bayonet!.Mounted);
            game.GoTo("flint-rifle");
            Assert.True(blade.Mounted);
            Press(KeyboardControl.Enter);
            Press(KeyboardControl.KeyU);
            Assert.True(stroke.Active && stroke.Thrust && !game.Flint!.Active);
            Run(stroke.Duration);
            Press(KeyboardControl.KeyU);
            Press(KeyboardControl.Enter);
            Press(KeyboardControl.KeyO);
            Assert.True(game.Flint!.Active && !stroke.Active && !blade.Active);
            Run(FlintlockShot.Duration);
            Assert.True(blade.Mounted);
        });
    }

    [Fact]
    public void Pistol_whips_leave_both_locks_alone_and_exclude_firing_and_reload()
    {
        using EngineTestHost host = AtCottage();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;
            void Press(KeyboardControl key) => UpdateStudy(game, ref tick, key);
            void Run(float seconds)
            {
                int steps = (int)MathF.Ceiling(seconds * 60) + 1;
                for (int i = 0; i < steps; i++) game.Step(default, 1f / 60);
                tick += (ulong)steps;
                Press(KeyboardControl.None);
            }

            game.GoTo("reload");
            var drum = game.Reload!.Drum;
            Press(KeyboardControl.KeyU);
            Run(RevolverShot.Duration);
            Assert.Equal(5, drum.Rounds);
            float angle = drum.Angle;
            foreach (string site in new[] { "reload", "flint-pistol" })
            {
                game.GoTo(site);
                var strike = game.Whip!;
                Press(KeyboardControl.KeyJ);
                Press(KeyboardControl.Enter);
                Run(1);
                Assert.True(strike.Active);
                Assert.Equal(0, strike.Time);
                Press(KeyboardControl.KeyN);
                Press(KeyboardControl.Enter);
                Press(KeyboardControl.KeyU);
                if (site == "reload") Press(KeyboardControl.KeyK);
                Assert.Equal(1f / 30, strike.Time);
                Assert.False(game.PistolShot!.Active || game.Reload.Active || game.Flint?.Active == true);
                Press(KeyboardControl.KeyJ);
                Run(strike.Duration);
                Assert.False(strike.Active);
                Assert.Equal(5, drum.Rounds);
                Assert.Equal(angle, drum.Angle);
                Assert.True(engine.PowderSmoke.Read().IsEmpty);
                Press(KeyboardControl.KeyU);
                Press(KeyboardControl.Enter);
                Assert.False(strike.Active);
                Assert.True(game.PistolShot.Active || game.Flint?.Active == true);
            }
        });
    }

    [Fact]
    public void Pistol_whip_drives_the_heel_through_centre_and_returns_without_stretching()
    {
        readOnly.Host.Call(engine =>
        {
            foreach (bool flintlock in new[] { false, true })
            {
                using ContentReference source = engine.Content.OpenReference(new(flintlock ? "atelier/flint-pistol.glb" : "atelier/pistol.glb"));
                using RenderResource model = engine.Animation.OpenAnimatedMeshFromContent(new(source));
                using Appearance look = engine.Animation.CreateAnimatedMeshAppearance(new(model));
                using AnimationInstance instance = engine.Animation.CreateInstance(new(look, 1));
                var rig = engine.Animation.ReadJoints(model);
                int Joint(string name) => (int)AnimationJoints.IndexOf(rig.Span, name);
                int elbow = Joint("Shooting forearm"), sleeve = Joint("Shooting upper sleeve");
                var flint = flintlock ? new FlintlockShot(rig, pistol: true) : null;
                var drum = new RevolverCylinder();
                drum.Strike();
                var revolver = flintlock ? null : new RevolverShot(rig, drum);
                var strike = flint?.Whip ?? revolver!.Whip;
                Vector3 wrist = flintlock ? new(.0214f, -.0954f, .08344f) : new(.0214f, -.0184f, .04744f);
                // A misplaced bind pivot separates the animated cuff from the
                // glove even if the runtime elbow lands in the right place.
                Transform origin = new(Vector3.Zero, Quaternion.Identity, Vector3.One);
                var bind = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfClip(instance, "", 0, origin)).Span;
                Vector3 pivot = wrist + Vector3.Normalize(new Vector3(.42f, -.48f, .87f)) * .236f;
                foreach (int joint in new[] { elbow, sleeve, Joint("Shooting elbow fold") })
                    Assert.True(Vector3.Distance(pivot, bind[joint].World.Translation) < .0001f);
                foreach (var (inspect, aim) in new[] { (false, false), (true, false), (false, true) })
                {
                    FieldKit kit = new(flintlock ? FieldItem.FlintPistol : FieldItem.Pistol);
                    if (inspect) kit.ToggleInspect();
                    Transform ready = kit.Pose(1, 0, false, aim);
                    int contact = (int)MathF.Round(strike.Contact * 60);
                    if (inspect) drum.Eject();
                    Quaternion previous = ready.Rotation;
                    strike.Begin();
                    for (int frame = 0; strike.Active; frame++)
                    {
                        Transform hold = strike.Hold(ready);
                        Vector3 World(Vector3 local) => hold.Translation + Vector3.Transform(local, hold.Rotation);
                        var pose = flint?.Pose(hold, kit.ThumbRoll) ?? revolver!.WhipPose(hold);
                        if (flintlock)
                        {
                            Assert.Equal(Quaternion.Identity, pose.Span[0].Rotation);
                            Assert.Equal(Quaternion.Identity, pose.Span[1].Rotation);
                            Assert.Equal(Quaternion.Identity, pose.Span[2].Rotation);
                        }
                        else
                        {
                            Assert.Equal(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, drum.Angle), pose.Span[0].Rotation);
                            Assert.Equal(drum.HasCases ? 1f : 0, pose.Span[1].Scale);
                        }
                        engine.Animation.SetPose(new(instance, default, pose));
                        var joints = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfClip(instance, "", 0, hold)).Span;
                        Assert.Equal(.236f, Vector3.Distance(World(wrist), joints[elbow].World.Translation), .0001f);
                        Quaternion now = joints[sleeve].World.Rotation;
                        Assert.True(MathF.Abs(Quaternion.Dot(previous, now)) > .95f,
                            $"Sleeve snapped on frame {frame}, flint={flintlock}, inspect={inspect}, aim={aim}");
                        previous = now;
                        if (frame == contact - 4) Assert.True(World(strike.Heel).X > .18f);
                        if (frame == contact)
                        {
                            Vector3 heel = World(strike.Heel);
                            Assert.True(heel.Z < -.55f && new Vector2(heel.X, heel.Y).Length() < .001f);
                            Assert.True(World(wrist).Y > heel.Y);
                        }
                        strike.Step(1f / 60);
                    }
                    Assert.Equal(ready, strike.Hold(ready));
                }
            }
        });
    }

    [Fact]
    public void Revolver_fires_six_times_then_dry_cycles_until_the_loader_seats()
    {
        using EngineTestHost host = AtCottage();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;
            void Press(KeyboardControl key) => UpdateStudy(game, ref tick, key);
            void Run(int frames)
            {
                for (int i = 0; i < frames; i++) game.Step(default, 1f / 60);
                tick += (ulong)frames;
                Press(KeyboardControl.None);
            }

            game.GoTo("reload");
            Press(KeyboardControl.None);
            var reload = game.Reload!;
            var shot = game.PistolShot!;
            Press(KeyboardControl.KeyJ);
            Press(KeyboardControl.KeyU);
            Run(10);
            Assert.True(shot.Active);
            Assert.Equal(0, shot.Time);
            Press(KeyboardControl.KeyN);
            Press(KeyboardControl.KeyN);
            Press(KeyboardControl.KeyN);
            Press(KeyboardControl.KeyK);
            Assert.False(reload.Active);
            Assert.Equal(6, reload.Drum.Rounds);
            Assert.True(engine.PowderSmoke.Read().IsEmpty);
            Press(KeyboardControl.KeyN);
            Assert.Equal(5, reload.Drum.Rounds);
            var smoke = engine.PowderSmoke.Read().ToArray();
            Assert.NotEmpty(smoke);
            Press(KeyboardControl.KeyU);
            Assert.Equal(smoke, engine.PowderSmoke.Read().ToArray());
            Press(KeyboardControl.KeyJ);
            Run(30);
            for (int i = 4; i >= 0; i--)
            {
                engine.PowderSmoke.Clear();
                Press(KeyboardControl.KeyU);
                Run(31);
                Assert.False(shot.Active);
                Assert.Equal(i, reload.Drum.Rounds);
                Assert.False(engine.PowderSmoke.Read().IsEmpty);
            }
            Assert.Equal(0, reload.Drum.Angle);
            Assert.True(reload.Drum.HasCases);
            engine.PowderSmoke.Clear();
            Press(KeyboardControl.KeyU);
            Run(12);
            Transform hold = new FieldKit(FieldItem.Pistol).Pose(1, 0, false, false);
            Assert.True(shot.Active);
            Assert.Equal(hold, shot.Hold(hold, 0));
            Assert.True(engine.PowderSmoke.Read().IsEmpty);
            Run(12);
            Press(KeyboardControl.KeyK);
            Run(47);
            Assert.False(reload.Drum.HasCases);
            Assert.Equal(6, reload.Gun.Span[6..].ToArray().Select(j => j.Translation).Distinct().Count());
            Press(KeyboardControl.KeyK);
            Run(38);
            Press(KeyboardControl.KeyU);
            Run(26);
            Assert.False(reload.Drum.HasCases);
            Assert.True(engine.PowderSmoke.Read().IsEmpty);
            Press(KeyboardControl.KeyK);
            Run(122);
            Assert.Equal(6, reload.Drum.Rounds);
            Press(KeyboardControl.KeyK);
            Run(68);
            Press(KeyboardControl.KeyU);
            Run(9);
            Assert.Equal(5, reload.Drum.Rounds);
            Assert.False(engine.PowderSmoke.Read().IsEmpty);
        });
    }

    [Fact]
    public void Revolver_locks_the_next_chamber_before_the_hammer_falls_and_carries_the_brass()
    {
        readOnly.Host.Call(engine =>
        {
            using ContentReference source = engine.Content.OpenReference(new("atelier/pistol.glb"));
            using ContentReference tool = engine.Content.OpenReference(new("atelier/loader.glb"));
            using RenderResource gun = engine.Animation.OpenAnimatedMeshFromContent(new(source));
            using RenderResource loader = engine.Animation.OpenAnimatedMeshFromContent(new(tool));
            using Appearance look = engine.Animation.CreateAnimatedMeshAppearance(new(gun));
            using AnimationInstance instance = engine.Animation.CreateInstance(new(look, 1));
            var rig = engine.Animation.ReadJoints(gun);
            int Joint(string name) => (int)AnimationJoints.IndexOf(rig.Span, name);
            int hammer = Joint("Hammer"), trigger = Joint("Trigger"), knuckle = Joint("Dispatch knuckle");
            int cylinder = Joint("Cylinder"), star = Joint("Extractor"), brass = Joint("Case 1");
            var reload = new RevolverReload(rig, engine.Animation.ReadJoints(loader));
            var shot = new RevolverShot(rig, reload.Drum);
            Transform rest = new(Vector3.Zero, Quaternion.Identity, Vector3.One);
            JointPose[] Sample(ReadOnlyMemory<JointOverride> pose)
            {
                engine.Animation.SetPose(new(instance, default, pose));
                return engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfClip(instance, "", 0, rest)).ToArray();
            }
            shot.Begin();
            shot.Step(.104f);
            var cocked = Sample(shot.Pose());
            Assert.True(cocked[hammer].World.Rotation.X > .2f);
            Assert.True(cocked[trigger].World.Rotation.X < -.1f);
            Assert.True(cocked[knuckle].World.Rotation.Y > .5f);
            Assert.Equal(.5f, cocked[cylinder].World.Rotation.Z, .0001f);
            Assert.Equal(cocked[cylinder].World.Rotation, cocked[star].World.Rotation);
            Vector3 aligned = new(0, .0939f, -.0256f);
            Assert.True(Vector3.Distance(aligned, cocked[brass].World.Translation) < .0001f);
            Assert.Equal(6, reload.Drum.Rounds);
            Assert.False(shot.Discharge);
            shot.Step(RevolverShot.Strike - shot.Time);
            var strike = Sample(shot.Pose());
            Assert.True(strike[hammer].World.Rotation.X < 0);
            Assert.Equal(cocked[cylinder].World, strike[cylinder].World);
            Assert.True(shot.Discharge);
            shot.Presented();
            shot.Step(.08f);
            Assert.False(shot.Discharge);
            Assert.True(shot.Hold(rest, 0).Rotation.X > shot.Hold(rest, 1).Rotation.X);
            Assert.True(shot.Hold(rest, 1).Rotation.X > 0);
            shot.Step(.3f);
            Assert.Equal(rest, shot.Hold(rest, 0));
            reload.Pose(rest);
            var settled = Sample(reload.Gun);
            Assert.Equal(strike[cylinder].World, settled[cylinder].World);
            Assert.True(Vector3.Distance(aligned, settled[brass].World.Translation) < .0001f);
            reload.Begin();
            reload.Step(.56f);
            reload.Cancel();
            reload.Step(1);
            Assert.Equal(5, reload.Drum.Rounds);
            Assert.Equal(MathF.PI / 3, reload.Drum.Angle, .0001f);
        });
    }

    [Fact]
    public void Reload_keeps_a_left_handed_grip_and_fixed_arm_lengths_even_when_interrupted()
    {
        readOnly.Host.Call(engine =>
        {
            using ContentReference gunSource = engine.Content.OpenReference(new("atelier/pistol.glb"));
            using ContentReference toolSource = engine.Content.OpenReference(new("atelier/loader.glb"));
            using RenderResource gun = engine.Animation.OpenAnimatedMeshFromContent(new(gunSource));
            using RenderResource tool = engine.Animation.OpenAnimatedMeshFromContent(new(toolSource));
            using Appearance look = engine.Animation.CreateAnimatedMeshAppearance(new(tool));
            using AnimationInstance hand = engine.Animation.CreateInstance(new(look, 1));
            var rig = engine.Animation.ReadJoints(tool);
            int Joint(string name) => (int)AnimationJoints.IndexOf(rig.Span, name);
            int palm = Joint("Support palm"), thumb = Joint("Support thumb"), tip = Joint("Thumb tip");
            int index = Joint("Finger 3"), little = Joint("Finger 0");
            var reload = new RevolverReload(engine.Animation.ReadJoints(gun), rig);

            void CheckGrip(Transform hold, int frame)
            {
                engine.Animation.SetPose(new(hand, default, reload.Left));
                var pose = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfClip(hand, "", 0, hold));
                Transform At(int joint) => pose.Span[joint].World;
                Vector3 centre = At(palm).Translation;
                if (frame == 70) // Enter from low centre before turning onto the cylinder.
                {
                    Assert.InRange(ScreenX(centre), -.4f, .15f);
                    Assert.True(centre.Y < -.08f);
                }

                // Check both the thumb's root on the glove and the order seen by the player.
                Vector3 root = At(thumb).Translation, first = At(index).Translation, last = At(little).Translation;
                Assert.True(Vector3.Distance(root, first) < Vector3.Distance(root, last));
                Vector3 normal = Vector3.Transform(Vector3.UnitY, At(palm).Rotation);
                Assert.True(Vector3.Dot(normal, Vector3.Normalize(-centre)) > .45f);
                Assert.True(ScreenX(At(tip).Translation) < ScreenX(first) && ScreenX(first) < ScreenX(last));
            }

            FieldKit kit = new(FieldItem.Pistol);
            foreach (int cancelAt in new[] { -1, 76, 100, 124 })
            {
                reload.Begin();
                int visible = 0;
                for (int frame = 0; frame < 220 && reload.Active; frame++)
                {
                    if (frame == cancelAt) reload.Cancel();
                    Transform hold = reload.Hold(kit.Pose(1f / 60, frame / 60d, false, false));
                    reload.Pose(hold);
                    if (reload.ShowLoader)
                    {
                        float alignment = CheckArm(reload.Left.Span[2..], hold, true);
                        if (frame == 92) Assert.InRange(alignment, -.4f, .7f);
                        CheckGrip(hold, frame);
                        visible++;
                    }
                    reload.Step(1f / 60);
                }
                Assert.True(visible > 40);
                Assert.False(reload.Active);
            }
        });
    }

    [Fact]
    public void Revolver_hands_off_the_rounds_and_preserves_the_chambers_through_interruptions()
    {
        using EngineTestHost host = AtCottage();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;
            void Update(KeyboardControl key = KeyboardControl.None)
            {
                var facts = new ProductUpdateFacts(ProductLifecycleState.Running, 1, 1, 0, tick++, 60, 1, 0, 1.0 / 60);
                game.Update(new ProductUpdate(facts, key == KeyboardControl.None ? [] : [
                    new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Pressed },
                    new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Released }
                ]));
            }
            void Run(int steps)
            {
                for (int i = 1; i < steps; i++) game.Step(default, 1f / 60);
                tick += (ulong)steps - 1;
                Update();
            }

            const KeyboardControl reload = KeyboardControl.KeyK;
            game.GoTo("reload");
            Update();
            RevolverReload action = game.Reload!;
            Assert.False(action.Active);
            Update(KeyboardControl.KeyJ);
            Update(reload);
            Run(5);
            Assert.True(action.Active);
            Assert.Equal(0, action.Time);
            Update(KeyboardControl.KeyN);
            Assert.Equal(1f / 30, action.Time);
            Update(KeyboardControl.KeyJ);
            Run(27);
            Assert.True(action.Gun.Span[0].Rotation.X < -.1f);
            Update(reload);
            Run(60);
            Assert.True(action.Loaded);
            Assert.False(action.Active);

            Update(reload);
            Run(48);
            Assert.False(action.Loaded);
            Vector3[] airborne = action.Gun.Span[6..].ToArray().Select(j => j.Translation).ToArray();
            Assert.Equal(6, airborne.Distinct().Count());
            Run(48);
            Assert.True(action.ShowLoader);
            Update(reload);
            Assert.True(action.Cancelling);
            Run(68);
            Assert.False(action.Active);
            Assert.False(action.Loaded);
            Assert.False(action.ShowLoader);

            // Opening the empty gun again must not throw a second set of cases.
            Update(reload);
            Run(48);
            Assert.All(action.Gun.Span[6..].ToArray(), j => Assert.Equal(JointOverride.LocalScale(j.Joint, 0), j));
            Run(54);
            Assert.True(action.ShowLoader);
            Assert.Equal(action.Left.Span[0].Translation, action.Left.Span[1].Translation);
            Assert.False(action.Loaded);
            Run(15);
            Assert.True(action.Loaded);
            Run(27);
            Assert.True(Vector3.Distance(action.Left.Span[0].Translation, action.Left.Span[1].Translation) > .06f);
            Assert.Equal(action.Gun.Span[5].Translation, action.Left.Span[1].Translation);
            Update(KeyboardControl.KeyX);
            Assert.True(action.Cancelling);
            Run(70);
            Assert.False(action.Active);
            Assert.True(action.Loaded);
            Assert.Equal(Quaternion.Identity, action.Gun.Span[0].Rotation);
            game.GoTo("reload");
            Update(reload);
            Run(122);
            Assert.True(action.ShowLoader);
            Run(90);
            Assert.False(action.Active);
            Assert.True(action.Loaded);
            Assert.Equal(Quaternion.Identity, action.Gun.Span[0].Rotation);
            game.GoTo("latch");
            Update(KeyboardControl.None);
            Assert.False(action.ShowLoader);
            Assert.False(game.Latch!.Active);
        });
    }
}
