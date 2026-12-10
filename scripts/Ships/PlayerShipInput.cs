using Godot;

namespace Headwind.Ships;

/// <summary>
/// Reads the player's controls and drives the parent ShipController.
/// AI ships get a different driver node instead of this one.
/// </summary>
public partial class PlayerShipInput : Node
{
    private ShipController? _ship;

    public override void _Ready() => _ship = GetParent() as ShipController;

    public override void _PhysicsProcess(double delta)
    {
        if (_ship == null)
            return;

        _ship.SteerInput = Input.GetAxis("steer_left", "steer_right");

        if (Input.IsActionJustPressed("sail_raise"))
            _ship.RaiseSail();
        if (Input.IsActionJustPressed("sail_lower"))
            _ship.LowerSail();
    }
}
