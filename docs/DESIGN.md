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
| Setting | Golden Age of Piracy, the Caribbean |
| Sailing feel | Fun and arcade-like (not a simulation) |
| Visual target | High level of detail |
| Team | Solo developer |
| Art pipeline | Assets generated with Meshy.ai |
| Camera | Changes depending on what the player is doing |
| Platforms | PC (Steam) and Steam Deck first; consoles after the PC release |
| Players | Single-player only |

## Open questions

- Exact year range (for example 1650–1730, or a narrower span such as 1715–1725).
  This decides which nations, ports and ship types are present.
- Real historical pirates and governors: include them, or use fictional characters only?
- Which loop activities are in, and in what form: sailing, ship combat, boarding,
  duels, trading, ports and taverns, factions, long-term goals, aging and retirement.
- Camera mode for each activity.
- Art style within "high detail": realistic, painterly or stylised-realistic?

## Constraints and risks

- **Originality:** same genre and type of loop, but no names, characters, art, UI or
  signature minigames copied from existing games. Keep "Pirates!" out of the title and
  store text.
- **Steam AI disclosure:** Steam requires a disclosure for AI-generated content.
- **Steam Deck performance:** high detail has to scale down (LODs, quality presets).
- **Console ports:** check C# support with porting vendors before relying on consoles.
