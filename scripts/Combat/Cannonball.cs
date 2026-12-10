using Godot;
using Headwind.Ocean;

namespace Headwind.Combat;

/// <summary>
/// One flying ball. Simple ballistic flight; each physics step it sweeps a ray from its
/// last position to its new one, so fast shot never passes through a hull.
/// </summary>
public partial class Cannonball : Node3D
{
    private const float Gravity = 9.81f;
    private const float MaxLifetime = 10f;

    public AmmoType Ammo { get; private set; } = null!;

    private Vector3 _velocity;
    private Rid _shooter;
    private OceanSurface? _ocean;
    private float _age;

    public static Cannonball Launch(Node context, AmmoType ammo, Vector3 from, Vector3 velocity, Rid shooter, OceanSurface? ocean)
    {
        var ball = new Cannonball
        {
            Ammo = ammo,
            _velocity = velocity,
            _shooter = shooter,
            _ocean = ocean,
            PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off,
        };
        ball.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh
            {
                Radius = ammo.BallRadius,
                Height = ammo.BallRadius * 2f,
                RadialSegments = 8,
                Rings = 4,
                Material = new StandardMaterial3D { AlbedoColor = ammo.BallColor, Roughness = 0.6f },
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        CombatEffects.WorldRoot(context).AddChild(ball);
        ball.GlobalPosition = from;
        return ball;
    }

    public override void _ExitTree() => Ammo = null!;

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _age += dt;

        Vector3 from = GlobalPosition;
        _velocity += Vector3.Down * Gravity * dt;
        Vector3 to = from + _velocity * dt;

        var query = PhysicsRayQueryParameters3D.Create(from, to, PhysicsLayers.World | PhysicsLayers.Ships,
            new Godot.Collections.Array<Rid> { _shooter });
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count > 0)
        {
            var point = (Vector3)hit["position"];
            var collider = (Node)hit["collider"];
            ShipCombat? target = ShipCombat.Of(collider);
            if (target != null)
                target.TakeHit(Ammo, point);
            else
                CombatEffects.Dust(this, point);
            QueueFree();
            return;
        }

        float water = _ocean?.GetHeight(to.X, to.Z) ?? 0f;
        if (to.Y <= water)
        {
            CombatEffects.Splash(this, to with { Y = water });
            QueueFree();
            return;
        }

        GlobalPosition = to;
        if (_age > MaxLifetime)
            QueueFree();
    }
}
