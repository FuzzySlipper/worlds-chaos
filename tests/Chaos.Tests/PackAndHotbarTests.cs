using Chaos.Range;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using Xunit;

namespace Chaos.Tests;

public sealed class PackAndHotbarTests
{
    private static void StepFrames(ChaosProduct game, ref ulong tick, int count, ReadOnlySpan<ProductInputEvent> firstFrameEvents = default)
    {
        for (int i = 0; i < count; i++)
        {
            ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, tick++, 60, 1, 0, 1.0 / 60);
            game.Update(new ProductUpdate(facts, i == 0 ? firstFrameEvents : default));
        }
    }

    private static void PressKey(ChaosProduct game, ref ulong tick, KeyboardControl key)
    {
        ProductInputEvent[] events =
        [
            new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Pressed },
            new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Released },
        ];
        StepFrames(game, ref tick, 1, events);
    }

    [Fact]
    public void Starting_weapons_ammo_and_supplies_are_real_pack_items_and_reloading_consumes_pack_ammo()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            game.Start();
            ChaosWorld world = game.World;
            Assert.True(world.TryGetPlayerPack(out HoldsThings? pack));

            Assert.Equal(1ul, world.PlayerItemCount(ChaosGoods.Carbine.Id));
            Assert.Equal(1ul, world.PlayerItemCount(ChaosGoods.Revolver.Id));
            Assert.Equal(1ul, world.PlayerItemCount(ChaosGoods.FlintPistol.Id));
            Assert.Equal(1ul, world.PlayerItemCount(ChaosGoods.FlintRifle.Id));
            Assert.Equal(1ul, world.PlayerItemCount(ChaosGoods.Sabre.Id));
            Assert.Equal(1ul, world.PlayerItemCount(ChaosGoods.Pickaxe.Id));
            Assert.Equal(1ul, world.PlayerItemCount(ChaosGoods.Sledgehammer.Id));
            Assert.Equal(ChaosGoods.StartingBombs, world.PlayerItemCount(ChaosGoods.Bomb.Id));
            Assert.Equal(ChaosGoods.StartingCarbineAmmo, world.PlayerItemCount(ChaosGoods.CarbineAmmo.Id));
            Assert.Equal(ChaosGoods.StartingRevolverAmmo, world.PlayerItemCount(ChaosGoods.RevolverAmmo.Id));
            Assert.Equal(ChaosGoods.StartingFlintAmmo, world.PlayerItemCount(ChaosGoods.FlintAmmo.Id));
            Assert.Equal(ChaosGoods.StartingBandages, world.PlayerItemCount(ChaosGoods.Bandage.Id));
            Assert.Equal(ChaosGoods.StartingHardtack, world.PlayerItemCount(ChaosGoods.Hardtack.Id));
            Assert.Equal((int)ChaosGoods.StartingCarbineAmmo, world.Armory.ReserveCarbine);

            // Fire and reload the carbine: reserve ammo must be consumed directly from the real pack container.
            Assert.True(world.BeginPlayerAttack(WeaponIds.Carbine, game.Player.Forward, game.Player.Eyes));
            Assert.False(world.Armory.CarbineLoaded);
            Assert.Null(world.Armory.BeginReload(world.Weapons));
            ulong tick = 0;
            StepFrames(game, ref tick, 480); // 8 s > 6.95 s reload
            Assert.True(world.Armory.CarbineLoaded);
            Assert.Equal(ChaosGoods.StartingCarbineAmmo - 1, world.PlayerItemCount(ChaosGoods.CarbineAmmo.Id));
            Assert.Equal((int)(ChaosGoods.StartingCarbineAmmo - 1), world.Armory.ReserveCarbine);
            Assert.Equal(pack!.Lots.Count, pack.Lots.Count);
        });
    }

    [Fact]
    public void Numeric_keys_trigger_hotbar_weapons_consumables_and_empty_slots()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            game.Start();
            ChaosWorld world = game.World;
            ulong tick = 0;
            StepFrames(game, ref tick, 2);

            Assert.Equal("carbine", world.Armory.Selected);

            PressKey(game, ref tick, KeyboardControl.Digit2);
            Assert.Equal("pistol", world.Armory.Selected);

            PressKey(game, ref tick, KeyboardControl.Digit3);
            Assert.Equal("flint-pistol", world.Armory.Selected);

            PressKey(game, ref tick, KeyboardControl.Digit4);
            Assert.Equal("flint-rifle", world.Armory.Selected);

            PressKey(game, ref tick, KeyboardControl.Digit5);
            Assert.Equal("sword", world.Armory.Selected);

            PressKey(game, ref tick, KeyboardControl.Digit6);
            Assert.Equal("pickaxe", world.Armory.Selected);

            PressKey(game, ref tick, KeyboardControl.Digit7);
            Assert.Equal("sledgehammer", world.Armory.Selected);

            PressKey(game, ref tick, KeyboardControl.Digit8);
            Assert.Equal("bomb", world.Armory.Selected);

            PressKey(game, ref tick, KeyboardControl.Digit1);
            Assert.Equal("carbine", world.Armory.Selected);

            PressKey(game, ref tick, KeyboardControl.Digit5);
            Assert.Equal("sword", world.Armory.Selected);

            // Damage player and press Digit9 (Field Bandage) and Digit0 (Hardtack Ration):
            // consumables trigger at once without replacing the equipped sword.
            world.Harm.Hurt(world.Player, new Blow(10.0, "test", null));
            double wounded = world.PlayerHealth;
            Assert.True(wounded < world.PlayerMaxHealth - 5.0);

            PressKey(game, ref tick, KeyboardControl.Digit9);
            Assert.Equal("sword", world.Armory.Selected);
            Assert.Equal(ChaosGoods.StartingBandages - 1, world.PlayerItemCount(ChaosGoods.Bandage.Id));
            Assert.True(world.PlayerHealth > wounded);

            double afterBandage = world.PlayerHealth;
            PressKey(game, ref tick, KeyboardControl.Digit0);
            Assert.Equal("sword", world.Armory.Selected);
            Assert.Equal(ChaosGoods.StartingHardtack - 1, world.PlayerItemCount(ChaosGoods.Hardtack.Id));
            Assert.True(world.PlayerHealth > afterBandage);

            // Clearing slot 10 makes Digit0 an empty slot that unequips to bare hands (fists).
            world.Arranging.Open();
            Assert.Null(world.Arranging.Point(0, 10, world.Arranging.KeyOf(0, 10)));
            Assert.Null(world.Arranging.Empty());
            world.ClosePackAndHotbar();
            PressKey(game, ref tick, KeyboardControl.Digit0);
            Assert.Equal("fists", world.Armory.Selected);
        });
    }

    [Fact]
    public void Stashing_weapon_and_ammo_in_redgate_chest_updates_armory_and_blocks_equip_until_retrieved()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            game.Start();
            ChaosWorld world = game.World;
            ulong tick = 0;
            StepFrames(game, ref tick, 2);

            // Stand right next to the Quartermaster's Chest in Redgate and open it via Search.
            Assert.True(world.Things.TryGet(ChaosMap.RedgateChestId, out Usable chest));
            game.Player.Place(chest.Placed.At + new System.Numerics.Vector3(0, 0, 1.2f), 0f, onFloor: true);
            StepFrames(game, ref tick, 2);

            Assert.Null(world.OpenContainer(ChaosMap.RedgateChestId));
            Assert.True(world.Search.IsOpen);
            Assert.Equal(ChaosMap.RedgateChestId, world.Search.Showing);
            Assert.True(world.Search.Inside.Count > 0);

            // Find the carbine in player's own pack and move it into the chest.
            int carbineSlot = -1;
            for (int i = 0; i < world.Search.Mine.Places.Count; i++)
            {
                if (world.Search.Mine.Places[i] is SearchLine line && line.Lot.Item == ChaosGoods.Carbine.Id)
                {
                    carbineSlot = i;
                    break;
                }
            }
            Assert.True(carbineSlot >= 0);

            world.Search.Choose(ofOwn: true, carbineSlot);
            Assert.Null(world.Search.PickUp());
            world.Search.Turn();
            Assert.Null(world.Search.PutDown());
            StepFrames(game, ref tick, 2);

            // Carbine is now in the chest, not in the pack, so Armory dropped to fists.
            Assert.Equal(0ul, world.PlayerItemCount(ChaosGoods.Carbine.Id));
            Assert.Equal("fists", world.Armory.Selected);
            Assert.Contains(world.Search.Inside, line => line.Lot.Item == ChaosGoods.Carbine.Id);

            // Close pack and try pressing Digit1 (Carbine hotbar slot): refused and stays on fists.
            world.ClosePackAndHotbar();
            Refusal? refusal = world.PressHotbarSlot(1);
            Assert.NotNull(refusal);
            Assert.Equal("fists", world.Armory.Selected);

            // Open chest again, retrieve the carbine back into the pack, and Digit1 equips it again.
            Assert.Null(world.OpenContainer(ChaosMap.RedgateChestId));
            int chestCarbine = -1;
            for (int i = 0; i < world.Search.Open.Places.Count; i++)
            {
                if (world.Search.Open.Places[i] is SearchLine line && line.Lot.Item == ChaosGoods.Carbine.Id)
                {
                    chestCarbine = i;
                    break;
                }
            }
            Assert.True(chestCarbine >= 0);
            world.Search.Choose(ofOwn: false, chestCarbine);
            Assert.Null(world.Search.PickUp());
            world.Search.Turn();
            Assert.Null(world.Search.PutDown());
            world.ClosePackAndHotbar();

            Assert.Equal(1ul, world.PlayerItemCount(ChaosGoods.Carbine.Id));
            Assert.Null(world.PressHotbarSlot(1));
            Assert.Equal("carbine", world.Armory.Selected);
        });
    }

    [Fact]
    public void Pack_split_sort_hotbar_rebind_and_save_reload_preserve_slots_and_hotbar()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            game.Start();
            ChaosWorld world = game.World;
            ulong tick = 0;
            StepFrames(game, ref tick, 2);

            // Open pack with KeyI, split carbine-ammo stack in half into a later slot, and move sabre to slot 18.
            PressKey(game, ref tick, KeyboardControl.KeyI);
            Assert.True(world.Search.IsOpen);

            int ammoSlot = -1, sabreSlot = -1;
            for (int i = 0; i < world.Search.Mine.Places.Count; i++)
            {
                if (world.Search.Mine.Places[i] is SearchLine line)
                {
                    if (line.Lot.Item == ChaosGoods.CarbineAmmo.Id) ammoSlot = i;
                    if (line.Lot.Item == ChaosGoods.Sabre.Id) sabreSlot = i;
                }
            }
            Assert.True(ammoSlot >= 0);
            Assert.True(sabreSlot >= 0);

            world.Search.Choose(ofOwn: true, ammoSlot);
            Assert.Null(world.Search.PickUp(half: true));
            world.Search.Choose(ofOwn: true, 15);
            Assert.Null(world.Search.PutDown());

            world.Search.Choose(ofOwn: true, sabreSlot);
            Assert.Null(world.Search.PickUp());
            world.Search.Choose(ofOwn: true, 18);
            Assert.Null(world.Search.PutDown());

            // Put sabre onto hotbar slot 9 and clear slot 6 via Arranging.
            world.Search.Choose(ofOwn: true, 18);
            Assert.Null(world.Arranging.Take());
            Assert.True(world.Arranging.IsOpen);
            Assert.Null(world.Arranging.Point(0, 9, world.Arranging.KeyOf(0, 9)));
            Assert.Null(world.Arranging.PutDown());
            Assert.False(world.Arranging.IsOpen);

            world.Arranging.Open();
            Assert.Null(world.Arranging.Point(0, 6, world.Arranging.KeyOf(0, 6)));
            Assert.Null(world.Arranging.Empty());
            world.ClosePackAndHotbar();

            // Save & reload in place.
            game.ReloadInPlace();
            ChaosWorld reloaded = game.World;
            Assert.True(reloaded.TryGetPlayerPack(out HoldsThings? reloadedPack));

            // Sabre stays in pack slot 18, split carbine ammo stays in slot 15 (total still 24).
            Assert.Equal(ChaosGoods.Sabre.Id, reloadedPack!.Places[18]?.Item);
            Assert.Equal(ChaosGoods.CarbineAmmo.Id, reloadedPack.Places[15]?.Item);
            Assert.Equal(ChaosGoods.StartingCarbineAmmo, reloaded.PlayerItemCount(ChaosGoods.CarbineAmmo.Id));

            // Hotbar slot 9 equips sabre, slot 6 is empty (switches to bare hands).
            Assert.Null(reloaded.PressHotbarSlot(9));
            Assert.Equal("sword", reloaded.Armory.Selected);
            Assert.Null(reloaded.PressHotbarSlot(6));
            Assert.Equal("fists", reloaded.Armory.Selected);

            // Sorting packs items neatly from slot 0.
            reloaded.TogglePack();
            Assert.Null(reloaded.Search.Sort());
            Assert.NotNull(reloadedPack.Places[0]);
            reloaded.ClosePackAndHotbar();
        });
    }

    [Fact]
    public void Pack_open_blocks_weapon_fire_and_digit0_no_longer_triggers_party_portrait_debug()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            game.Start();
            ulong tick = 0;
            StepFrames(game, ref tick, 2);

            // Open pack with Tab and press primary fire: carbine must NOT discharge while pack is open.
            PressKey(game, ref tick, KeyboardControl.Tab);
            Assert.True(game.World.IsPackOrHotbarOpen);
            Assert.True(game.World.Armory.CarbineLoaded);

            ProductInputEvent[] click =
            [
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Pressed },
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Released },
            ];
            StepFrames(game, ref tick, 2, click);
            Assert.True(game.World.Armory.CarbineLoaded);

            // Close pack with Tab.
            PressKey(game, ref tick, KeyboardControl.Tab);
            Assert.False(game.World.IsPackOrHotbarOpen);

            // Verify Digit0 no longer acts as the old CottageParty portrait debug shortcut.
            game.GoTo("party");
            PressKey(game, ref tick, KeyboardControl.Digit0);
            Assert.Null(game.Player.PortraitFov);
        });
    }

    [Fact]
    public void Every_real_item_has_a_picture_wired_for_pack_and_hotbar()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            game.Start();
            ChaosWorld world = game.World;
            string picturesDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../content/pictures"));

            string[] itemIds =
            [
                "carbine", "revolver", "flint-pistol", "flint-rifle", "sabre", "pickaxe", "sledgehammer",
                "bomb", "carbine-ammo", "revolver-ammo", "flint-ammo", "bandage", "hardtack", "grain",
            ];
            foreach (string id in itemIds)
            {
                Assert.True(ChaosGoods.TryGet(id, out var def));
                string? rel = ChaosInventory.PictureOf(def.Id);
                Assert.Equal($"pictures/{id}.svg", rel);
                Assert.True(File.Exists(Path.Combine(picturesDir, $"{id}.svg")), $"Missing icon file for {id}.");
            }

            // Pack and hotbar rows resolve picture paths cleanly.
            HotbarHudSlot[] bar = world.OnHotbarHud();
            Assert.Equal(ChaosGoods.HotbarSlots, bar.Length);
            foreach (HotbarHudSlot slot in bar)
                Assert.Contains("pictures/", slot.Picture, StringComparison.Ordinal);

            world.TogglePack();
            Assert.True(world.Search.IsOpen);
            foreach (SearchLine? maybeLine in world.Search.Mine.Places)
                if (maybeLine is SearchLine line)
                    Assert.NotNull(world.PackWords.Picture(line));
            world.ClosePackAndHotbar();
        });
    }

    [Fact]
    public void Pack_filters_cycle_with_keys_load_bar_reports_pack_and_granary_and_timings_records_parts()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            game.Start();
            ChaosWorld world = game.World;
            ulong tick = 0;
            StepFrames(game, ref tick, 2);

            // 1. Pack filters (Weapons, Ammo, Supplies, Cargo) cycle forward with KeyG and backward with KeyQ.
            Assert.Equal(4, world.Search.Filters.Count);
            Assert.Equal(-1, world.Search.Filter);

            PressKey(game, ref tick, KeyboardControl.KeyI);
            Assert.True(world.Search.IsOpen);

            PressKey(game, ref tick, KeyboardControl.KeyG);
            Assert.Equal(0, world.Search.Filter);
            Assert.Equal("Weapons", world.Search.Filters[world.Search.Filter].Name);

            Lot carbineLot = Assert.Single(world.Search.Own, l => l.Lot.Item == ChaosGoods.Carbine.Id).Lot;
            Lot ammoLot = Assert.Single(world.Search.Own, l => l.Lot.Item == ChaosGoods.CarbineAmmo.Id).Lot;
            Lot bandageLot = Assert.Single(world.Search.Own, l => l.Lot.Item == ChaosGoods.Bandage.Id).Lot;

            Assert.False(world.Search.Fades(carbineLot));
            Assert.True(world.Search.Fades(ammoLot));
            Assert.True(world.Search.Fades(bandageLot));

            PressKey(game, ref tick, KeyboardControl.KeyG);
            Assert.Equal("Ammo", world.Search.Filters[world.Search.Filter].Name);
            Assert.False(world.Search.Fades(ammoLot));
            Assert.True(world.Search.Fades(carbineLot));

            PressKey(game, ref tick, KeyboardControl.KeyG);
            Assert.Equal("Supplies", world.Search.Filters[world.Search.Filter].Name);
            Assert.False(world.Search.Fades(bandageLot));
            Assert.True(world.Search.Fades(ammoLot));

            PressKey(game, ref tick, KeyboardControl.KeyQ);
            Assert.Equal("Ammo", world.Search.Filters[world.Search.Filter].Name);

            // 2. IPackWords.Load reports player pack load ratio cleanly.
            (double Has, double Most)? packLoad = world.PackWords.Load(world.Search, own: true);
            Assert.NotNull(packLoad);
            Assert.True(packLoad!.Value.Has > 0);
            Assert.Equal(ChaosGoods.PlayerCapacity, packLoad.Value.Most);

            world.ClosePackAndHotbar();

            // 3. Timings + SlowDebugModule record Chaos's named Update parts when enabled.
            var registrar = new CaptureModules();
            game.RegisterDebugCommands(registrar);
            var slow = Assert.Single(registrar.Modules.OfType<RustyWorlds.Developing.SlowDebugModule>());
            Assert.True(slow.On().Succeeded);
            StepFrames(game, ref tick, 4);
            string partsText = slow.Parts().Message;
            Assert.Contains("simulation steps", partsText);
            Assert.Contains("terrain and town streaming", partsText);
            Assert.Contains("scene publish", partsText);
            Assert.True(slow.Off().Succeeded);
        });
    }

    private sealed class CaptureModules : Rusty.Engine.Debugging.IDebugCommandModuleRegistrar
    {
        internal List<Rusty.Engine.Debugging.IDebugCommandModule> Modules { get; } = [];
        public Rusty.Engine.Debugging.DebugCommandRegistrationResult Register<TModule>(TModule module)
            where TModule : class, Rusty.Engine.Debugging.IDebugCommandModule
        {
            Modules.Add(module);
            return default;
        }
    }
}
