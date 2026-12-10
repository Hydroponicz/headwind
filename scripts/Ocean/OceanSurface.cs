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
    private readonly float[] _phaseSpeed = new float[MaxWaves];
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
