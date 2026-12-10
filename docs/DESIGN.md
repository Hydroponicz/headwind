# Headwind — Design Document

A living record of design decisions. Only things the designer has decided go under
**Decisions**. Everything else is an open question or a suggestion until decided.

## Vision

An original, single-player 3D pirate career game set in the Caribbean, built around the
genre's open-world loop: sailing, encounters, ports, faction standing and a lifelong
career.

## Decisions

| Area | Decision |
|---|---|
| Engine | Godot 4.7.2, C# (.NET) |
| Setting | Golden Age of Piracy, the Caribbean, roughly 1650–1730 |
| Historical figures | Real historical pirates and governors appear |
| Sailing feel | Fun and arcade-like (not a simulation) |
| Visual target | High level of detail, stylised-realistic art style |
| Team | Solo developer |
| Art pipeline | Assets generated with Meshy.ai |
| Camera | Changes depending on what the player is doing |
| Platforms | PC (Steam) and Steam Deck first; consoles after the PC release |
| Players | Single-player only |
| Sailing controls | Steer the ship directly (keyboard or controller) |
| Wind | Arcade-style: matters, but never punishing. Sailing into the wind is slower, never stopped. |
| Speed | Controlled by setting sails |
| World | One continuous open world: sail right up to islands and ports |
| World scale | Impressive but not boring. Islands at about 1:100 of real size (Jamaica about 2.3 km long); open water compressed further where crossings would drag. Mountains exaggerated in height. |
| Travel time targets | Neighbouring major ports about 7 min at normal speed (about 2 min sped up); whole map about 50 min (about 13 min sped up) |
| Time acceleration | Hold to speed up time at sea (×4). Refused near land, ports and other ships. |
| Weather and time of day | Planned. Not in the first prototype. |
| Battle space | Seamless: fights happen where you are in the open world, with the same ship, controls and sea |
| Aiming | Broadsides: one fire button per side. Elevation is automatic for range; the player lines the ship up. |
| Damage model | Hull (sinks the ship), sails (slows it), crew (slows reloading, weakens boarding) |
| Ammunition | Round shot (hull), chain shot (sails), grapeshot (crew) |
| Boarding: start | Get within about 40 m, roughly match speed, press Board. Crew throw grapples and haul the target alongside, then board. |
| Boarding: fight | Hack-and-slash melee: the player's captain and crew against the enemy crew, with a duel against the enemy captain during the battle |
| Surrender | Ships can strike their colours |
| Core loop (v1) | Sail → recruit crew → fight and board ships → loot → sell. More is added as we design it. |

## Open questions

- How the 80-year span plays: do historical figures appear only in their own era
  (a moving timeline), or all at once?
- Sailing: how many sail settings (prototype uses furled / half / full), and the tuning.
- Encounter density: target of something to see or decide every 60–90 seconds at sea.
- Recruiting: where and how crew are recruited, and what crew size affects.
- Boarding: what a captured ship gives (cargo, the ship itself, crew who join), and what
  happens after losing a boarding fight.
- Ammunition supply: unlimited (prototype) or bought and carried as cargo?
- Enemy behaviour: when ships flee, surrender (prototype rule below), or fight to the end.
- Loot and selling: cargo types, prices, which ports buy what.
- Later additions to the loop (factions, ports and taverns, long-term goals, aging).
- Camera mode for each activity.

## Prototype status

**Sailing sandbox** (`scenes/sandbox/SailingSandbox.tscn`), grey-box:
- Gerstner-wave ocean. One wave definition drives both the shader and CPU height
  queries, so the hull rides the visible water. Waves are generated from a sea state
  (14 waves, 7–150 m, spread around the wind, random phases, slowly travelling wave
  sets) so the pattern doesn't visibly repeat. Weather can drive the sea state later.
- Wind system with a slowly drifting direction and strength.
- Arcade ship: direct steering, stepped sails, speed by angle to the wind via an
  editable curve (wind behind 85 %, best on a broad reach 100 %, beam reach 95 %,
  close-hauled 70 %, straight into the wind 45 %).
- Ship collision with land. The visual hull bobs, pitches, rolls and heels in turns.
- Third-person sailing camera: orbit, zoom, auto-recentre behind the ship.
- Placeholder HUD: wind compass, speed, sails, heading, point of sail, time speed.
- Ocean mesh reaches the horizon (8 km), dense under the camera and coarser further out.
  Water shading: ripple detail, light through wave tops, broken-up foam.
- Time acceleration (hold) with slow zones around islands.
- Grey-box Jamaica at 1:100 from the real coastline, with peaks up to 280 m
  (Blue Mountains in the east), collision, and a slow zone. Labels mark Port Royal,
  Montego Bay and the Blue Mountains.

**Ship combat** (same sandbox; two enemy sloops spawn to the south-east):
- Broadsides fire all guns down the hull in a quick ripple, then reload (6 s with full
  crew, up to 2.5x slower as crew is lost).
- Each side's firing arc is ±22°, and the guns can swing across all of it, so an enemy
  inside the arc can always be hit. Aim is automatic: it ranges and leads a moving
  target. Shot carries the firing ship's own motion. With no target in the arc, shot
  falls at 60 % of range.
- Ammo per ball: round shot 8 hull, 320 m; chain shot 11 sails, 224 m;
  grapeshot 3.5 crew, 144 m.
- Player sloop: 100 hull, 100 sails, 60 crew, 5 guns a side. Sandbox merchants: one at
  a time, 90 hull, 30 crew, 3 guns a side, less accurate. A sinking ship settles, rolls
  over and is removed; a replacement respawns. The player is refloated at the start.
- Balance check (bot player, perfect reactions): beats one merchant 4/4 with 65–86 %
  hull left; beats two merchants 2/4. Equal sloops: 1-on-1 is about even; 1-on-2 is lost.
- Red "taking fire" flash on the HUD when the player's hull is hit.
- Firing arcs drawn on the water near enemies: they fill as guns reload and turn gold
  when an enemy is in the arc. Floating status above enemy ships.
- Prototype enemy AI closes in, holds a broadside duel at about 170–200 m, and fires
  when the player is in its arc.
- Enemies within 600 m stop time acceleration. The camera pulls back while enemies are
  within 500 m.

**Boarding** (same sandbox):
- Within 40 m of an enemy and within 4 m/s of her speed, the HUD offers "[F] Board!"
  (otherwise "Match her speed to board"). Grapples fly and she is hauled alongside over
  3 s, 9 m centre to centre. Both ships stop and sit level while lashed together.
- A ship that has struck her colours is taken without a fight. Otherwise the camera moves
  in behind the player's captain and both crews fight across the two decks (planks
  across the gap, invisible rails so nobody falls in).
- Each fighter on deck stands for 5 sailors; at most 10 per side on deck, the fallen
  replaced from below every 1.5 s until that side's crew runs out. The player's 60 crew
  gives 12 fighters; a 30-crew merchant gives 6. Losses come off both ships' crew.
- Melee: light attack 14 damage (a 3-hit combo ends with a 22-damage blow), heavy 34
  damage with a slow, glowing wind-up that breaks a block. Block (front only) takes
  10 % of a light hit. Dodge is a quick dash that avoids hits. Light hits stagger crew,
  not captains. Soft lock-on turns your swings toward the nearest enemy in front.
- Health: player captain 220, enemy captain 160, crew 60.
- The enemy captain goes for the player's captain (the duel). Your crew fight their crew
  and leave their captain to you; once his crew are beaten they stand round the duel.
  At most 2 enemies attack the player at once.
- Drop their captain: she strikes and is captured (the prize drifts for 15 s and a new
  merchant appears). Lose your captain: you're thrown back, the ships separate, and
  you can try again.
- Surrender: every 2 s a beaten enemy (hull under 35 %, crew down to 40 % or less, or
  sails under 25 %) facing a player at least 1.2x as strong has a 35 % chance to strike
  her colours. A struck ship stops, takes in sail and flies a white flag.
- Simulated fights (AI playing the player's captain, vs a merchant): 3 of 4 won, 14–24 s
  each, costing 0–20 crew.

Every number above is a starting value for tuning, not a design decision.

## Constraints and risks

- **Originality:** same genre and type of loop, but no names, characters, art, UI or
  signature minigames copied from existing games. Keep "Pirates!" out of the title and
  store text.
- **Historical figures:** base them on the historical record and public-domain
  sources (e.g. the 1724 *A General History of the Pyrates* and its engravings), not on
  modern films, shows or games.
- **Art style test:** prove that Meshy output holds together in the stylised-realistic
  style in a Godot test scene before producing assets at volume.
- **Steam AI disclosure:** Steam requires a disclosure for AI-generated content.
- **Steam Deck performance:** high detail has to scale down (LODs, quality presets).
- **World size vs float precision:** past roughly 5–10 km from the world origin,
  single-precision positions start to jitter. A continuous Caribbean needs a floating
  origin (shift the world back to the player) and streaming of distant islands.
- **Console ports:** check C# support with porting vendors before relying on consoles.
