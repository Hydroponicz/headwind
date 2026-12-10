using Godot;
using Godot.Collections;
using Headwind.World;

namespace Headwind.Ocean;

/// <summary>
/// The sea. Owns the wave set and the ocean clock, feeds both to the water shader,
/// and answers "how high is the water here?" for anything that floats.
/// The visible mesh follows a target (usually the camera) so the sea never ends.
///
/// Waves are normally generated from a few "sea state" settings and the wind, so the
/// sea never repeats visibly: many waves, lengths that never line up, random phases,
/// directions spread around the wind, and slow wave groups (sets) that make some
/// stretches of water bigger than others.
/// </summary>
public partial class OceanSurface : Node3D
{
    public const int MaxWaves = 16;
    private const float Gravity = 9.81f;

    /// <summary>Waves travel downwind from this wind's base direction.</summary>
    [Export] public WindSystem? Wind { get; set; }

    /// <summary>The mesh is re-centred under this node every frame.</summary>
    [Export] public Node3D? FollowTarget { get; set; }

    /// <summary>The water mesh. Its material must use shaders/ocean.gdshader.</summary>
    [Export] public MeshInstance3D? Surface { get; set; }

    [ExportGroup("Sea State")]
    /// <summary>Generate waves from the settings below. Off: use the hand-made Waves list.</summary>
    [Export] public bool GenerateWaves { get; set; } = true;

    [Export(PropertyHint.Range, "1,16,1")]
    public int WaveCount { get; set; } = 14;

    [Export(PropertyHint.Range, "10,600,1,suffix:m")]
    public float LongestWavelength { get; set; } = 150f;

    [Export(PropertyHint.Range, "2,100,0.5,suffix:m")]
    public float ShortestWavelength { get; set; } = 7f;

    /// <summary>How far (either side) wave directions stray from downwind. Short waves stray most.</summary>
    [Export(PropertyHint.Range, "0,90,1,degrees")]
    public float DirectionSpread { get; set; } = 60f;

    /// <summary>
    /// Overall roughness: the steepness shared out across all waves.
    /// Above about 0.8 crests can fold over and look broken.
    /// </summary>
    [Export(PropertyHint.Range, "0,1,0.01")]
    public float TotalSteepness { get; set; } = 0.68f;

    /// <summary>How much wave sets swell and fade across the sea (0 = uniform sea).</summary>
    [Export(PropertyHint.Range, "0,0.6,0.01")]
    public float GroupStrength { get; set; } = 0.22f;

    /// <summary>Change for a different, equally random sea.</summary>
    [Export] public int WaveSeed { get; set; } = 1;

    /// <summary>Used when there is no Wind: compass direction the waves travel toward.</summary>
    [Export(PropertyHint.Range, "0,360,1,degrees")]
    public float FallbackDirectionDegrees { get; set; } = 240f;

    /// <summary>Hand-made waves, used only when GenerateWaves is off.</summary>
    [Export] public Array<OceanWave> Waves { get; set; } = new();

    [ExportGroup("Generated Mesh")]
    /// <summary>
    /// Build a grid that is dense near the centre and stretches out to the horizon,
    /// replacing the Surface's editor-preview mesh at runtime.
    /// </summary>
    [Export] public bool GenerateMesh { get; set; } = true;

    /// <summary>Distance from the centre to the mesh edge. Fog should hide the edge.</summary>
    [Export(PropertyHint.Range, "500,30000,100,suffix:m")]
    public float MeshRadius { get; set; } = 8000f;

    /// <summary>Vertex spacing at the centre of the mesh, under the camera.</summary>
    [Export(PropertyHint.Range, "1,20,0.5,suffix:m")]
    public float CentreSpacing { get; set; } = 4f;

    /// <summary>Vertices along each side. Cost grows with the square of this.</summary>
    [Export(PropertyHint.Range, "64,1024,2")]
    public int Resolution { get; set; } = 512;

    [ExportGroup("")]

    /// <summary>Seconds of ocean time. Shared by the shader and CPU queries.</summary>
    public float OceanTime { get; private set; }

    // Per wave: x, y = travel direction, z = steepness, w = wavenumber k.
    private readonly Vector4[] _packed = new Vector4[MaxWaves];
    // Per wave: x = phase offset, y = angular frequency. z, w unused.
    private readonly Vector4[] _extra = new Vector4[MaxWaves];
    // Wave-group envelopes: x, y = direction, z = wavenumber, w = angular speed.
    private Vector4 _groupA;
    private Vector4 _groupB;
    private int _waveCount;
    private ShaderMaterial? _material;

    public override void _Ready()
    {
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        _material = Surface?.MaterialOverride as ShaderMaterial;
        if (GenerateMesh && Surface != null)
            Surface.Mesh = BuildStretchedGrid();
        PackWaves();
    }

    public override void _Process(double delta)
    {
        // Real time, so waves look the same when time is sped up at sea.
        OceanTime += World.TimeAcceleration.Unscaled(delta);

        // Re-pack every frame so waves can be tweaked live in the inspector
        // (and, later, blended by weather).
        PackWaves();

        if (FollowTarget != null && Surface != null)
        {
            Vector3 target = FollowTarget.GlobalPosition;
            // Move in whole centre-cells so vertices don't "swim" across the waves.
            Surface.GlobalPosition = new Vector3(
                Mathf.Snapped(target.X, CentreSpacing), 0f, Mathf.Snapped(target.Z, CentreSpacing));
        }

        if (_material != null)
        {
            _material.SetShaderParameter("waves", _packed);
            _material.SetShaderParameter("wave_extra", _extra);
            _material.SetShaderParameter("wave_count", _waveCount);
            _material.SetShaderParameter("group_a", _groupA);
            _material.SetShaderParameter("group_b", _groupB);
            _material.SetShaderParameter("group_strength", GroupStrength);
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
        float envelope = GroupEnvelope(p);
        Vector3 result = Vector3.Zero;
        for (int i = 0; i < _waveCount; i++)
        {
            Vector4 w = _packed[i];
            float k = w.W;
            float amplitude = w.Z * envelope / k;
            float f = k * (w.X * p.X + w.Y * p.Y) - _extra[i].Y * OceanTime + _extra[i].X;
            float cos = Mathf.Cos(f);
            result.X += w.X * amplitude * cos;
            result.Y += amplitude * Mathf.Sin(f);
            result.Z += w.Y * amplitude * cos;
        }
        return result;
    }

    /// <summary>
    /// Slowly travelling bands where all waves are a little bigger or smaller, like the
    /// sets real swell arrives in. Must match group_envelope() in the shader.
    /// </summary>
    private float GroupEnvelope(Vector2 p)
    {
        return 1f + GroupStrength * 0.5f * (Band(_groupA, p, 0f) + Band(_groupB, p, 1.7f));
    }

    // A travelling band that meanders sideways, so sets don't form straight lines.
    private float Band(Vector4 g, Vector2 p, float offset)
    {
        float along = (g.X * p.X + g.Y * p.Y) * g.Z;
        float across = (-g.Y * p.X + g.X * p.Y) * g.Z;
        return Mathf.Sin(along + 1.3f * Mathf.Sin(across * 0.41f + 0.7f) - g.W * OceanTime + offset);
    }

    /// <summary>
    /// A square grid whose spacing grows toward the edge: position = R * (a*u + (1-a)*u^4)
    /// for u in [-1, 1], where a is chosen so the spacing at the centre is CentreSpacing.
    /// No T-junctions, so no cracks.
    /// </summary>
    private ArrayMesh BuildStretchedGrid()
    {
        int n = Mathf.Max(Resolution, 4) & ~1;
        int half = n / 2;
        float a = Mathf.Clamp(CentreSpacing * half / MeshRadius, 0.001f, 1f);

        var coords = new float[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float u = (i - half) / (float)half;
            float au = Mathf.Abs(u);
            coords[i] = Mathf.Sign(u) * MeshRadius * (a * au + (1f - a) * au * au * au * au);
        }

        var vertices = new Vector3[(n + 1) * (n + 1)];
        var normals = new Vector3[vertices.Length];
        for (int z = 0; z <= n; z++)
        for (int x = 0; x <= n; x++)
        {
            vertices[z * (n + 1) + x] = new Vector3(coords[x], 0f, coords[z]);
            normals[z * (n + 1) + x] = Vector3.Up;
        }

        var indices = new int[n * n * 6];
        int k = 0;
        for (int z = 0; z < n; z++)
        for (int x = 0; x < n; x++)
        {
            int i0 = z * (n + 1) + x;
            int i1 = i0 + 1;
            int i2 = i0 + n + 1;
            int i3 = i2 + 1;
            indices[k++] = i0; indices[k++] = i1; indices[k++] = i2;
            indices[k++] = i1; indices[k++] = i3; indices[k++] = i2;
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Index] = indices;

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        // Waves move vertices; give culling room so the sea never pops out of view.
        mesh.CustomAabb = new Aabb(new Vector3(-MeshRadius, -20f, -MeshRadius), new Vector3(MeshRadius * 2f, 40f, MeshRadius * 2f));
        return mesh;
    }

    private void PackWaves()
    {
        _waveCount = 0;
        float travelDegrees = Wind != null ? Wind.BaseFromDegrees + 180f : FallbackDirectionDegrees;

        if (GenerateWaves)
            GenerateWaveSet(travelDegrees);
        else
        {
            var rng = new System.Random(WaveSeed);
            foreach (OceanWave? wave in Waves)
            {
                if (wave == null || _waveCount >= MaxWaves)
                    continue;
                AddWave(wave.DirectionDegrees, wave.Wavelength, wave.Steepness, Range(rng, 0f, Mathf.Tau));
            }
        }

        for (int i = _waveCount; i < MaxWaves; i++)
        {
            _packed[i] = new Vector4(1f, 0f, 0f, 1f);
            _extra[i] = Vector4.Zero;
        }

        // Wave groups move at roughly the group speed of the longest waves (half their phase speed).
        float longest = GenerateWaves ? LongestWavelength : 100f;
        float groupSpeed = 0.5f * Mathf.Sqrt(Gravity * longest / Mathf.Tau);
        _groupA = GroupBand(travelDegrees + 25f, 430f, groupSpeed);
        _groupB = GroupBand(travelDegrees - 40f, 710f, groupSpeed * 0.8f);
    }

    /// <summary>
    /// Deterministic for a given seed, so it can rerun every frame while tuning without
    /// the sea jumping.
    /// </summary>
    private void GenerateWaveSet(float travelDegrees)
    {
        var rng = new System.Random(WaveSeed);
        int n = Mathf.Clamp(WaveCount, 1, MaxWaves);

        // Longer waves get a bigger share of the steepness, so they carry the height
        // and the short ones add chop.
        float totalWeight = 0f;
        for (int i = 0; i < n; i++)
            totalWeight += Weight(i, n);

        float shortest = Mathf.Min(ShortestWavelength, LongestWavelength);
        for (int i = 0; i < n; i++)
        {
            float t = n == 1 ? 0f : i / (n - 1f);
            // Geometric spacing plus jitter: no two lengths share a simple ratio, so the
            // pattern never lines up and repeats.
            float wavelength = LongestWavelength * Mathf.Pow(shortest / LongestWavelength, t) * Range(rng, 0.88f, 1.12f);
            float spread = DirectionSpread * Mathf.Lerp(0.35f, 1f, t);
            float direction = travelDegrees + Range(rng, -spread, spread);
            float steepness = TotalSteepness * Weight(i, n) / totalWeight;
            AddWave(direction, wavelength, steepness, Range(rng, 0f, Mathf.Tau));
        }
    }

    private static float Range(System.Random rng, float min, float max) => min + (max - min) * rng.NextSingle();

    private static float Weight(int i, int n) => Mathf.Lerp(1.5f, 0.6f, n == 1 ? 0f : i / (n - 1f));

    private void AddWave(float directionDegrees, float wavelength, float steepness, float phase)
    {
        Vector3 dir = Compass.ToVector(directionDegrees);
        float k = Mathf.Tau / Mathf.Max(wavelength, 0.1f);
        _packed[_waveCount] = new Vector4(dir.X, dir.Z, steepness, k);
        _extra[_waveCount] = new Vector4(phase, Mathf.Sqrt(Gravity * k), 0f, 0f);
        _waveCount++;
    }

    private static Vector4 GroupBand(float directionDegrees, float length, float speed)
    {
        Vector3 dir = Compass.ToVector(directionDegrees);
        float k = Mathf.Tau / length;
        return new Vector4(dir.X, dir.Z, k, k * speed);
    }
}
