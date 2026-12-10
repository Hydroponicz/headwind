using Godot;

namespace Headwind.Combat;

/// <summary>
/// One kind of cannon shot. Damage is per ball that hits. Edit the .tres files in
/// data/ammo to tune, or add new kinds.
/// </summary>
[GlobalClass]
public partial class AmmoType : Resource
{
    [Export] public string DisplayName { get; set; } = "Round shot";

    [Export(PropertyHint.Range, "0,100,0.5")] public float HullDamage { get; set; } = 6f;
    [Export(PropertyHint.Range, "0,100,0.5")] public float SailDamage { get; set; } = 1f;
    /// <summary>Crew killed per hit (fractions add up over hits).</summary>
    [Export(PropertyHint.Range, "0,20,0.1")] public float CrewDamage { get; set; } = 0.5f;

    /// <summary>Fraction of the ship's maximum gun range this shot reaches.</summary>
    [Export(PropertyHint.Range, "0.1,1.5,0.05")] public float RangeMultiplier { get; set; } = 1f;

    /// <summary>Random damage variation either side, as a fraction (0.3 = ±30 %).</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float DamageVariation { get; set; } = 0.3f;

    [Export] public Color BallColor { get; set; } = new(0.08f, 0.08f, 0.08f);

    [Export(PropertyHint.Range, "0.05,2,0.05,suffix:m")] public float BallRadius { get; set; } = 0.35f;
}
