using System.Numerics;
using Chaos.World;
using RustyWorlds.Actors;
using RustyWorlds.Days;
using RustyWorlds.Towns;

namespace Chaos.Towns;

/// <summary>Parts of Winter Porte's 24-hour day, driven by the single world clock in seconds.</summary>
internal enum PorteDayPart
{
    Morning,
    MorningWork,
    Noon,
    AfternoonWork,
    Evening,
    Night,
}

internal enum PorteRole
{
    DayWatch,
    NightWatch,
    PortWork,
    Market,
    TradeWork,
    Townsfolk,
    Traveller,
}

internal sealed record PorteResidentSpec(
    string OriginName,
    string DisplayName,
    string BodyKind,
    PorteRole Role,
    string PreferredHomeKind,
    string WorkLine,
    string RestLine);

/// <summary>
/// The 20 named residents of Winter Porte and their deterministic day/weather/homeless schedule on
/// <see cref="RustyWorlds.Days.Reasons"/> and <see cref="RustyWorlds.Towns.Town"/>.
/// Where any resident is at any hour follows purely from who they are, the clock, the weather, and what has
/// happened to Winter Porte — never from whether the player is near.
/// </summary>
internal sealed class ChaosPorteDay(Func<Town> town, Func<bool> isRaining)
{
    internal const double DaySeconds = 24.0 * 3600.0;

    private static readonly (double Hour, PorteDayPart Part)[] Schedule =
    [
        (6.0, PorteDayPart.Morning),
        (8.0, PorteDayPart.MorningWork),
        (12.0, PorteDayPart.Noon),
        (13.5, PorteDayPart.AfternoonWork),
        (17.5, PorteDayPart.Evening),
        (21.5, PorteDayPart.Night),
    ];

    internal static readonly PorteResidentSpec[] Residents =
    [
        // 2 Gate Watch — alternating shifts so the South Gate is guarded around the clock.
        new("porte-sera", "Sera Vance", "guard", PorteRole.DayWatch, "chandler",
            "Holding day watch at the South Gate. Keep wagons clear of the arch.",
            "Off gate shift until dawn; Corin holds the South Gate tonight."),
        new("porte-corin", "Corin Hal", "guard", PorteRole.NightWatch, "chandler",
            "Night watch at the South Gate. Lanterns stay lit down Lantern Row.",
            "Catching the afternoon air before taking the South Gate watch at dusk."),

        // 5 Harbour & Customs.
        new("porte-olen", "Harbourmaster Olen", "man", PorteRole.PortWork, "customs",
            "Checking manifests by the Customs House. The ferry packet runs on the tide.",
            "Stepping away from the quay ledgers for a breather."),
        new("porte-miri", "Clerk Miri", "woman", PorteRole.PortWork, "customs",
            "Tallying bale weights and harbour dues for the Customs House.",
            "Rested my ink fingers — back to the quay books after the break."),
        new("porte-tov", "Purser Tov", "man", PorteRole.PortWork, "packet",
            "Selling ferry passage and sorting mail at the Packet Steps.",
            "The packet bell hasn't rung yet; taking a quiet seat in town."),
        new("porte-bramwell", "Porter Bramwell", "farmhand", PorteRole.PortWork, "yali",
            "Hauling crates off Bale Wharf before the tide turns.",
            "Shoulders ache from silk bales — glad for a bench."),
        new("porte-nessa", "Porter Nessa", "maid", PorteRole.PortWork, "townhouse",
            "Weighing freight in Porters' Court and sending carts up the High Steps.",
            "Done hauling for the hour; the breeze off the bay feels good."),

        // 7 Silk Market & Shopkeepers.
        new("porte-pip", "Hawker Pip", "keeper", PorteRole.Market, "townhouse",
            "Fresh bolt cloth and ribbon at the Silk Market stalls!",
            "Packing the stall awning for a quiet spell by the square."),
        new("porte-ren", "Hawker Ren", "woman", PorteRole.Market, "townhouse",
            "Spices, sea-salt, and oil lamps right here in the Silk Market.",
            "Market slows a touch now — good time to sit by the pavilion."),
        new("porte-daro", "Chandler Daro", "keeper", PorteRole.TradeWork, "chandler",
            "Tar, cordage, and tallow at the Ship Chandler's counter.",
            "Shutting the chandlery ledger for a short rest."),
        new("porte-yael", "Mercer Yael", "weaver", PorteRole.TradeWork, "mercer",
            "Fine dyed wool and raw silk at the Mercer's hall.",
            "Stepping out from the bolts of cloth to see the square."),
        new("porte-sola", "Sola of the Coffee House", "maid", PorteRole.TradeWork, "coffee",
            "Hot coffee and spiced buns along Lantern Row.",
            "Kettle's banked low; taking a moment on the step."),
        new("porte-orla", "Bathkeeper Orla", "weaver", PorteRole.TradeWork, "baths",
            "Stoking the boilers at the Harbour Baths down on the east wharf.",
            "Letting the steam clear before the evening bathers come."),
        new("porte-tamsin", "Weaver Tamsin", "weaver", PorteRole.Market, "mercer",
            "Dyed trimmings and sailcloth on the Silk Market terrace.",
            "Resting my loom hands in the square."),

        // 6 Townsfolk, Crafters & Travellers.
        new("porte-kael", "Ferryman Kael", "man", PorteRole.PortWork, "yali",
            "Watching the moorings and water gauge at Packet Steps.",
            "Sea's calm inside the mole — easy evening on the quay."),
        new("porte-jora", "Sailmaker Jora", "farmhand", PorteRole.TradeWork, "townhouse",
            "Stitching canvas by Sail Court while the daylight holds.",
            "Put the palm and needle down for the hour."),
        new("porte-ives", "Cooper Ives", "man", PorteRole.Market, "townhouse",
            "Hooped casks and herring barrels on the market edge.",
            "Taking a turn through the Silk Market before supper."),
        new("porte-mava", "Elder Mava", "grandmother", PorteRole.Townsfolk, "yali",
            "Watching the High Steps and listening to the harbour gulls.",
            "Best bench in Winter Porte — you can watch both the gate and the sea."),
        new("porte-fenn", "Fenn the Stroller", "farmhand", PorteRole.Townsfolk, "townhouse",
            "Making the rounds from the Silk Market down to the wharf.",
            "No hurry today — Winter Porte runs on the tide, not the whip."),
        new("porte-lin", "Traveller Lin", "woman", PorteRole.Traveller, "packet",
            "Waiting on the next ferry north out of Winter Porte.",
            "Staying at the harbour quarters until my packet sails."),
    ];

    private static readonly Dictionary<string, PorteResidentSpec> SpecByOrigin =
        Residents.ToDictionary(r => r.OriginName, StringComparer.Ordinal);

    private readonly Dictionary<ActorId, (PorteResidentSpec Spec, int? Home, int? Work)> assigned = [];

    internal static bool IsPorteResident(string originName) => SpecByOrigin.ContainsKey(originName);

    internal static string? DisplayNameOf(string originName) =>
        SpecByOrigin.TryGetValue(originName, out PorteResidentSpec? spec) ? spec.DisplayName : null;

    internal static PorteResidentSpec? SpecOf(string originName) =>
        SpecByOrigin.TryGetValue(originName, out PorteResidentSpec? spec) ? spec : null;

    internal int? HomeOf(ActorId who) => assigned.TryGetValue(who, out var info) ? info.Home : null;
    internal int? WorkOf(ActorId who) => assigned.TryGetValue(who, out var info) ? info.Work : null;

    /// <summary>Current day part and exact world-clock second when the next day part begins.</summary>
    internal static (PorteDayPart Part, double Until) At(double nowSeconds)
    {
        double dayStart = Math.Floor(nowSeconds / DaySeconds) * DaySeconds;
        double hour = (nowSeconds - dayStart) / 3600.0;
        int next = -1;
        for (int i = Schedule.Length - 1; i >= 0 && Schedule[i].Hour > hour + 1e-9; i--) next = i;
        if (next < 0)
            return (Schedule[^1].Part, dayStart + DaySeconds + Schedule[0].Hour * 3600.0);
        return (next == 0 ? Schedule[^1].Part : Schedule[next - 1].Part, dayStart + Schedule[next].Hour * 3600.0);
    }

    /// <summary>Exact world-clock second when the current day part began.</summary>
    internal static double Began(double nowSeconds)
    {
        double dayStart = Math.Floor(nowSeconds / DaySeconds) * DaySeconds;
        double hour = (nowSeconds - dayStart) / 3600.0;
        int idx = Array.FindLastIndex(Schedule, s => s.Hour <= hour + 1e-9);
        return idx < 0 ? dayStart - DaySeconds + Schedule[^1].Hour * 3600.0 : dayStart + Schedule[idx].Hour * 3600.0;
    }

    /// <summary>Deterministically assigns every resident a home building and preferred workplace from Winter Porte's buildings.</summary>
    internal void MoveIn(IReadOnlyList<(ActorId Who, PorteResidentSpec Spec)> people, IReadOnlyList<Building> buildings)
    {
        assigned.Clear();
        Dictionary<int, int> freeBeds = buildings.ToDictionary(b => b.Number, b => b.RoomFor(ChaosTownGood.Bed));
        Dictionary<int, int> freePort = buildings.ToDictionary(b => b.Number, b => b.RoomFor(ChaosTownGood.PortWork));
        Dictionary<int, int> freeTrade = buildings.ToDictionary(b => b.Number, b => b.RoomFor(ChaosTownGood.TradeWork));

        // 1. Assign homes: match PreferredHomeKind first, then any intact building with a resident bed.
        foreach ((ActorId who, PorteResidentSpec spec) in people)
        {
            int? home = null;
            if (spec.Role != PorteRole.Traveller)
            {
                foreach (Building b in buildings)
                {
                    if (b.Number == Building.OpenAir || freeBeds[b.Number] <= 0) continue;
                    if (b.Kind.Equals(spec.PreferredHomeKind, StringComparison.Ordinal))
                    {
                        home = b.Number;
                        freeBeds[b.Number]--;
                        break;
                    }
                }
                if (home is null)
                {
                    foreach (Building b in buildings)
                    {
                        if (b.Number == Building.OpenAir || freeBeds[b.Number] <= 0) continue;
                        home = b.Number;
                        freeBeds[b.Number]--;
                        break;
                    }
                }
            }
            assigned[who] = (spec, home, null);
        }

        // 2. Assign building workplaces for PortWork and TradeWork (prefers their own home/shop building first).
        foreach ((ActorId who, PorteResidentSpec spec) in people)
        {
            if (spec.Role is not (PorteRole.PortWork or PorteRole.TradeWork)) continue;
            Dictionary<int, int> pool = spec.Role == PorteRole.PortWork ? freePort : freeTrade;
            int? home = assigned[who].Home;
            int? work = null;
            if (home is int h && pool.GetValueOrDefault(h) > 0)
            {
                work = h;
                pool[h]--;
            }
            else
            {
                foreach (Building b in buildings)
                {
                    if (b.Number == Building.OpenAir || pool[b.Number] <= 0) continue;
                    if (b.Kind.Equals(spec.PreferredHomeKind, StringComparison.Ordinal))
                    {
                        work = b.Number;
                        pool[b.Number]--;
                        break;
                    }
                }
                if (work is null)
                {
                    foreach (Building b in buildings)
                    {
                        if (b.Number == Building.OpenAir || pool[b.Number] <= 0) continue;
                        work = b.Number;
                        pool[b.Number]--;
                        break;
                    }
                }
            }
            assigned[who] = (spec, home, work);
        }
    }

    internal Reason[] Lines(Ledger ledger) =>
    [
        Reason.WhatBecame(ledger),
        Reason.WithSomebody(ledger),
        new("no home any more", Homeless),
        new("rain", SheltersFromRain) { IsUsual = true },
        new("their day", Usual) { IsUsual = true },
    ];

    private Stay? Homeless(ActorId who, double at)
    {
        if (!assigned.TryGetValue(who, out var info)) return null;
        if (info.Spec.Role == PorteRole.Traveller) return null;
        (PorteDayPart part, double until) = At(at);
        bool sleepingHours = info.Spec.Role == PorteRole.NightWatch
            ? part is PorteDayPart.Morning or PorteDayPart.MorningWork
            : part == PorteDayPart.Night;
        if (!sleepingHours) return null;

        Town here = town();
        if (info.Home is int home && here.BuildingOf(home)?.RoomFor(ChaosTownGood.Bed) > 0)
            return null;

        Vector3 near = Near(here, info.Home);
        return new("seeks shelter after losing home", Ends.When("their house is rebuilt", until))
        {
            InTown = new(here.Name, [new(ChaosTownGood.GuestBed, Near: near), new(ChaosTownGood.Shelter, Near: near), new(ChaosTownGood.PublicSeat, Near: near), new(ChaosTownGood.Stand)]),
        };
    }

    private Stay? SheltersFromRain(ActorId who, double at)
    {
        if (!isRaining() || !assigned.TryGetValue(who, out var info)) return null;
        (PorteDayPart part, double until) = At(at);
        // Active Gate Watch hold their post under the stone South Gate arch even in rain; sleepers stay in bed.
        bool onWatch = (info.Spec.Role == PorteRole.DayWatch && part is PorteDayPart.Morning or PorteDayPart.MorningWork or PorteDayPart.Noon or PorteDayPart.AfternoonWork)
            || (info.Spec.Role == PorteRole.NightWatch && part is PorteDayPart.Evening or PorteDayPart.Night);
        bool sleeping = (info.Spec.Role == PorteRole.NightWatch && part is PorteDayPart.Morning or PorteDayPart.MorningWork)
            || (info.Spec.Role != PorteRole.NightWatch && part == PorteDayPart.Night);
        if (onWatch || sleeping) return null;

        Town here = town();
        Vector3 near = Near(here, info.Home);
        List<Choice> wishes = [];
        if (info.Home is int home)
        {
            wishes.Add(new(ChaosTownGood.Shelter, home));
            wishes.Add(new(ChaosTownGood.HomeSeat, home));
        }
        wishes.Add(new(ChaosTownGood.Shelter, Near: near));
        wishes.Add(new(ChaosTownGood.GuestBed, Near: near));
        wishes.Add(new(ChaosTownGood.Stand));
        return new("shelters from the rain", Ends.On(until)) { InTown = new(here.Name, wishes) };
    }

    private Stay? Usual(ActorId who, double at)
    {
        if (!assigned.TryGetValue(who, out var info)) return null;
        Town here = town();
        (PorteDayPart part, double until) = At(at);
        Vector3 near = Near(here, info.Home);
        List<Choice> wishes = [];
        bool staysHomeInLeisure = (who.Value % 3) == 0;
        string does;

        // Night Watch rotates opposite the rest of the town so the South Gate is always manned.
        if (info.Spec.Role == PorteRole.NightWatch)
        {
            Vector3 marketMid = MarketCentre(here);
            switch (part)
            {
                case PorteDayPart.Evening:
                case PorteDayPart.Night:
                    wishes.Add(new(ChaosTownGood.Watch, Building.OpenAir));
                    wishes.Add(new(ChaosTownGood.Stand));
                    does = "keeps night watch at the South Gate";
                    break;
                case PorteDayPart.Morning:
                case PorteDayPart.MorningWork:
                    if (info.Home is int bed) wishes.Add(new(ChaosTownGood.Bed, bed));
                    wishes.Add(new(ChaosTownGood.GuestBed, Near: near));
                    does = "sleeps after night watch";
                    break;
                case PorteDayPart.Noon:
                    wishes.Add(new(ChaosTownGood.Stand, Building.OpenAir, Near: marketMid));
                    wishes.Add(new(ChaosTownGood.PublicSeat, Building.OpenAir, Near: marketMid));
                    wishes.Add(new(ChaosTownGood.Stand));
                    does = "browses the Silk Market at noon";
                    break;
                default:
                    wishes.Add(new(ChaosTownGood.PublicSeat, Near: marketMid));
                    if (info.Home is int home) wishes.Add(new(ChaosTownGood.HomeSeat, home));
                    wishes.Add(new(ChaosTownGood.Stand));
                    does = "rests before night watch";
                    break;
            }
            return new(does, Ends.On(until)) { InTown = new(here.Name, wishes) };
        }

        // Day Gate Watch holds the South Gate from dawn until evening relief.
        if (info.Spec.Role == PorteRole.DayWatch)
        {
            switch (part)
            {
                case PorteDayPart.Night:
                    if (info.Home is int bed) wishes.Add(new(ChaosTownGood.Bed, bed));
                    does = "sleeps";
                    break;
                case PorteDayPart.Evening:
                    wishes.Add(new(ChaosTownGood.PublicSeat, Near: near));
                    if (info.Home is int home) wishes.Add(new(ChaosTownGood.HomeSeat, home));
                    wishes.Add(new(ChaosTownGood.Stand));
                    does = "rests off gate duty";
                    break;
                default:
                    wishes.Add(new(ChaosTownGood.Watch, Building.OpenAir));
                    wishes.Add(new(ChaosTownGood.Stand));
                    does = "keeps watch at the South Gate";
                    break;
            }
            return new(does, Ends.On(until)) { InTown = new(here.Name, wishes) };
        }

        switch (part)
        {
            case PorteDayPart.Night:
                if (info.Spec.Role == PorteRole.Traveller)
                {
                    wishes.Add(new(ChaosTownGood.GuestBed, Near: near));
                    wishes.Add(new(ChaosTownGood.Shelter, Near: near));
                    wishes.Add(new(ChaosTownGood.PublicSeat, Near: near));
                    wishes.Add(new(ChaosTownGood.Stand));
                }
                else if (info.Home is int bed)
                {
                    wishes.Add(new(ChaosTownGood.Bed, bed));
                }
                does = "sleeps";
                break;

            case PorteDayPart.Morning:
                if (info.Home is int mHome) wishes.Add(new(ChaosTownGood.HomeSeat, mHome));
                wishes.Add(new(ChaosTownGood.PublicSeat, Near: near));
                wishes.Add(new(ChaosTownGood.Stand));
                does = "begins the morning";
                break;

            case PorteDayPart.MorningWork:
            case PorteDayPart.AfternoonWork:
                switch (info.Spec.Role)
                {
                    case PorteRole.Market:
                        wishes.Add(new(ChaosTownGood.Market, Building.OpenAir));
                        wishes.Add(new(ChaosTownGood.TradeWork, Near: near));
                        wishes.Add(new(ChaosTownGood.Stand));
                        does = "tends a Silk Market stall";
                        break;
                    case PorteRole.PortWork:
                        if (info.Work is int pWork) wishes.Add(new(ChaosTownGood.PortWork, pWork));
                        wishes.Add(new(ChaosTownGood.PortWork, Building.OpenAir));
                        wishes.Add(new(ChaosTownGood.PortWork, Near: near));
                        wishes.Add(new(ChaosTownGood.Stand));
                        does = "works the harbour and quay";
                        break;
                    case PorteRole.TradeWork:
                        if (info.Work is int tWork) wishes.Add(new(ChaosTownGood.TradeWork, tWork));
                        wishes.Add(new(ChaosTownGood.TradeWork, Near: near));
                        wishes.Add(new(ChaosTownGood.Market, Building.OpenAir));
                        wishes.Add(new(ChaosTownGood.Stand));
                        does = "minds the shop";
                        break;
                    case PorteRole.Traveller:
                        wishes.Add(new(ChaosTownGood.Stand, Building.OpenAir, Near: MarketCentre(here)));
                        wishes.Add(new(ChaosTownGood.PublicSeat, Near: MarketCentre(here)));
                        wishes.Add(new(ChaosTownGood.Stand));
                        does = "waits for the ferry";
                        break;
                    default:
                        wishes.Add(new(ChaosTownGood.Stand, Building.OpenAir, Near: MarketCentre(here)));
                        wishes.Add(new(ChaosTownGood.PublicSeat, Near: MarketCentre(here)));
                        wishes.Add(new(ChaosTownGood.Stand));
                        does = "walks the Silk Market";
                        break;
                }
                break;

            case PorteDayPart.Noon:
                Vector3 market = MarketCentre(here);
                // Keep most Silk Market hawkers staffing stalls through the busy midday crowd while Pip steps out for lunch.
                if (info.Spec.Role == PorteRole.Market && info.Spec.OriginName != "porte-pip")
                {
                    wishes.Add(new(ChaosTownGood.Market, Building.OpenAir, Near: market));
                    wishes.Add(new(ChaosTownGood.Stand, Building.OpenAir, Near: market));
                    wishes.Add(new(ChaosTownGood.Stand));
                    does = "hawks wares in the noon market";
                }
                else
                {
                    // Draw noon townsfolk, shoppers, and off-duty workers into the Silk Market square:
                    // alternate benches and stall-front/well-circle conversational spots so the square feels genuinely alive.
                    bool prefersStand = (who.Value % 3) != 0;
                    if (prefersStand)
                    {
                        wishes.Add(new(ChaosTownGood.Stand, Building.OpenAir, Near: market));
                        wishes.Add(new(ChaosTownGood.PublicSeat, Building.OpenAir, Near: market));
                    }
                    else
                    {
                        wishes.Add(new(ChaosTownGood.PublicSeat, Building.OpenAir, Near: market));
                        wishes.Add(new(ChaosTownGood.Stand, Building.OpenAir, Near: market));
                    }
                    wishes.Add(new(ChaosTownGood.Stand));
                    does = prefersStand ? "mingles in the Silk Market at noon" : "rests by the Silk Market at noon";
                }
                break;

            default: // Evening
                if (staysHomeInLeisure && info.Home is int eHome) wishes.Add(new(ChaosTownGood.HomeSeat, eHome));
                wishes.Add(new(ChaosTownGood.PublicSeat, Near: near));
                if (!staysHomeInLeisure && info.Home is int eHome2) wishes.Add(new(ChaosTownGood.HomeSeat, eHome2));
                wishes.Add(new(ChaosTownGood.Stand));
                does = "strolls in the evening";
                break;
        }

        return new(does, Ends.On(until)) { InTown = new(here.Name, wishes) };
    }

    private static Vector3 Near(Town here, int? home) =>
        home is int num && here.Plan?.SiteOf(num) is Site site ? site.Middle : default;

    /// <summary>Centre of Winter Porte's Silk Market square (middle block, row 1), used to draw midday crowds and strollers.</summary>
    private static Vector3 MarketCentre(Town here)
    {
        if (here.Plan is not { } plan || plan.Sites.Count == 0) return new Vector3(42f, 0f, 42f);
        Vector3 sum = Vector3.Zero;
        foreach (Site s in plan.Sites) sum += s.Middle;
        return sum / plan.Sites.Count;
    }
}
