using Godot;

namespace Headwind.World;

/// <summary>
/// The single source of truth for wind. Direction and strength drift slowly around
/// a base value. Weather can drive the base values later.
/// </summary>
public partial class WindSystem : Node
{
    /// <summary>Compass direction the wind blows FROM (sailor convention).</summary>
    [Export(PropertyHint.Range, "0,360,1,degrees")]
    public float BaseFromDegrees { get; set; } = 60f;

    /// <summary>1 = normal sailing wind. Below 1 is lighter, above 1 is stronger.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")]
    public float BaseStrength { get; set; } = 1f;

    /// <summary>How far the direction wanders either side of the base.</summary>
    [Export(PropertyHint.Range, "0,90,1,degrees")]
    public float DirectionVariation { get; set; } = 20f;

    /// <summary>How far the strength wanders either side of the base.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")]
    public float StrengthVariation { get; set; } = 0.15f;

    /// <summary>How quickly the wind wanders. Lower is slower.</summary>
    [Export(PropertyHint.Range, "0.001,0.2,0.001")]
    public float VariationSpeed { get; set; } = 0.01f;

    /// <summary>Compass direction the wind currently blows FROM.</summary>
    public float FromDegrees { get; private set; }

    public float Strength { get; private set; }

    /// <summary>Unit vector the wind blows TOWARD, on the XZ plane.</summary>
    public Vector3 BlowDirection { get; private set; } = Vector3.Forward;

    private readonly FastNoiseLite _noise = new() { NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Seed = 1717 };
    private float _time;

    public override void _Ready() => Refresh();

    public override void _PhysicsProcess(double delta)
    {
        _time += (float)delta;
        Refresh();
    }

    private void Refresh()
    {
        _noise.Frequency = VariationSpeed;
        // Simplex output mostly stays within about ±0.6; scale so the variation is reachable.
        float dirNoise = Mathf.Clamp(_noise.GetNoise1D(_time) * 1.6f, -1f, 1f);
        float strengthNoise = Mathf.Clamp(_noise.GetNoise1D(_time + 5000f) * 1.6f, -1f, 1f);

        FromDegrees = Mathf.PosMod(BaseFromDegrees + dirNoise * DirectionVariation, 360f);
        Strength = Mathf.Max(0f, BaseStrength + strengthNoise * StrengthVariation);
        BlowDirection = -Compass.ToVector(FromDegrees);
    }
}
