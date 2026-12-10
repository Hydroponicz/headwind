namespace Headwind;

/// <summary>Collision layer bits. Names match Project Settings > Layer Names > 3D Physics.</summary>
public static class PhysicsLayers
{
    public const uint World = 1 << 0; // land, rocks, docks
    public const uint Ships = 1 << 1; // every ship's hull
    public const uint Characters = 1 << 2; // people on deck (boarding)
    public const uint Decks = 1 << 3; // walkable deck surfaces
}
