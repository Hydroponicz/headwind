using Godot;

namespace Headwind.Ocean;

/// <summary>
/// One Gerstner wave. The ocean sums several of these. The same numbers drive the
/// water shader on the GPU and the height queries ships make on the CPU, so a ship
/// always sits on the water you see.
/// </summary>
[GlobalClass]
public partial class OceanWave : Resource
{
    /// <summary>Compass direction the wave travels toward (0 = north, 90 = east).</summary>
    [Export(PropertyHint.Range, "0,360,1,degrees")]
    public float DirectionDegrees { get; set; }

    /// <summary>Distance between crests, in metres.</summary>
    [Export(PropertyHint.Range, "1,500,0.5,suffix:m")]
    public float Wavelength { get; set; } = 60f;

    /// <summary>
    /// How sharp the crests are (0 = flat, 1 = breaking). Keep the total across all
    /// waves under 1, or the surface folds over itself.
    /// </summary>
    [Export(PropertyHint.Range, "0,1,0.01")]
    public float Steepness { get; set; } = 0.15f;
}
