# Headwind

A single-player 3D pirate career game set in the Caribbean, 1650–1730.
Built with Godot 4.7.2 (.NET / C#). Design decisions live in [docs/DESIGN.md](docs/DESIGN.md).

## Running

1. Install the .NET 8 SDK (or newer) and Godot 4.7.2 **.NET edition**.
2. Open `project.godot` in Godot and press **Build**, then **Run** (F5).
   The main scene is the sailing sandbox: `scenes/sandbox/SailingSandbox.tscn`.

## Sandbox controls

| Action | Keyboard / mouse | Controller |
|---|---|---|
| Steer | A / D or ← / → | Left stick |
| Raise sail | W or ↑ | RB or D-pad up |
| Lower sail | S or ↓ | LB or D-pad down |
| Speed up time (hold, open sea only) | Space | Y |
| Fire port broadside | Q | Left trigger |
| Fire starboard broadside | E | Right trigger |
| Next / previous ammo | R | D-pad right / left |
| Orbit camera | Hold right mouse and drag | Right stick |
| Zoom | Mouse wheel | — |

**Boarding** (close to within 40 m of an enemy at about her speed):

| Action | Keyboard / mouse | Controller |
|---|---|---|
| Board | F | A |
| Move (relative to camera) | W A S D | Left stick |
| Light attack (press again for a 3-hit combo) | Left mouse | X |
| Heavy attack (slow, breaks a guard) | Right mouse | Y |
| Block (hold) | Shift | LB |
| Dodge | Space | B |
| Camera | Mouse | Right stick |
| Free / capture the mouse | Esc | — |

## Tuning sailing

Select a node in the sandbox scene and change values in the Inspector while the game runs:

- **PlayerShip** (`ShipController`): top speed, sail settings, acceleration, turn
  rates, and the **Wind Speed Curve** (speed by angle to the wind; left = wind
  behind, right = sailing into it).
- **Wind** (`WindSystem`): base direction and strength, and how much they drift.
- **Ocean** (`OceanSurface`), *Sea State* group: number of waves, longest and
  shortest wavelength, direction spread, overall roughness, how strongly waves come in
  sets, and a seed for a different random sea. Waves travel downwind from the Wind
  node's base direction. The water material (`shaders/ocean_material.tres`) has
  colour, ripple, gust-patch and foam settings.
- **PlayerShip/Combat** and the enemy **Sloop** scene (`ShipCombat`): hull, sails,
  crew, how much crew loss slows reloading, how much sail damage slows the ship,
  sinking time.
- **PlayerShip/Cannons** (`ShipCannons`): guns per side, range, firing arc, scatter,
  reload time, muzzle speed.
- **data/ammo/*.tres** (`AmmoType`): damage to hull, sails and crew per ball, range.
- **CombatTestSpawner**: how many enemies at once, their guns, crew, hull and accuracy,
  how far away they spawn, respawn delay.
- **TimeAcceleration**: speed-up multiplier and ramp time.
- **Islands/Jamaica** (`GreyboxIsland`): coastline outline, peak height, ridge
  profile, slow-zone margin. It regenerates when the scene loads.
- **SailingCamera**: distance, pitch, sensitivity, follow speed and auto-recentre.
- **PlayerShip/Boarding** (`BoardingController`): boarding range, speed matching,
  grapple time, sailors per fighter on deck, fighters on deck at once, reinforcement
  delay, captain and crew health. Attack damage, reach and timing are static values at
  the top of `scripts/Boarding/Fighter.cs`; AI reaction chances are in `FighterAI.cs`.
- **BoardingCamera**: distance, height, pitch, sensitivity, blend time from the sailing camera.

## Layout

```
scripts/   C# code, by system (Ocean, World, Ships, Combat, Boarding, Cameras, UI)
data/      Game data resources (ammo types)
scenes/    Scenes (ships/, sandbox/)
shaders/   Shaders
assets/    Art, audio, UI (Meshy output goes in assets/models)
docs/      Design document
```
