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
| Core loop (v1) | Sail → recruit crew → fight and board ships → loot → sell. More is added as we design it. |

## Open questions

- How the 80-year span plays: do historical figures appear only in their own era
  (a moving timeline), or all at once?
- Sailing: controls, how much wind matters, sail settings, world scale.
- Recruiting: where and how crew are recruited, and what crew size affects.
- Combat and boarding: what the player controls in each.
- Loot and selling: cargo types, prices, which ports buy what.
- Later additions to the loop (factions, ports and taverns, long-term goals, aging).
- Camera mode for each activity.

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
- **Console ports:** check C# support with porting vendors before relying on consoles.
