using Godot;
using Headwind.Combat;

namespace Headwind.Ships;

/// <summary>
/// Reads the player's controls and drives the parent ShipController (and its cannons).
/// AI ships get a different driver node instead of this one.
/// </summary>
public partial class PlayerShipInput : Node
{
    private ShipController? _ship;
    private ShipCannons? _cannons;

    public override void _Ready()
    {
        _ship = GetParent() as ShipController;
        _ship?.AddToGroup(EnemyShipAI.PlayerGroup);
        _cannons = _ship?.GetNodeOrNull<ShipCannons>("Cannons");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_ship == null)
            return;
        if (_ship.Disabled)
        {
            _ship.SteerInput = 0f;
            return; // boarding, or sinking: the helm isn't ours
        }

        _ship.SteerInput = Input.GetAxis("steer_left", "steer_right");

        if (Input.IsActionJustPressed("sail_raise"))
            _ship.RaiseSail();
        if (Input.IsActionJustPressed("sail_lower"))
            _ship.LowerSail();

        if (_cannons == null)
            return;
        if (Input.IsActionJustPressed("fire_port"))
            _cannons.Fire(BroadsideSide.Port);
        if (Input.IsActionJustPressed("fire_starboard"))
            _cannons.Fire(BroadsideSide.Starboard);
        if (Input.IsActionJustPressed("ammo_next"))
            _cannons.NextAmmo();
        if (Input.IsActionJustPressed("ammo_previous"))
            _cannons.PreviousAmmo();
    }
}
