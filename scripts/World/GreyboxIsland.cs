using System;
using Godot;

namespace Headwind.World;

/// <summary>
/// Grey-box island built from a coastline outline: terrain mesh, collision and a
/// time-acceleration slow zone around it. For judging scale and sailing past land,
/// not for final art. Runs in the editor too, so the island shows up there.
/// </summary>
[Tool]
public partial class GreyboxIsland : StaticBody3D
{
    /// <summary>Coastline in local metres (X = east, Y = south), in order around the island.</summary>
    [Export] public Vector2[] Outline { get; set; } = Array.Empty<Vector2>();

    /// <summary>Peak height in metres. The Ridge curve scales this along the island.</summary>
    [Export(PropertyHint.Range, "5,1000,1,suffix:m")]
    public float MaxHeight { get; set; } = 250f;

    /// <summary>Height profile from the west end (0) to the east end (1) of the island.</summary>
    [Export] public Curve? Ridge { get; set; }

    /// <summary>Distance inland over which the land climbs from beach to full height.</summary>
    [Export(PropertyHint.Range, "10,1000,1,suffix:m")]
    public float CoastRise { get; set; } = 260f;

    [Export(PropertyHint.Range, "2,40,1,suffix:m")]
    public float CellSize { get; set; } = 8f;

    /// <summary>How far past the coast the slow zone reaches.</summary>
    [Export(PropertyHint.Range, "0,2000,10,suffix:m")]
    public float SlowZoneMargin { get; set; } = 300f;

    [Export] public int NoiseSeed { get; set; } = 7;

    private const float SeaMargin = 160f;
    private const float BeachHeight = 2.5f;

    public override void _Ready() => Build();

    private void Build()
    {
        foreach (Node child in GetChildren())
        {
            if (child.HasMeta("generated"))
                child.QueueFree();
        }
        if (Outline.Length < 3)
            return;

        Rect2 bounds = BoundsOf(Outline).Grow(SeaMargin);
        var noise = new FastNoiseLite
        {
            Seed = NoiseSeed,
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            Frequency = 0.006f,
            FractalType = FastNoiseLite.FractalTypeEnum.Fbm,
            FractalOctaves = 4,
        };

        int nx = Mathf.CeilToInt(bounds.Size.X / CellSize) + 1;
        int nz = Mathf.CeilToInt(bounds.Size.Y / CellSize) + 1;
        var heights = new float[nx, nz];
        var colors = new Color[nx, nz];

        for (int iz = 0; iz < nz; iz++)
        for (int ix = 0; ix < nx; ix++)
        {
            var p = new Vector2(bounds.Position.X + ix * CellSize, bounds.Position.Y + iz * CellSize);
            float d = SignedDistance(p);
            float n = noise.GetNoise2D(p.X, p.Y); // about -1..1
            float h;
            if (d <= 0f)
            {
                h = Mathf.Max(-25f, d * 0.2f) - 0.5f;
            }
            else
            {
                float along = (p.X - bounds.Position.X - SeaMargin) / (bounds.Size.X - 2f * SeaMargin);
                float profile = MaxHeight * (Ridge?.Sample(Mathf.Clamp(along, 0f, 1f)) ?? 1f);
                float inland = Mathf.SmoothStep(12f, CoastRise, d);
                h = BeachHeight * Mathf.SmoothStep(0f, 18f, d)
                    + profile * inland * (0.75f + 0.45f * n);
            }
            heights[ix, iz] = h;
            colors[ix, iz] = ColorFor(h, d);
        }

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        void AddVertex(int ix, int iz)
        {
            st.SetColor(colors[ix, iz]);
            st.AddVertex(new Vector3(
                bounds.Position.X + ix * CellSize, heights[ix, iz], bounds.Position.Y + iz * CellSize));
        }

        for (int iz = 0; iz < nz - 1; iz++)
        for (int ix = 0; ix < nx - 1; ix++)
        {
            // Two triangles per cell, clockwise seen from above (Godot front faces).
            AddVertex(ix, iz);
            AddVertex(ix + 1, iz);
            AddVertex(ix, iz + 1);
            AddVertex(ix + 1, iz);
            AddVertex(ix + 1, iz + 1);
            AddVertex(ix, iz + 1);
        }
        st.Index();
        st.GenerateNormals();
        ArrayMesh mesh = st.Commit();

        var terrain = new MeshInstance3D
        {
            Name = "Terrain",
            Mesh = mesh,
            MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 1f },
        };
        AddGenerated(terrain);

        AddGenerated(new CollisionShape3D { Name = "Collision", Shape = mesh.CreateTrimeshShape() });

        Rect2 zoneRect = BoundsOf(Outline).Grow(SlowZoneMargin);
        var zone = new Area3D { Name = "SlowZone", Monitorable = false, CollisionLayer = 0, CollisionMask = PhysicsLayers.Ships };
        zone.AddToGroup(TimeAcceleration.SlowZoneGroup);
        zone.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(zoneRect.Size.X, 200f, zoneRect.Size.Y) },
            Position = new Vector3(zoneRect.GetCenter().X, 0f, zoneRect.GetCenter().Y),
        });
        AddGenerated(zone);
    }

    private void AddGenerated(Node node)
    {
        node.SetMeta("generated", true);
        AddChild(node); // No owner: generated nodes are never saved into the scene.
    }

    private Color ColorFor(float h, float distanceInland)
    {
        if (h < 0f)
            return new Color(0.78f, 0.72f, 0.52f);
        if (h < BeachHeight + 1.5f && distanceInland < 40f)
            return new Color(0.88f, 0.8f, 0.58f);
        if (h > MaxHeight * 0.7f)
            return new Color(0.45f, 0.45f, 0.4f);
        return new Color(0.27f, 0.47f, 0.22f).Lerp(new Color(0.2f, 0.36f, 0.17f), Mathf.Clamp(h / MaxHeight, 0f, 1f));
    }

    /// <summary>Distance to the coastline: positive inland, negative at sea.</summary>
    private float SignedDistance(Vector2 p)
    {
        float best = float.MaxValue;
        bool inside = false;
        for (int i = 0, j = Outline.Length - 1; i < Outline.Length; j = i++)
        {
            Vector2 a = Outline[j];
            Vector2 b = Outline[i];
            Vector2 ab = b - a;
            float t = Mathf.Clamp((p - a).Dot(ab) / ab.LengthSquared(), 0f, 1f);
            best = Mathf.Min(best, p.DistanceTo(a + ab * t));

            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        return inside ? best : -best;
    }

    private static Rect2 BoundsOf(Vector2[] points)
    {
        var r = new Rect2(points[0], Vector2.Zero);
        foreach (Vector2 p in points)
            r = r.Expand(p);
        return r;
    }
}
