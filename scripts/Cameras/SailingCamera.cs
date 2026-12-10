using Godot;
using Headwind.Ocean;

namespace Headwind.Cameras;

/// <summary>
/// Third-person camera for sailing. It orbits the ship (right mouse drag or right stick),
/// zooms with the mouse wheel, and swings back behind the ship after a moment.
/// This is the first of the per-activity cameras. A camera director that blends
/// between them comes when there is a second activity.
/// </summary>
public partial class SailingCamera : Node3D
{
    [Export] public Node3D? Target { get; set; }
    [Export] public OceanSurface? Ocean { get; set; }
    [Export] public Camera3D? Camera { get; set; }

    [ExportGroup("Framing")]
    [Export(PropertyHint.Range, "5,200,1,suffix:m")] public float Distance { get; set; } = 40f;
    [Export(PropertyHint.Range, "5,200,1,suffix:m")] public float MinDistance { get; set; } = 18f;
    [Export(PropertyHint.Range, "5,300,1,suffix:m")] public float MaxDistance { get; set; } = 110f;
    /// <summary>Height above the ship's waterline that the camera looks at.</summary>
    [Export(PropertyHint.Range, "0,40,0.5,suffix:m")] public float LookHeight { get; set; } = 6f;
    [Export(PropertyHint.Range, "-80,10,1,degrees")] public float DefaultPitch { get; set; } = -14f;
    [Export(PropertyHint.Range, "-89,0,1,degrees")] public float MinPitch { get; set; } = -70f;
    [Export(PropertyHint.Range, "-30,30,1,degrees")] public float MaxPitch { get; set; } = 4f;
    /// <summary>The camera never goes lower than this above the water.</summary>
    [Export(PropertyHint.Range, "0,20,0.5,suffix:m")] public float MinHeightAboveWater { get; set; } = 3f;
    /// <summary>Extra distance and height while hostile ships are near, so both sides of a fight fit in view.</summary>
    [Export(PropertyHint.Range, "0,150,1,suffix:m")] public float CombatExtraDistance { get; set; } = 30f;
    [Export(PropertyHint.Range, "50,3000,10,suffix:m")] public float CombatRadius { get; set; } = 500f;

    [ExportGroup("Control")]
    [Export(PropertyHint.Range, "0.01,1,0.01")] public float MouseSensitivity { get; set; } = 0.25f;
    [Export(PropertyHint.Range, "10,360,1,suffix:°/s")] public float StickSpeed { get; set; } = 120f;
    [Export(PropertyHint.Range, "1,30,0.5")] public float ZoomStep { get; set; } = 8f;
    /// <summary>How tightly the camera follows the ship. Lower gives a lazier camera.</summary>
    [Export(PropertyHint.Range, "0.5,30,0.5")] public float FollowSharpness { get; set; } = 6f;
    /// <summary>Seconds without camera input before it swings back behind the ship. 0 = never.</summary>
    [Export(PropertyHint.Range, "0,30,0.5,suffix:s")] public float RecenterDelay { get; set; } = 3f;
    [Export(PropertyHint.Range, "0.1,10,0.1")] public float RecenterSpeed { get; set; } = 1.2f;

    // Yaw offset from directly behind the ship, and pitch, both in degrees.
    private float _yawOffset;
    private float _pitch;
    private float _idleTime;
    private float _distanceSmoothed;
    private Vector3 _focus;
    private float _shipYawSmoothed;
    private bool _initialised;
    private float _combatBlend;

    public override void _Ready()
    {
        TopLevel = true;
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        _pitch = DefaultPitch;
        _distanceSmoothed = Distance;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion && Input.IsMouseButtonPressed(MouseButton.Right))
        {
            _yawOffset -= motion.Relative.X * MouseSensitivity;
            _pitch = Mathf.Clamp(_pitch - motion.Relative.Y * MouseSensitivity, MinPitch, MaxPitch);
            _idleTime = 0f;
        }
        else if (@event is InputEventMouseButton { Pressed: true } button)
        {
            if (button.ButtonIndex == MouseButton.WheelUp)
                Distance = Mathf.Max(MinDistance, Distance - ZoomStep);
            else if (button.ButtonIndex == MouseButton.WheelDown)
                Distance = Mathf.Min(MaxDistance, Distance + ZoomStep);
        }
    }

    public override void _Process(double delta)
    {
        if (Target == null || Camera == null)
            return;

        // Real time, so the camera feels the same when time is sped up at sea.
        float dt = World.TimeAcceleration.Unscaled(delta);
        Transform3D targetXf = Target.GetGlobalTransformInterpolated();
        Vector3 shipForward = -targetXf.Basis.Z with { Y = 0f };
        float shipYaw = Mathf.Atan2(-shipForward.X, -shipForward.Z);

        if (!_initialised)
        {
            _focus = targetXf.Origin;
            _shipYawSmoothed = shipYaw;
            _initialised = true;
        }

        // Right stick.
        Vector2 stick = Input.GetVector("camera_left", "camera_right", "camera_up", "camera_down");
        if (stick.LengthSquared() > 0f)
        {
            _yawOffset -= stick.X * StickSpeed * dt;
            _pitch = Mathf.Clamp(_pitch - stick.Y * StickSpeed * 0.6f * dt, MinPitch, MaxPitch);
            _idleTime = 0f;
        }
        else
        {
            _idleTime += dt;
        }

        if (RecenterDelay > 0f && _idleTime > RecenterDelay)
        {
            float r = 1f - Mathf.Exp(-RecenterSpeed * dt);
            _yawOffset = Mathf.Lerp(_yawOffset, 0f, r);
            _pitch = Mathf.Lerp(_pitch, DefaultPitch, r);
        }
        _yawOffset = Mathf.Wrap(_yawOffset, -180f, 180f);

        float follow = 1f - Mathf.Exp(-FollowSharpness * dt);
        _focus = _focus.Lerp(targetXf.Origin, follow);
        _shipYawSmoothed = Mathf.LerpAngle(_shipYawSmoothed, shipYaw, follow);
        _combatBlend = Mathf.MoveToward(_combatBlend, HostileNear(targetXf.Origin) ? 1f : 0f, dt * 0.5f);
        _distanceSmoothed = Mathf.Lerp(_distanceSmoothed, Distance + CombatExtraDistance * _combatBlend, follow);

        float yaw = _shipYawSmoothed + Mathf.DegToRad(_yawOffset);
        var orbit = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, Mathf.DegToRad(_pitch));
        Vector3 lookAt = _focus + Vector3.Up * LookHeight;
        Vector3 position = lookAt + orbit * new Vector3(0f, 0f, _distanceSmoothed);

        if (Ocean != null)
        {
            float minY = Ocean.GetHeight(position.X, position.Z) + MinHeightAboveWater;
            position.Y = Mathf.Max(position.Y, minY);
        }

        GlobalPosition = position;
        Camera.LookAt(lookAt, Vector3.Up);
    }

    private bool HostileNear(Vector3 at)
    {
        Combat.ShipCombat? mine = Combat.ShipCombat.Of(Target);
        if (mine == null)
            return false;
        foreach (Combat.ShipCombat other in Combat.ShipCombat.AllActive(GetTree()))
        {
            if (mine.IsHostileTo(other) && other.Ship.GlobalPosition.DistanceTo(at) < CombatRadius)
                return true;
        }
        return false;
    }
}
