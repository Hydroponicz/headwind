using Godot;
using Headwind.Ocean;
using Headwind.World;

namespace Headwind.Ships;

/// <summary>
/// Arcade ship movement. Anything can drive it: the player (PlayerShipInput) now,
/// AI captains later. It doesn't read input itself.
///
/// The body stays flat at sea level and only turns around Y, which keeps steering and
/// collisions predictable. The Hull child rides the waves (bob, pitch, roll) for looks.
/// </summary>
public partial class ShipController : CharacterBody3D
{
    [ExportGroup("References")]
    [Export] public OceanSurface? Ocean { get; set; }
    [Export] public WindSystem? Wind { get; set; }
    /// <summary>Visual hull: rides the waves. Not used for collision.</summary>
    [Export] public Node3D? Hull { get; set; }
    /// <summary>Each child is one sail pivot, scaled by how much sail is set.</summary>
    [Export] public Node3D? SailRig { get; set; }

    [ExportGroup("Speed")]
    /// <summary>Top speed with full sail at the best angle to the wind.</summary>
    [Export(PropertyHint.Range, "1,40,0.5,suffix:m/s")]
    public float MaxSpeed { get; set; } = 10f;

    /// <summary>The sail settings the player steps through, as a fraction of full sail.</summary>
    [Export] public float[] SailSettings { get; set; } = { 0f, 0.5f, 1f };

    [Export] public int StartingSailSetting { get; set; }

    [Export(PropertyHint.Range, "0.1,10,0.1,suffix:m/s²")]
    public float Acceleration { get; set; } = 1.2f;

    [Export(PropertyHint.Range, "0.1,10,0.1,suffix:m/s²")]
    public float Deceleration { get; set; } = 1.8f;

    /// <summary>
    /// Speed multiplier by angle to the wind. X axis: 0 = wind directly behind,
    /// 1 = sailing straight into it. Keep the right end above 0 so the player is never stuck.
    /// </summary>
    [Export] public Curve? WindSpeedCurve { get; set; }

    /// <summary>How much wind strength changes speed (0 = not at all).</summary>
    [Export(PropertyHint.Range, "0,1,0.01")]
    public float WindStrengthInfluence { get; set; } = 0.3f;

    [ExportGroup("Steering")]
    [Export(PropertyHint.Range, "0,90,0.5,suffix:°/s")]
    public float TurnRateAtStandstill { get; set; } = 6f;

    [Export(PropertyHint.Range, "0,90,0.5,suffix:°/s")]
    public float TurnRateAtFullSpeed { get; set; } = 22f;

    /// <summary>How fast the rudder swings to the requested position.</summary>
    [Export(PropertyHint.Range, "0.1,10,0.1")]
    public float RudderSpeed { get; set; } = 2.5f;

    [ExportGroup("Wave Motion")]
    [Export(PropertyHint.Range, "1,60,0.5,suffix:m")]
    public float HalfLength { get; set; } = 10f;

    [Export(PropertyHint.Range, "0.5,20,0.5,suffix:m")]
    public float HalfBeam { get; set; } = 3f;

    /// <summary>How quickly the hull follows the waves. Lower feels heavier.</summary>
    [Export(PropertyHint.Range, "0.5,20,0.1")]
    public float PoseSharpness { get; set; } = 4f;

    /// <summary>Heel when turning hard at full speed.</summary>
    [Export(PropertyHint.Range, "-20,20,0.5,degrees")]
    public float TurnHeelDegrees { get; set; } = 5f;

    // ---- Driven by a controller (player or AI) ----

    /// <summary>-1 = hard to port (left), +1 = hard to starboard (right).</summary>
    public float SteerInput { get; set; }

    // ---- Read-only state, for HUD, camera, AI ----

    public float Speed { get; private set; }
    public int SailSetting { get; private set; }
    public float SailFraction => SailSettings.Length == 0 ? 0f : SailSettings[SailSetting];
    public float Rudder { get; private set; }
    /// <summary>0 = wind directly behind, 1 = heading straight into the wind.</summary>
    public float WindAngle01 { get; private set; }
    public Vector3 Forward => FlatForward(GlobalBasis);
    /// <summary>Unit vector out of the starboard (right) side.</summary>
    public Vector3 Starboard => Forward.Cross(Vector3.Up);

    // ---- Set by other systems ----

    /// <summary>Scales top speed, e.g. torn sails. 1 = undamaged.</summary>
    public float SpeedMultiplier { get; set; } = 1f;

    /// <summary>A disabled ship ignores its driver and loses way (sinking, struck colours).</summary>
    public bool Disabled { get; set; }

    /// <summary>Hold the hull level and still (ships lashed together for boarding).</summary>
    public bool HoldPoseLevel { get; set; }

    /// <summary>0 = afloat, 1 = gone under. Drives the sinking animation of the hull.</summary>
    public float SinkProgress { get; set; }

    private float _sailVisual;

    public override void _Ready()
    {
        MotionMode = MotionModeEnum.Floating;
        SailSetting = Mathf.Clamp(StartingSailSetting, 0, Mathf.Max(0, SailSettings.Length - 1));
        _sailVisual = SailFraction;
        if (Hull != null)
            Hull.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        if (SailRig != null)
            SailRig.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
    }

    /// <summary>Stop dead (grapples bite, or a struck ship heaving to).</summary>
    public void Halt() => Speed = 0f;

    public void RaiseSail() => SailSetting = Mathf.Min(SailSetting + 1, SailSettings.Length - 1);

    public void LowerSail() => SailSetting = Mathf.Max(SailSetting - 1, 0);

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        float steer = Disabled ? 0f : Mathf.Clamp(SteerInput, -1f, 1f);
        Rudder = Mathf.MoveToward(Rudder, steer, RudderSpeed * dt);
        float speed01 = MaxSpeed > 0f ? Mathf.Clamp(Speed / MaxSpeed, 0f, 1f) : 0f;
        float turnRate = Mathf.DegToRad(Mathf.Lerp(TurnRateAtStandstill, TurnRateAtFullSpeed, speed01));
        RotateY(-Rudder * turnRate * dt);

        Vector3 forward = Forward;
        float targetSpeed = Disabled ? 0f : MaxSpeed * SailFraction * SpeedMultiplier * WindMultiplier(forward);
        float rate = targetSpeed > Speed ? Acceleration : Deceleration;
        Speed = Mathf.MoveToward(Speed, targetSpeed, rate * dt);

        Velocity = forward * Speed;
        MoveAndSlide();

        // Sliding along a sloped shore must never lift the ship out of the sea.
        if (!Mathf.IsZeroApprox(GlobalPosition.Y))
            GlobalPosition = GlobalPosition with { Y = 0f };

        // Running into land or another ship bleeds off speed.
        if (GetSlideCollisionCount() > 0)
            Speed = Mathf.Clamp(GetRealVelocity().Dot(forward), 0f, Speed);
    }

    public override void _Process(double delta)
    {
        // Real time: the hull shouldn't bob four times faster when time is sped up.
        float dt = TimeAcceleration.Unscaled(delta);
        UpdateHullPose(dt);
        UpdateSails(dt);
    }

    private float WindMultiplier(Vector3 forward)
    {
        if (Wind == null)
            return 1f;

        WindAngle01 = forward.AngleTo(Wind.BlowDirection) / Mathf.Pi;
        float angleFactor = WindSpeedCurve?.Sample(WindAngle01) ?? 1f;
        float strengthFactor = 1f + (Wind.Strength - 1f) * WindStrengthInfluence;
        return Mathf.Max(0f, angleFactor * strengthFactor);
    }

    private void UpdateHullPose(float dt)
    {
        if (Hull == null || Ocean == null)
            return;

        Transform3D xf = GetGlobalTransformInterpolated();
        float bow = SampleWater(xf, new Vector3(0f, 0f, -HalfLength));
        float stern = SampleWater(xf, new Vector3(0f, 0f, HalfLength));
        float port = SampleWater(xf, new Vector3(-HalfBeam, 0f, 0f));
        float starboard = SampleWater(xf, new Vector3(HalfBeam, 0f, 0f));

        float height = (bow + stern + port + starboard) * 0.25f;
        float pitch = Mathf.Atan2(bow - stern, HalfLength * 2f);
        float speed01 = MaxSpeed > 0f ? Mathf.Clamp(Speed / MaxSpeed, 0f, 1f) : 0f;
        float heel = Mathf.DegToRad(TurnHeelDegrees) * Rudder * speed01;
        float roll = Mathf.Atan2(starboard - port, HalfBeam * 2f) + heel;

        // Sinking: settle by the stern, roll over and go under.
        float sink = Mathf.Clamp(SinkProgress, 0f, 1f);
        height -= sink * sink * 16f;
        roll += sink * 1.1f;
        pitch -= sink * 0.35f;

        if (HoldPoseLevel)
        {
            height = 0f;
            pitch = 0f;
            roll = 0f;
        }

        float t = 1f - Mathf.Exp(-PoseSharpness * dt);
        Hull.Position = Hull.Position with { Y = Mathf.Lerp(Hull.Position.Y, height, t) };
        Hull.Rotation = new Vector3(
            Mathf.LerpAngle(Hull.Rotation.X, pitch, t),
            0f,
            Mathf.LerpAngle(Hull.Rotation.Z, roll, t));
    }

    private float SampleWater(Transform3D xf, Vector3 localPoint)
    {
        Vector3 world = xf * localPoint;
        return Ocean!.GetHeight(world.X, world.Z);
    }

    private void UpdateSails(float dt)
    {
        if (SailRig == null)
            return;

        _sailVisual = Mathf.MoveToward(_sailVisual, SailFraction, dt * 1.5f);
        float scale = Mathf.Max(_sailVisual, 0.06f);
        foreach (Node child in SailRig.GetChildren())
        {
            if (child is Node3D sail)
                sail.Scale = new Vector3(1f, scale, 1f);
        }
    }

    private static Vector3 FlatForward(Basis basis)
    {
        Vector3 f = -basis.Z;
        f.Y = 0f;
        return f.LengthSquared() > 0.0001f ? f.Normalized() : Vector3.Forward;
    }
}
