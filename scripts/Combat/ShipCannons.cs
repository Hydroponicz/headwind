using System.Collections.Generic;
using Godot;
using Headwind.Ocean;
using Headwind.Ships;

namespace Headwind.Combat;

public enum BroadsideSide
{
    Port = -1,
    Starboard = 1,
}

/// <summary>
/// A ship's two broadsides. Each side fires all its guns with one command and then
/// reloads. The guns are fixed sideways (they can train only a few degrees), so the
/// captain has to line the ship up. Elevation is set automatically for range:
/// - Enemy inside the side's firing arc: aim at its distance.
/// - Otherwise: fire at a default range.
/// Must be a direct child named "Cannons" of a ShipController.
/// </summary>
public partial class ShipCannons : Node
{
    [Export] public Godot.Collections.Array<AmmoType> AmmoTypes { get; set; } = new();

    [ExportGroup("Guns")]
    [Export(PropertyHint.Range, "1,40,1")] public int GunsPerSide { get; set; } = 5;
    /// <summary>Length of hull the guns are spread along.</summary>
    [Export(PropertyHint.Range, "1,80,0.5,suffix:m")] public float GunSpan { get; set; } = 13f;
    [Export(PropertyHint.Range, "0,10,0.1,suffix:m")] public float GunHeight { get; set; } = 1.8f;
    /// <summary>Distance from the centreline to the gun ports.</summary>
    [Export(PropertyHint.Range, "0.5,15,0.1,suffix:m")] public float GunOffset { get; set; } = 3.2f;
    [Export(PropertyHint.Range, "20,400,1,suffix:m/s")] public float MuzzleSpeed { get; set; } = 110f;

    [ExportGroup("Aiming")]
    /// <summary>Maximum range with round shot. Other ammo scales this by its range multiplier.</summary>
    [Export(PropertyHint.Range, "20,2000,5,suffix:m")] public float MaxRange { get; set; } = 320f;
    /// <summary>Range used when no enemy is in the firing arc, as a fraction of the ammo's range.</summary>
    [Export(PropertyHint.Range, "0.1,1,0.05")] public float UntargetedRangeFraction { get; set; } = 0.6f;
    /// <summary>
    /// Half-width of each broadside's firing arc, either side of straight out. The guns
    /// can swing this far, so an enemy inside the arc can always be hit.
    /// </summary>
    [Export(PropertyHint.Range, "5,90,1,degrees")] public float FiringArc { get; set; } = 22f;
    /// <summary>Random scatter per ball.</summary>
    [Export(PropertyHint.Range, "0,10,0.1,degrees")] public float Spread { get; set; } = 1.2f;

    [ExportGroup("Timing")]
    [Export(PropertyHint.Range, "0.5,60,0.5,suffix:s")] public float ReloadSeconds { get; set; } = 6f;
    /// <summary>Gap between guns in a broadside, so it rolls down the hull.</summary>
    [Export(PropertyHint.Range, "0,0.5,0.01,suffix:s")] public float RippleDelay { get; set; } = 0.07f;

    public int AmmoIndex { get; private set; }
    public AmmoType? CurrentAmmo => AmmoTypes.Count > 0 ? AmmoTypes[AmmoIndex] : null;
    public float CurrentRange => MaxRange * (CurrentAmmo?.RangeMultiplier ?? 1f);

    public ShipController Ship { get; private set; } = null!;
    public ShipCombat? Combat { get; private set; }

    private float _portReload = 1f;
    private float _starboardReload = 1f;
    private readonly List<PendingShot> _pending = new();

    private record struct PendingShot(float Delay, BroadsideSide Side, int Gun, AmmoType Ammo, float Range, float AimYaw);

    public override void _Ready()
    {
        Ship = GetParent<ShipController>();
        Combat = ShipCombat.Of(Ship);
    }

    // C# lists keep engine resources alive; release them so shutdown is clean.
    public override void _ExitTree() => _pending.Clear();

    /// <summary>0 = just fired, 1 = loaded.</summary>
    public float ReloadProgress(BroadsideSide side) => side == BroadsideSide.Port ? _portReload : _starboardReload;

    public bool IsLoaded(BroadsideSide side) => ReloadProgress(side) >= 1f;

    public void NextAmmo() => AmmoIndex = AmmoTypes.Count == 0 ? 0 : (AmmoIndex + 1) % AmmoTypes.Count;

    public void PreviousAmmo() => AmmoIndex = AmmoTypes.Count == 0 ? 0 : (AmmoIndex + AmmoTypes.Count - 1) % AmmoTypes.Count;

    public void SelectAmmo(int index) => AmmoIndex = Mathf.Clamp(index, 0, Mathf.Max(0, AmmoTypes.Count - 1));

    /// <summary>Direction straight out of the given side.</summary>
    public Vector3 SideDirection(BroadsideSide side) => Ship.Starboard * (int)side;

    /// <summary>True when a hostile ship is inside this side's arc and in range of the current ammo.</summary>
    public bool HasTargetInArc(BroadsideSide side) => FindTarget(side, out _, out _) != null;

    /// <summary>The nearest hostile ship inside this side's arc and within range of the current ammo.</summary>
    public ShipCombat? FindTarget(BroadsideSide side, out float distance, out float yawOffsetDegrees)
    {
        distance = 0f;
        yawOffsetDegrees = 0f;
        if (Combat == null)
            return null;

        Vector3 origin = Ship.GlobalPosition;
        Vector3 outward = SideDirection(side);
        ShipCombat? best = null;
        float bestDistance = float.MaxValue;
        float range = CurrentRange;

        foreach (ShipCombat other in ShipCombat.AllActive(GetTree()))
        {
            if (!Combat.IsHostileTo(other))
                continue;
            Vector3 to = other.Ship.GlobalPosition - origin;
            to.Y = 0f;
            float d = to.Length();
            if (d > range || d < 1f || d >= bestDistance)
                continue;
            float angle = Mathf.RadToDeg(outward.SignedAngleTo(to, Vector3.Up));
            if (Mathf.Abs(angle) > FiringArc)
                continue;
            best = other;
            bestDistance = d;
            yawOffsetDegrees = angle;
        }

        if (best != null)
            distance = bestDistance;
        return best;
    }

    /// <summary>Fire one broadside. Returns false if it isn't loaded or the ship can't fight.</summary>
    public bool Fire(BroadsideSide side)
    {
        AmmoType? ammo = CurrentAmmo;
        if (ammo == null || !IsLoaded(side) || Ship.Disabled || (Combat != null && !Combat.CanFight))
            return false;

        float range;
        float aimYaw = 0f;
        ShipCombat? target = FindTarget(side, out _, out _);
        if (target != null)
        {
            (range, float offset) = LeadTarget(side, target.Ship);
            aimYaw = Mathf.Clamp(offset, -FiringArc, FiringArc);
        }
        else
        {
            range = CurrentRange * UntargetedRangeFraction;
        }

        for (int i = 0; i < GunsPerSide; i++)
            _pending.Add(new PendingShot(i * RippleDelay, side, i, ammo, range, aimYaw));

        if (side == BroadsideSide.Port)
            _portReload = 0f;
        else
            _starboardReload = 0f;
        return true;
    }

    /// <summary>
    /// Range and angle (from straight out of this side) to where the target will be when
    /// the shot arrives. Shot carries this ship's own motion, so that is allowed for too.
    /// </summary>
    private (float Range, float YawDegrees) LeadTarget(BroadsideSide side, ShipController target)
    {
        Vector3 origin = Ship.GlobalPosition;
        Vector3 relativeVelocity = target.Forward * target.Speed - Ship.Forward * Ship.Speed;
        Vector3 aimPoint = target.GlobalPosition;
        for (int i = 0; i < 3; i++)
        {
            float distance = (aimPoint - origin).Length();
            float flightTime = FlightTime(distance);
            aimPoint = target.GlobalPosition + relativeVelocity * flightTime;
        }
        Vector3 to = (aimPoint - origin) with { Y = 0f };
        float yaw = Mathf.RadToDeg(SideDirection(side).SignedAngleTo(to, Vector3.Up));
        return (Mathf.Min(to.Length(), CurrentRange), yaw);
    }

    private float FlightTime(float range)
    {
        float elevation = BallisticElevation(range, MuzzleSpeed);
        return range / Mathf.Max(1f, MuzzleSpeed * Mathf.Cos(elevation));
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        float reloadRate = dt / (ReloadSeconds * (Combat?.ReloadMultiplier ?? 1f));
        _portReload = Mathf.Min(1f, _portReload + reloadRate);
        _starboardReload = Mathf.Min(1f, _starboardReload + reloadRate);

        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            PendingShot shot = _pending[i];
            shot.Delay -= dt;
            if (shot.Delay > 0f)
            {
                _pending[i] = shot;
                continue;
            }
            _pending.RemoveAt(i);
            if (!Ship.Disabled)
                LaunchBall(shot);
        }
    }

    private void LaunchBall(PendingShot shot)
    {
        // Guns sit along the hull; use the visual hull so shot leaves from where the ports are.
        Transform3D xf = Ship.Hull?.GlobalTransform ?? Ship.GlobalTransform;
        float along = GunsPerSide == 1 ? 0f : Mathf.Lerp(-GunSpan * 0.5f, GunSpan * 0.5f, shot.Gun / (GunsPerSide - 1f));
        Vector3 muzzle = xf * new Vector3(GunOffset * (int)shot.Side, GunHeight, along);

        float elevation = BallisticElevation(shot.Range, MuzzleSpeed);
        float yaw = Mathf.DegToRad(shot.AimYaw + (float)GD.RandRange(-Spread, Spread));
        elevation += Mathf.DegToRad((float)GD.RandRange(-Spread, Spread) * 0.4f);

        Vector3 outward = SideDirection(shot.Side).Rotated(Vector3.Up, yaw);
        Vector3 direction = outward * Mathf.Cos(elevation) + Vector3.Up * Mathf.Sin(elevation);

        // Shot carries the ship's own motion (and the lead above allows for it).
        Vector3 velocity = direction * MuzzleSpeed + Ship.Forward * Ship.Speed;
        Cannonball.Launch(this, shot.Ammo, muzzle, velocity, Ship.GetRid(), Ship.Ocean);
        CombatEffects.GunSmoke(this, muzzle + outward * 1.5f, outward);
    }

    /// <summary>Elevation that lands a ball at this range on flat water (the low arc).</summary>
    public static float BallisticElevation(float range, float speed)
    {
        float s = Mathf.Clamp(9.81f * range / (speed * speed), 0f, 1f);
        return 0.5f * Mathf.Asin(s);
    }
}
