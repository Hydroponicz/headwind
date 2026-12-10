using Godot;
using Headwind.Ships;

namespace Headwind.Combat;

/// <summary>
/// Prototype enemy captain. Closes in, then turns to bring a broadside to bear at a
/// preferred range and fires when the player is in its arc. Deliberately simple: it
/// exists to give combat something to fight. Real AI behaviours (fleeing,
/// surrendering, chasing, using the wind) come with the encounter design.
/// </summary>
public partial class EnemyShipAI : Node
{
    public const string PlayerGroup = "player_ship";

    /// <summary>Beyond this the AI ignores the player and holds its course.</summary>
    [Export(PropertyHint.Range, "50,3000,10,suffix:m")] public float EngageRange { get; set; } = 900f;
    /// <summary>Distance it tries to fight at.</summary>
    [Export(PropertyHint.Range, "30,600,5,suffix:m")] public float PreferredRange { get; set; } = 170f;
    /// <summary>How long the player must be in its arc before it fires.</summary>
    [Export(PropertyHint.Range, "0,5,0.05,suffix:s")] public float ReactionTime { get; set; } = 0.8f;

    private ShipController _ship = null!;
    private ShipCannons? _cannons;
    private ShipCombat? _combat;
    private float _portInArc;
    private float _starboardInArc;

    public override void _Ready()
    {
        _ship = GetParent<ShipController>();
        _cannons = _ship.GetNodeOrNull<ShipCannons>("Cannons");
        _combat = ShipCombat.Of(_ship);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_combat is { CanFight: false })
            return;

        float dt = (float)delta;
        var target = GetTree().GetFirstNodeInGroup(PlayerGroup) as ShipController;
        ShipCombat? targetCombat = ShipCombat.Of(target);
        if (target == null || targetCombat is not { CanFight: true })
        {
            _ship.SteerInput = 0f;
            return;
        }

        while (_ship.SailSetting < _ship.SailSettings.Length - 1)
            _ship.RaiseSail();

        Vector3 to = target.GlobalPosition - _ship.GlobalPosition;
        to.Y = 0f;
        float distance = to.Length();
        if (distance > EngageRange)
        {
            _ship.SteerInput = 0f;
            return;
        }

        float heading = Compass.FromVector(_ship.Forward);
        float bearing = Compass.FromVector(to);
        float relative = Mathf.Wrap(bearing - heading, -180f, 180f);

        float desired;
        if (distance > PreferredRange * 1.8f)
        {
            // Close in, angled slightly so it arrives with a side facing the target.
            desired = bearing + (relative >= 0f ? -20f : 20f);
        }
        else
        {
            // Keep the target abeam on whichever side it already is, edging in or out to hold range.
            float side = relative >= 0f ? 1f : -1f;
            float closing = Mathf.Clamp((distance - PreferredRange) / PreferredRange * 45f, -40f, 40f);
            desired = bearing - side * (90f - closing);
        }
        float error = Mathf.Wrap(desired - heading, -180f, 180f);
        _ship.SteerInput = Mathf.Clamp(error / 25f, -1f, 1f);

        if (_cannons != null)
        {
            _portInArc = TryFire(BroadsideSide.Port, targetCombat, _portInArc, dt);
            _starboardInArc = TryFire(BroadsideSide.Starboard, targetCombat, _starboardInArc, dt);
        }
    }

    private float TryFire(BroadsideSide side, ShipCombat target, float timeInArc, float dt)
    {
        if (_cannons!.FindTarget(side, out _, out _) != target)
            return 0f;
        timeInArc += dt;
        if (timeInArc >= ReactionTime && _cannons.IsLoaded(side))
        {
            _cannons.Fire(side);
            return 0f;
        }
        return timeInArc;
    }
}
