---
id: game-design
title: Chaos and Opportunity — Gameplay Feel & Design Pillars
type: design
status: active
topic: design
summary: Core gameplay feel, player fantasy, combat/magic rules, soft-X4 stakes, run endings, and explicit non-goals for Chaos and Opportunity.
related: [valley, factions, living, first-person-combat]
---

# Chaos and Opportunity — Gameplay Feel & Design Pillars

> You play one talented, marginal person in a sprawling, unruly valley where
> rival powers play an asymmetric strategic game behind your back—and the
> buildings, bridges, and streets they fight over can actually burn down.

This document defines the **player-facing gameplay feel** of **Chaos and
Opportunity** (settled with Patch on 2026-12-31). For setting and factions see
[wiki/overview.md](../wiki/overview.md) and
[wiki/factions/overview.md](../wiki/factions/overview.md); for technical
boundaries with Rusty Worlds and Rusty Engine see [AGENTS.md](../AGENTS.md).

---

## 1. The Three Pillars

Chaos and Opportunity sits at the intersection of three inspirations, taking a
deliberate twist on each:

1. **Daggerfall, amped up.** A first-person living sandbox RPG with genuine
   character growth and a *real*, active political simulation layer—the reactive
   courtly and regional web Daggerfall hinted at, actually running on the same
   clock as the streets.
2. **Mount & Blade, flipped in perspective and made physical.** Travelling
   convoys, shifting towns, rumours on the road, and a relief-map overworld—but
   with two fundamental departures:
   - **You are a talented marginal figure, never a king or general.** You do
     not raise armies, hold banners, or paint the map your own colour. You work
     the edges and tip scales at decisive moments.
   - **Destructible small-cube voxels make the world physically reactive.**
     Towns, gates, bridges, warehouses, and shops are not static capture nodes:
     they burn, breach, collapse, scar, and rebuild (or stay ruined).
3. **Civilization / Paradox run structure.** This is **not** a steady-state
   world meant to stay balanced forever. Asymmetric rival seats pursue distinct
   victory conditions over **~8–20 real-hour runs** spanning one turbulent
   season/year. The simulation can run off the rails and end the run when a
   seat wins. You play for score, your own amusement, and watching the sandbox
   react rather than working through authored story rails.

---

## 2. Core Player Loop — Freelance Fixer with Small-Scale Stakes

### Bread and butter
- **Opportunist and fixer:** Take dirty jobs from rival seats and local
  notables, tip off one faction about another's shipment, smuggle through a
  closed gate, sabotage a bridge or pump, loot the confusion of a raid, and
  play both sides for coin, gear, and leverage.
- **Solo by default, tiny mortal crew by choice:** You travel alone by default,
  with room for **1–3 optional hirelings or specialists** (a wagon driver, a
  sapper, a local guide) who can die for good—never a warband.
- **Personal power ceiling:** Real RPG progression across a run (skills,
  equipment, black-powder toys, spells, contacts, and favours) lets you grow
  into a genuinely dangerous specialist who can tip a crisis at the top—but you
  can never win a pitched battle on your own or shrug off a firing squad.

### Soft-X4 small-scale stakes (why you care when a town burns)
You can invest in small pieces of the living simulation: a safehouse, a
warehouse stash, a stake in a shop, a hired wagon on a route, or a small
workshop. These earn modest coin and take **vague standing directions**—never
hourly spreadsheets or empire management.

Their primary purpose is **world permanence and emotional stake**. When an
Iron Counties battery starts shelling Winter Porte and fire jumps from roof to
roof, you care because *your* stash, *your* hired wagon, or *your* business is
sitting in that street. Because you cannot stop the siege yourself, the
signature Chaos moment is sprinting into the burning quarter, grabbing your
best goods and people out of a collapsing voxel building, and scrambling onto
the road or the last packet boat before the neighbourhood goes up.

---

## 3. Combat, Magic, and the Price of Notoriety

### Combat feel
- **Tense, scrappy, and asymmetric.** Black-powder firearms hit hard and take
  long, interruptible reloads; sabres, bombs, powder kegs, cannons, smoke, and
  cover reward preparation, ambushes, disguises, and knowing when to break off
  and run rather than trading fair blows in the open.

### Two-tier magic and conditional neutrality
Magic exists on a sharp social gradient in this nineteenth-century fantasy:

- **Low-tier civic magic** is accepted everyday infrastructure—city fire
  brigades using simple containment charms, wards, lamps, and minor utility
  that citizens barely blink at.
- **High-tier destructive magic** is treated with deep suspicion. Even if no
  one person is a walking nuke, someone known to throw siege-grade magic is a
  *walking siege weapon*, and few powers will tolerate one wandering their
  streets unaligned.
- **The cost of being known:** Once witnesses, rumours, or newspapers establish
  you as an upper-tier destructive caster, non-pro-magic factions **refuse to
  tolerate your neutrality**. To walk freely undisguised, trade openly, or hold
  property in their towns, you must **declare and maintain loyalty** to them—or
  else work through disguises (what your coat makes you taken for), smugglers,
  or pro-magic patrons.

---

## 4. Information, Destruction, and Failure

### Diegetic street signals + corkboard relief map
You read the grand simulation from street level, never from an omniscient
Paradox ledger:
- **In the streets:** Newspapers, telegraphs, tavern gossip, shifting prices,
  empty shelves, refugees on the road, flags on the gate, and what uniform the
  watch is wearing today.
- **On the relief map:** Your personal corkboard. It shows only what you have
  seen yourself or heard reported—tagged with who saw it and how stale the
  report is—so acting on old intelligence can genuinely lead you to an empty
  road.

### Lasting physical scars that feed the sim
Physical destruction is never cosmetic:
- Burning a row of houses or blowing a wall disrupts local supply, displaces
  residents into guest beds or onto the road, spikes local prices, and creates
  openings for rival seats to exploit.
- Damaged towns only rebuild over days and weeks if real materials and labour
  exist; otherwise the scars—and ruins—stay.

### World-keeps-moving defeat
- **Everyone else dies for good.** Named officials, merchants, guards, and
  hirelings die permanently, leaving vacancies that succession rules try to
  fill—or leave empty.
- **The player suffers world-moving consequences.** Getting knocked down does
  not freeze the world or force a reload: the world clock advances while you
  are robbed, jailed, ransomed, dumped outside town, or dragged clear by a
  hireling. You wake up hours or days later to missed deals, vanished gear, or
  a quarter that burned while you were out. True run-ending death is reserved
  for optional Ironman play or total catastrophe.

---

## 5. Run Arc, Endings, Score, and Replayability

- **Target pacing:** Roughly **8–20 real hours** spanning one turbulent season
  or year in-world—simmering tensions early, open shortages/raids/sieges in the
  middle, and a decisive climax late.
- **What ends a run:** A rival seat achieves its asymmetric victory condition
  (for example, the Iron Counties locking the valley onto a single timetable,
  the Court of Hours completing its Great Working, or Winter Porte sealing the
  strait). No hidden brakes keep the contest artificially tied.
- **End-of-run payoff:** A **Chronicle and Score** showing how your meddling
  bent valley history—who won, who died, what burned, what you owned when the
  dust settled, and the wealth, infamy, or notoriety you earned.
- **Meta progression:** Light **horizontal starting-background unlocks** (new
  starting roles, contacts, or toolkits such as a disgraced customs clerk,
  runaway sapper, or apprentice hedge-mage) to invite fresh runs—never raw stat
  power-creep.

---

## 6. Explicit Non-Goals (Do Not Build)

To keep every system pulling toward the same feel, **do not** add:

- **Army command, faction rulership, or map-painting.** You never command
  regiments, rule a seat, or take towns in your own name.
- **Survival micro-meters or spreadsheet empire management.** No hunger/thirst/
  sleep chore bars, and no X4-style hourly factory/route micromanagement;
  investments take simple, vague directions.
- **Authored main-questline rails.** Opportunities emerge from rival seats,
  towns, shortages, and crises rather than a scripted golden path.
- **Bullet-sponge scaling or loot treadmills.** Muskets, sabres, powder, and
  spells stay grounded and lethal rather than escalating into `+17%` stat tiers.
- **Artificial rubber-banding.** If a faction collapses or burns down Winter
  Porte on day 12, let it happen and let the valley deal with the fallout.
