using Godot;

namespace Headwind.Combat;

/// <summary>
/// Grey-box particle effects for combat: splashes, splinters, gun smoke.
/// Placeholders for proper VFX later; they exist so hits and misses read clearly.
/// </summary>
public static class CombatEffects
{
    public static void Splash(Node context, Vector3 at) =>
        Burst(context, at, new Color(0.92f, 0.96f, 1f), amount: 26, size: 0.7f,
            direction: Vector3.Up, spreadDegrees: 18f, speedMin: 7f, speedMax: 14f, lifetime: 1.5f, gravity: -9.8f);

    public static void Splinters(Node context, Vector3 at) =>
        Burst(context, at, new Color(0.45f, 0.3f, 0.16f), amount: 22, size: 0.35f,
            direction: Vector3.Up, spreadDegrees: 120f, speedMin: 5f, speedMax: 12f, lifetime: 1.3f, gravity: -9.8f);

    public static void GunSmoke(Node context, Vector3 at, Vector3 outward) =>
        Burst(context, at, new Color(0.85f, 0.85f, 0.82f, 0.75f), amount: 10, size: 2.2f,
            direction: outward, spreadDegrees: 25f, speedMin: 2f, speedMax: 6f, lifetime: 3f, gravity: 0.6f, fade: true);

    public static void Sparks(Node context, Vector3 at, bool blocked) =>
        Burst(context, at, blocked ? new Color(1f, 0.9f, 0.5f) : new Color(0.75f, 0.08f, 0.06f),
            amount: blocked ? 10 : 8, size: blocked ? 0.08f : 0.12f, direction: Vector3.Up, spreadDegrees: 90f,
            speedMin: 2f, speedMax: 5f, lifetime: 0.4f, gravity: -9.8f);

    public static void Dust(Node context, Vector3 at) =>
        Burst(context, at, new Color(0.55f, 0.5f, 0.38f), amount: 16, size: 0.8f,
            direction: Vector3.Up, spreadDegrees: 60f, speedMin: 3f, speedMax: 7f, lifetime: 1.2f, gravity: -6f);

    private static void Burst(Node context, Vector3 at, Color color, int amount, float size, Vector3 direction,
        float spreadDegrees, float speedMin, float speedMax, float lifetime, float gravity, bool fade = false)
    {
        if (!context.IsInsideTree())
            return;
        Node root = WorldRoot(context);

        var material = new StandardMaterial3D
        {
            AlbedoColor = color,
            Roughness = 1f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex,
            VertexColorUseAsAlbedo = true,
            Transparency = fade ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
        };
        var particles = new CpuParticles3D
        {
            Amount = amount,
            Lifetime = lifetime,
            OneShot = true,
            Explosiveness = 0.9f,
            Direction = direction,
            Spread = spreadDegrees,
            InitialVelocityMin = speedMin,
            InitialVelocityMax = speedMax,
            Gravity = new Vector3(0f, gravity, 0f),
            DampingMin = fade ? 1.5f : 0f,
            DampingMax = fade ? 2.5f : 0f,
            ScaleAmountMin = 0.6f,
            ScaleAmountMax = 1.2f,
            Mesh = new SphereMesh { Radius = size * 0.5f, Height = size, RadialSegments = 6, Rings = 3, Material = material },
            PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off,
        };
        if (fade)
        {
            var ramp = new Gradient();
            ramp.SetColor(0, color);
            ramp.SetColor(1, color with { A = 0f });
            particles.ColorRamp = ramp;
            particles.ScaleAmountCurve = GrowCurve();
        }

        root.AddChild(particles);
        particles.GlobalPosition = at;
        particles.Emitting = true;
        particles.Finished += particles.QueueFree;
    }

    /// <summary>Where free-flying effects and shot are parented: the running scene.</summary>
    public static Node WorldRoot(Node context) =>
        context.GetTree().CurrentScene ?? context.GetTree().Root;

    private static Curve GrowCurve()
    {
        var curve = new Curve();
        curve.AddPoint(new Vector2(0f, 0.4f));
        curve.AddPoint(new Vector2(1f, 1f));
        return curve;
    }
}
