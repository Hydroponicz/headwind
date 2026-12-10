using Godot;

namespace Headwind.Combat;

/// <summary>
/// Draws each broadside's firing arc on the water around the player's ship while
/// enemies are near. The arc fills in as the guns reload and turns gold when an
/// enemy is inside it and the guns are ready. Placeholder for final combat UI.
/// </summary>
public partial class BroadsideArcs : MeshInstance3D
{
    [Export] public ShipCannons? Cannons { get; set; }
    /// <summary>Show the arcs while a hostile ship is within this distance.</summary>
    [Export(PropertyHint.Range, "50,3000,10,suffix:m")] public float ShowWithin { get; set; } = 800f;
    [Export(PropertyHint.Range, "0.2,10,0.1,suffix:m")] public float LineWidth { get; set; } = 1.5f;

    private const int Segments = 24;
    private static readonly Color ReloadingColor = new(1f, 0.35f, 0.3f, 0.3f);
    private static readonly Color ReadyColor = new(1f, 1f, 1f, 0.22f);
    private static readonly Color OnTargetColor = new(1f, 0.8f, 0.25f, 0.6f);

    private readonly ImmediateMesh _mesh = new();

    public override void _Ready()
    {
        TopLevel = true;
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        Mesh = _mesh;
        CastShadow = ShadowCastingSetting.Off;
        MaterialOverride = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            NoDepthTest = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        GlobalTransform = Transform3D.Identity;
    }

    public override void _Process(double delta)
    {
        _mesh.ClearSurfaces();
        if (Cannons?.Combat == null || !Cannons.Combat.CanFight || Cannons.Ship.Disabled || !EnemyNear())
            return;

        _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        DrawSide(BroadsideSide.Port);
        DrawSide(BroadsideSide.Starboard);
        _mesh.SurfaceEnd();
    }

    private bool EnemyNear()
    {
        Vector3 me = Cannons!.Ship.GlobalPosition;
        foreach (ShipCombat other in ShipCombat.AllActive(GetTree()))
        {
            if (Cannons.Combat!.IsHostileTo(other) && other.Ship.GlobalPosition.DistanceTo(me) < ShowWithin)
                return true;
        }
        return false;
    }

    private void DrawSide(BroadsideSide side)
    {
        ShipCannons c = Cannons!;
        Vector3 centre = c.Ship.GetGlobalTransformInterpolated().Origin;
        Vector3 outward = c.SideDirection(side);
        float range = c.CurrentRange;
        float progress = c.ReloadProgress(side);
        bool ready = progress >= 1f;
        Color color = !ready ? ReloadingColor : c.FindTarget(side, out _, out _) != null ? OnTargetColor : ReadyColor;

        float arc = Mathf.DegToRad(c.FiringArc);
        Vector3 Edge(float t, float r) => centre + outward.Rotated(Vector3.Up, Mathf.Lerp(-arc, arc, t)) * r;

        // Arc at full range; while reloading only the loaded fraction is drawn.
        int drawn = Mathf.CeilToInt(Segments * progress);
        for (int i = 0; i < drawn; i++)
        {
            Line(Edge(i / (float)Segments, range), Edge(Mathf.Min(1f, (i + 1f) / Segments), range), color);
        }
        // The two sides of the wedge.
        Line(Edge(0f, 12f), Edge(0f, range), color);
        Line(Edge(1f, 12f), Edge(1f, range), color);
    }

    /// <summary>A flat ribbon on the water from a to b (lines are one pixel wide in Godot).</summary>
    private void Line(Vector3 a, Vector3 b, Color color)
    {
        Vector3 across = (b - a).Cross(Vector3.Up).Normalized() * (LineWidth * 0.5f);
        Vector3 a1 = OnWater(a - across), a2 = OnWater(a + across);
        Vector3 b1 = OnWater(b - across), b2 = OnWater(b + across);
        foreach (Vector3 v in new[] { a1, b1, a2, a2, b1, b2 })
        {
            _mesh.SurfaceSetColor(color);
            _mesh.SurfaceAddVertex(v);
        }
    }

    private Vector3 OnWater(Vector3 p) =>
        p with { Y = (Cannons!.Ship.Ocean?.GetHeight(p.X, p.Z) ?? 0f) + 0.8f };
}
