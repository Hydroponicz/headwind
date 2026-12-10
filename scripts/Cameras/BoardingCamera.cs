using Godot;
using Headwind.World;

namespace Headwind.Cameras;

/// <summary>
/// Close third-person camera on the player's captain during a boarding fight.
/// Mouse (captured) or right stick orbits. Blends in from wherever the previous
/// camera was, so the switch from sailing reads as one move, not a cut.
/// </summary>
public partial class BoardingCamera : Node3D
{
    [Export] public Camera3D? Camera { get; set; }
    [Export(PropertyHint.Range, "2,20,0.5,suffix:m")] public float Distance { get; set; } = 7f;
    [Export(PropertyHint.Range, "0,5,0.1,suffix:m")] public float LookHeight { get; set; } = 1.5f;
    [Export(PropertyHint.Range, "-80,0,1,degrees")] public float DefaultPitch { get; set; } = -22f;
    [Export(PropertyHint.Range, "0.01,1,0.01")] public float MouseSensitivity { get; set; } = 0.2f;
    [Export(PropertyHint.Range, "10,360,1,suffix:°/s")] public float StickSpeed { get; set; } = 140f;
    [Export(PropertyHint.Range, "0.1,5,0.1,suffix:s")] public float BlendSeconds { get; set; } = 1.2f;

    public Node3D? Target { get; private set; }

    /// <summary>Camera yaw only, for camera-relative movement.</summary>
    public Basis FlatBasis => new(Vector3.Up, Mathf.DegToRad(_yaw));

    private float _yaw;
    private float _pitch;
    private float _blend = 1f;
    private Transform3D _from;
    private Vector3 _focus;

    public override void _Ready()
    {
        TopLevel = true;
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
    }

    /// <summary>Take over from another camera, starting at its current view.</summary>
    public void Activate(Node3D target, Transform3D fromCamera, float yawDegrees)
    {
        Target = target;
        _yaw = yawDegrees;
        _pitch = DefaultPitch;
        _from = fromCamera;
        _blend = 0f;
        _focus = target.GlobalPosition;
        if (Camera != null)
            Camera.Current = true;
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    public void Deactivate()
    {
        Target = null;
        if (Input.MouseMode == Input.MouseModeEnum.Captured)
            Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (Target == null)
            return;
        if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            _yaw -= motion.Relative.X * MouseSensitivity;
            _pitch = Mathf.Clamp(_pitch - motion.Relative.Y * MouseSensitivity, -70f, 10f);
        }
        else if (@event.IsActionPressed("ui_cancel"))
        {
            Input.MouseMode = Input.MouseMode == Input.MouseModeEnum.Captured
                ? Input.MouseModeEnum.Visible
                : Input.MouseModeEnum.Captured;
        }
    }

    public override void _Process(double delta)
    {
        if (Target == null || Camera == null || !IsInstanceValid(Target))
            return;
        float dt = TimeAcceleration.Unscaled(delta);

        Vector2 stick = Input.GetVector("camera_left", "camera_right", "camera_up", "camera_down");
        _yaw -= stick.X * StickSpeed * dt;
        _pitch = Mathf.Clamp(_pitch - stick.Y * StickSpeed * 0.6f * dt, -70f, 10f);

        _focus = _focus.Lerp(Target.GetGlobalTransformInterpolated().Origin, 1f - Mathf.Exp(-10f * dt));
        Vector3 lookAt = _focus + Vector3.Up * LookHeight;
        var orbit = new Basis(Vector3.Up, Mathf.DegToRad(_yaw)) * new Basis(Vector3.Right, Mathf.DegToRad(_pitch));
        var desired = new Transform3D(Basis.Identity, lookAt + orbit * new Vector3(0f, 0f, Distance));
        desired = desired.LookingAt(lookAt, Vector3.Up);

        _blend = Mathf.Min(1f, _blend + dt / BlendSeconds);
        float t = Mathf.SmoothStep(0f, 1f, _blend);
        GlobalTransform = _from.InterpolateWith(desired, t);
        Camera.GlobalTransform = GlobalTransform;
    }
}
