using Godot;
using Godot.Collections;

namespace Headwind.Ocean;

/// <summary>
/// The sea. Owns the wave set and the ocean clock, feeds both to the water shader,
/// and answers "how high is the water here?" for anything that floats.
/// The visible mesh follows a target (usually the camera) so the sea never ends.
/// </summary>
public partial class OceanSurface : Node3D
{
    public const int MaxWaves = 8;
    private const float Gravity = 9.81f;

    [Export] public Array<OceanWave> Waves { get; set; } = new();

    /// <summary>The mesh is re-centred under this node every frame.</summary>
    [Export] public Node3D? FollowTarget { get; set; }

    /// <summary>The water mesh. Its material must use shaders/ocean.gdshader.</summary>
    [Export] public MeshInstance3D? Surface { get; set; }

    /// <summary>
    /// Re-centring moves in steps of this size so the vertices don't "swim".
    /// Match it to the mesh's vertex spacing.
    /// </summary>
    [Export(PropertyHint.Range, "0.5,50,0.5,suffix:m")]
    public float SnapSize { get; set; } = 5f;

    /// <summary>Seconds of ocean time. Shared by the shader and CPU queries.</summary>
    public float OceanTime { get; private set; }

    // Per wave: x, y = travel direction, z = steepness, w = wavenumber k.
    private readonly Vector4[] _packed = new Vector4[MaxWaves];
    private readonly float[] _phaseSpeed = new float[MaxWaves];
    private int _waveCount;
    private ShaderMaterial? _material;

    public override void _Ready()
    {
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        _material = Surface?.MaterialOverride as ShaderMaterial;
        PackWaves();
    }

    public override void _Process(double delta)
    {
        OceanTime += (float)delta;

        // Re-pack every frame so waves can be tweaked live in the inspector
        // (and, later, blended by weather).
        PackWaves();

        if (FollowTarget != null && Surface != null)
        {
            Vector3 target = FollowTarget.GlobalPosition;
            Surface.GlobalPosition = new Vector3(
                Mathf.Snapped(target.X, SnapSize), 0f, Mathf.Snapped(target.Z, SnapSize));
        }

        if (_material != null)
        {
            _material.SetShaderParameter("waves", _packed);
            _material.SetShaderParameter("wave_count", _waveCount);
            _material.SetShaderParameter("ocean_time", OceanTime);
        }
    }

    /// <summary>Water surface height at a world-space X/Z position.</summary>
    public float GetHeight(float x, float z)
    {
        // Gerstner waves also move water sideways, so the point that ends up above
        // (x, z) started somewhere else. A few fixed-point steps find it.
        var target = new Vector2(x, z);
        Vector2 p = target;
        for (int i = 0; i < 4; i++)
        {
            Vector3 d = Displacement(p);
            p -= (p + new Vector2(d.X, d.Z)) - target;
        }
        return Displacement(p).Y;
    }

    /// <summary>Gerstner displacement of the undisturbed surface point p.</summary>
    public Vector3 Displacement(Vector2 p)
    {
        Vector3 result = Vector3.Zero;
        for (int i = 0; i < _waveCount; i++)
        {
            Vector4 w = _packed[i];
            float k = w.W;
            float amplitude = w.Z / k;
            float f = k * (w.X * p.X + w.Y * p.Y) - k * _phaseSpeed[i] * OceanTime;
            float cos = Mathf.Cos(f);
            result.X += w.X * amplitude * cos;
            result.Y += amplitude * Mathf.Sin(f);
            result.Z += w.Y * amplitude * cos;
        }
        return result;
    }

    private void PackWaves()
    {
        _waveCount = 0;
        foreach (OceanWave? wave in Waves)
        {
            if (wave == null || _waveCount >= MaxWaves)
                continue;

            Vector3 dir = Compass.ToVector(wave.DirectionDegrees);
            float k = Mathf.Tau / Mathf.Max(wave.Wavelength, 0.1f);
            _packed[_waveCount] = new Vector4(dir.X, dir.Z, wave.Steepness, k);
            _phaseSpeed[_waveCount] = Mathf.Sqrt(Gravity / k);
            _waveCount++;
        }
        for (int i = _waveCount; i < MaxWaves; i++)
            _packed[i] = new Vector4(1f, 0f, 0f, 1f);
    }
}
