using Godot;
using Headwind.Cameras;

namespace Headwind.Boarding;

/// <summary>
/// The player's controls for their captain in a boarding fight. Movement is relative
/// to the camera. Attacks gently turn toward the nearest enemy in front (soft lock-on),
/// so swings land without fiddly aiming.
/// </summary>
public partial class PlayerFighterInput : Node
{
    public const string PlayerGroup = "player_fighter";

    public BoardingCamera? Camera { get; set; }

    private Fighter _me = null!;

    public override void _Ready()
    {
        _me = GetParent<Fighter>();
        _me.AddToGroup(PlayerGroup);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_me.IsDead)
            return;

        Vector2 stick = Input.GetVector("move_left", "move_right", "move_forward", "move_back");
        Basis view = Camera?.FlatBasis ?? Basis.Identity;
        Vector3 move = view * new Vector3(stick.X, 0f, stick.Y);
        _me.MoveInput = move;

        bool attacking = Input.IsActionJustPressed("melee_light") || Input.IsActionJustPressed("melee_heavy");
        Fighter? lockOn = NearestEnemyInFront(move.LengthSquared() > 0.01f ? move : -view.Z);
        _me.FaceDirection = lockOn != null && (attacking || _me.CurrentState is Fighter.State.Windup or Fighter.State.Blocking)
            ? (lockOn.GlobalPosition - _me.GlobalPosition) with { Y = 0f }
            : null;

        _me.SetBlock(Input.IsActionPressed("melee_block"));
        if (Input.IsActionJustPressed("melee_light"))
            _me.RequestLight();
        if (Input.IsActionJustPressed("melee_heavy"))
            _me.RequestHeavy();
        if (Input.IsActionJustPressed("melee_dodge"))
            _me.RequestDodge();
    }

    private Fighter? NearestEnemyInFront(Vector3 forward)
    {
        Fighter? best = null;
        float bestDistance = 3.5f;
        foreach (Node node in GetTree().GetNodesInGroup(Fighter.Group))
        {
            if (node is not Fighter f || f.Team == _me.Team || f.IsDead)
                continue;
            Vector3 to = (f.GlobalPosition - _me.GlobalPosition) with { Y = 0f };
            float d = to.Length();
            if (d < bestDistance && (forward.LengthSquared() < 0.001f || forward.AngleTo(to) < Mathf.DegToRad(80f)))
            {
                best = f;
                bestDistance = d;
            }
        }
        return best;
    }
}
