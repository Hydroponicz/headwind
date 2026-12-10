using Godot;

namespace Headwind.Boarding;

/// <summary>
/// Drives a computer-controlled Fighter in a boarding fight.
/// - The enemy captain seeks out the player's captain: that's the duel.
/// - The player's crew leave the enemy captain to the player and fight his crew.
/// - At most a couple of enemies press the player's captain at once, so the player
///   isn't simply swarmed.
/// Reacts to wind-ups with a chance to block (light) or dodge (heavy).
/// </summary>
public partial class FighterAI : Node
{
    /// <summary>How many fighters may attack one target at once (the player's captain uses PlayerCaptainAttackers).</summary>
    public static int AttackersPerTarget = 3;
    public static int PlayerCaptainAttackers = 2;

    private Fighter _me = null!;
    private float _retarget;
    private float _attackCooldown;
    private float _reactCooldown;
    private float _blockTimer;
    private float _strafeTimer;
    private float _strafeSign = 1f;
    private int _comboLeft;

    public override void _Ready()
    {
        _me = GetParent<Fighter>();
        _attackCooldown = (float)GD.RandRange(0.4, 1.4);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_me.IsDead)
            return;
        float dt = (float)delta;
        _retarget -= dt;
        _attackCooldown -= dt;
        _reactCooldown -= dt;
        _strafeTimer -= dt;

        if (_me.CurrentTarget is not { } target || !IsInstanceValid(target) || target.IsDead || _retarget <= 0f)
        {
            _me.CurrentTarget = ChooseTarget();
            _retarget = (float)GD.RandRange(1.5, 3.0);
        }
        target = _me.CurrentTarget!;
        if (target == null)
        {
            _me.SetBlock(false);
            HoldRing();
            return;
        }

        Vector3 to = (target.GlobalPosition - _me.GlobalPosition) with { Y = 0f };
        float distance = to.Length();
        Vector3 dir = distance > 0.01f ? to / distance : Vector3.Forward;
        _me.FaceDirection = dir;

        // Blocking reaction runs out.
        if (_blockTimer > 0f)
        {
            _blockTimer -= dt;
            if (_blockTimer <= 0f)
                _me.SetBlock(false);
        }

        // React to the target winding up.
        if (_reactCooldown <= 0f && distance < 3.2f && target.CurrentState == Fighter.State.Windup)
        {
            _reactCooldown = 0.7f;
            float roll = GD.Randf();
            bool captain = _me.Role == FighterRole.Captain;
            if (target.IsHeavyWindup && roll < (captain ? 0.55f : 0.3f))
            {
                _me.MoveInput = (-dir + dir.Cross(Vector3.Up) * _strafeSign).Normalized();
                _me.RequestDodge();
            }
            else if (target.IsLightWindup && roll < (captain ? 0.45f : 0.25f))
            {
                _me.SetBlock(true);
                _blockTimer = 0.55f;
            }
        }

        // Movement: close to striking distance, circle a little once there, keep off allies.
        const float idealRange = 1.8f;
        Vector3 move;
        if (distance > idealRange + 0.4f)
            move = dir;
        else if (distance < idealRange - 0.6f)
            move = -dir * 0.6f;
        else
        {
            if (_strafeTimer <= 0f)
            {
                _strafeTimer = (float)GD.RandRange(0.8, 2.0);
                _strafeSign = GD.Randf() < 0.5f ? -1f : 1f;
            }
            move = dir.Cross(Vector3.Up) * _strafeSign * 0.35f;
        }
        move += Separation();
        _me.MoveInput = move.LengthSquared() > 1f ? move.Normalized() : move;

        // Attack.
        if (distance < 2.4f && _blockTimer <= 0f)
        {
            if (_comboLeft > 0 && _me.CurrentState == Fighter.State.Recover)
            {
                _me.RequestLight();
                _comboLeft--;
            }
            else if (_attackCooldown <= 0f && _me.CanAct)
            {
                bool captain = _me.Role == FighterRole.Captain;
                if (GD.Randf() < (captain ? 0.3f : 0.2f))
                    _me.RequestHeavy();
                else
                {
                    _me.RequestLight();
                    _comboLeft = GD.Randf() < (captain ? 0.6f : 0.35f) ? (int)GD.RandRange(1, 2) : 0;
                }
                _attackCooldown = captain ? (float)GD.RandRange(0.7, 1.4) : (float)GD.RandRange(1.0, 2.2);
            }
        }
    }

    private Fighter? ChooseTarget()
    {
        Fighter? best = null;
        float bestScore = float.MaxValue;
        foreach (Node node in GetTree().GetNodesInGroup(Fighter.Group))
        {
            if (node is not Fighter other || other.Team == _me.Team || other.IsDead)
                continue;

            float score = _me.GlobalPosition.DistanceTo(other.GlobalPosition);
            bool otherIsPlayer = other.IsInGroup(PlayerFighterInput.PlayerGroup);

            if (_me.Role == FighterRole.Captain && otherIsPlayer)
                score -= 12f; // the duel
            // Our crew leave their captain to the player: that's the duel.
            if (_me.Team == BoardingController.PlayerTeam && _me.Role == FighterRole.Crew && other.Role == FighterRole.Captain)
                continue;

            int limit = otherIsPlayer ? PlayerCaptainAttackers : AttackersPerTarget;
            int attackers = AttackersOn(other);
            if (attackers >= limit && other != _me.CurrentTarget)
                score += 30f;
            score += attackers * 1.5f;

            if (score < bestScore)
            {
                bestScore = score;
                best = other;
            }
        }
        return best;
    }

    /// <summary>Nothing left to fight: our crew stand round the duel and watch.</summary>
    private void HoldRing()
    {
        Fighter? captain = null;
        foreach (Node node in GetTree().GetNodesInGroup(Fighter.Group))
        {
            if (node is Fighter f && f.Team != _me.Team && f.Role == FighterRole.Captain)
                captain = f;
        }
        if (captain == null)
        {
            _me.MoveInput = Vector3.Zero;
            return;
        }
        Vector3 to = (captain.GlobalPosition - _me.GlobalPosition) with { Y = 0f };
        float distance = to.Length();
        Vector3 dir = distance > 0.01f ? to / distance : Vector3.Forward;
        _me.FaceDirection = dir;
        const float ring = 4.5f;
        Vector3 move = distance > ring + 0.5f ? dir : distance < ring - 0.5f ? -dir : Vector3.Zero;
        move += Separation();
        _me.MoveInput = move.LengthSquared() > 1f ? move.Normalized() : move;
    }

    private int AttackersOn(Fighter target)
    {
        int count = 0;
        foreach (Node node in GetTree().GetNodesInGroup(Fighter.Group))
        {
            if (node is Fighter f && f != _me && !f.IsDead && f.Team == _me.Team && f.CurrentTarget == target)
                count++;
        }
        return count;
    }

    private Vector3 Separation()
    {
        Vector3 push = Vector3.Zero;
        foreach (Node node in GetTree().GetNodesInGroup(Fighter.Group))
        {
            if (node is not Fighter f || f == _me || f.IsDead || f.Team != _me.Team)
                continue;
            Vector3 away = (_me.GlobalPosition - f.GlobalPosition) with { Y = 0f };
            float d = away.Length();
            if (d > 0.01f && d < 1.4f)
                push += away / d * (1.4f - d);
        }
        return push * 0.8f;
    }
}
