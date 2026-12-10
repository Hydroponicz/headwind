using Godot;
using Headwind.Ships;

namespace Headwind.World;

/// <summary>
/// Hold to speed up time while sailing in open water. Speeding up is refused (and eases
/// back to normal) while the player's ship is inside any slow zone: an Area3D in the
/// "time_slow_zone" group, which islands, ports and (later) other ships carry.
///
/// Visual-only motion (waves, camera smoothing, hull bobbing) uses
/// <see cref="Unscaled"/> so it doesn't look frantic at x4.
/// </summary>
public partial class TimeAcceleration : Node
{
    public const string SlowZoneGroup = "time_slow_zone";

    [Export] public ShipController? PlayerShip { get; set; }

    [Export(PropertyHint.Range, "1,10,0.5")]
    public float Multiplier { get; set; } = 4f;

    /// <summary>Seconds (real time) to ramp between normal and full speed-up.</summary>
    [Export(PropertyHint.Range, "0.05,3,0.05,suffix:s")]
    public float RampSeconds { get; set; } = 0.6f;

    public bool Requested { get; private set; }
    public bool Blocked { get; private set; }
    public static float CurrentScale => (float)Engine.TimeScale;

    /// <summary>Converts a scaled frame delta back to real seconds.</summary>
    public static float Unscaled(double delta) => (float)(delta / Mathf.Max(Engine.TimeScale, 0.0001));

    public override void _Process(double delta)
    {
        Requested = Input.IsActionPressed("time_accelerate");
        Blocked = IsInSlowZone();

        float target = Requested && !Blocked ? Multiplier : 1f;
        float rate = Mathf.Max(Multiplier - 1f, 0.01f) / RampSeconds;
        Engine.TimeScale = Mathf.MoveToward((float)Engine.TimeScale, target, rate * Unscaled(delta));
    }

    public override void _ExitTree() => Engine.TimeScale = 1.0;

    private bool IsInSlowZone()
    {
        if (PlayerShip == null)
            return false;

        foreach (Node node in GetTree().GetNodesInGroup(SlowZoneGroup))
        {
            if (node is Area3D zone && zone.Monitoring && zone.OverlapsBody(PlayerShip))
                return true;
        }
        return false;
    }
}
