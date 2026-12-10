using System.Collections.Generic;
using Godot;
using Headwind.Combat;

namespace Headwind.Boarding;

public enum FighterRole
{
    Crew,
    Captain,
}

/// <summary>
/// One person in a boarding fight: the player's captain, a crewman, or the enemy captain.
/// Something else drives it (PlayerFighterInput or FighterAI) by setting MoveInput /
/// FaceDirection and calling the Request methods.
///
/// Moves:
/// - Light attack: quick, chains up to 3 hits; the third hits harder.
/// - Heavy attack: slow wind-up, big damage, breaks blocks, knocks back.
/// - Block (hold): stops most of a light hit from the front; a heavy hit breaks it.
/// - Dodge: short dash, untouchable while dashing.
/// Captains aren't flinched by light hits, so a swarm can't lock them down.
/// Grey-box: built from primitives, animated procedurally.
/// </summary>
public partial class Fighter : CharacterBody3D
{
    public const string Group = "fighters";

    [Signal] public delegate void DiedEventHandler(Fighter fighter);

    public enum State
    {
        Free,
        Windup,
        Recover,
        Blocking,
        Dodging,
        Staggered,
        Dead,
    }

    // ---- Set before adding to the tree ----
    public int Team { get; set; }
    public FighterRole Role { get; set; }
    public string DisplayName { get; set; } = "";
    public Color CoatColor { get; set; } = new(0.3f, 0.3f, 0.35f);
    public Color HatColor { get; set; } = new(0.1f, 0.1f, 0.1f);
    public float MaxHealth { get; set; } = 40f;
    public float MoveSpeed { get; set; } = 4.2f;
    public float DamageMultiplier { get; set; } = 1f;
    /// <summary>Floating name and health over captains (off for the player, who has the HUD bar).</summary>
    public bool ShowNameLabel { get; set; } = true;

    // ---- Tuning (shared defaults) ----
    public static float LightDamage = 14f;
    public static float ComboFinisherDamage = 22f;
    public static float HeavyDamage = 34f;
    public static float LightReach = 2.3f;
    public static float HeavyReach = 2.7f;
    public static float AttackArcDegrees = 70f;

    // ---- Driven by a controller each physics frame ----
    /// <summary>World-space move direction on the deck plane, length 0..1.</summary>
    public Vector3 MoveInput { get; set; }
    /// <summary>Direction to face when not moving freely (e.g. toward a target).</summary>
    public Vector3? FaceDirection { get; set; }
    /// <summary>Who this fighter is going after (AI bookkeeping).</summary>
    public Fighter? CurrentTarget { get; set; }

    // ---- State ----
    public float Health { get; private set; }
    public bool IsDead => CurrentState == State.Dead;
    public State CurrentState { get; private set; } = State.Free;
    public bool IsHeavyWindup => CurrentState == State.Windup && _heavy;
    public bool IsLightWindup => CurrentState == State.Windup && !_heavy;
    public Vector3 Facing => -GlobalBasis.Z with { Y = 0f };

    private float _timer;
    private bool _heavy;
    private int _combo;
    private bool _comboQueued;
    private bool _blockHeld;
    private float _dodgeCooldown;
    private Vector3 _dashVelocity;
    private Vector3 _knockback;
    private float _hitFlash;

    private Node3D _visual = null!;
    private Node3D _swordPivot = null!;
    private StandardMaterial3D _coat = null!;
    private Label3D? _nameLabel;
    private Vector3 _swordPose;
    private float _swingSweep;

    private static readonly Vector3 PoseIdle = new(-0.5f, -0.2f, 0f);
    private static readonly Vector3 PoseLightWindup = new(-0.3f, 1.3f, 0.4f);
    private static readonly Vector3 PoseLightStrike = new(-0.5f, -1.2f, -0.3f);
    private static readonly Vector3 PoseHeavyWindup = new(1.4f, 0.2f, 0f);
    private static readonly Vector3 PoseHeavyStrike = new(-1.3f, 0f, 0f);
    private static readonly Vector3 PoseBlock = new(0.1f, 0.2f, 1.45f);

    public override void _Ready()
    {
        AddToGroup(Group);
        Health = MaxHealth;
        CollisionLayer = PhysicsLayers.Characters;
        CollisionMask = PhysicsLayers.Characters | PhysicsLayers.Decks;
        FloorSnapLength = 0.4f;
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.On;
        BuildBody();
    }

    // ---------------- Commands ----------------

    public bool CanAct => CurrentState is State.Free or State.Blocking or State.Recover;

    public void RequestLight()
    {
        if (CurrentState == State.Recover && !_heavy && _combo < 3)
        {
            _comboQueued = true;
            return;
        }
        if (CurrentState is State.Free or State.Blocking)
        {
            _combo = 0;
            StartWindup(heavy: false);
        }
    }

    public void RequestHeavy()
    {
        if (CurrentState is State.Free or State.Blocking || (CurrentState == State.Recover && _timer < 0.15f))
            StartWindup(heavy: true);
    }

    public void SetBlock(bool held) => _blockHeld = held;

    public void RequestDodge()
    {
        if (_dodgeCooldown > 0f || !(CurrentState is State.Free or State.Blocking or State.Recover))
            return;
        Vector3 dir = MoveInput.LengthSquared() > 0.01f ? MoveInput.Normalized() : -Facing.Normalized();
        _dashVelocity = dir * 9f;
        CurrentState = State.Dodging;
        _timer = 0.32f;
        _dodgeCooldown = 0.75f;
    }

    private void StartWindup(bool heavy)
    {
        _heavy = heavy;
        CurrentState = State.Windup;
        _timer = heavy ? 0.55f : 0.17f;
        _comboQueued = false;
    }

    // ---------------- Being hit ----------------

    public void TakeHit(Fighter attacker, float damage, bool heavy)
    {
        if (IsDead || CurrentState == State.Dodging)
            return;

        Vector3 fromAttacker = (attacker.GlobalPosition - GlobalPosition) with { Y = 0f };
        bool frontal = Facing.AngleTo(fromAttacker) < Mathf.DegToRad(70f);
        Vector3 chest = GlobalPosition + Vector3.Up * 1.3f;

        if (CurrentState == State.Blocking && frontal)
        {
            if (!heavy)
            {
                Health -= damage * 0.1f;
                _knockback = -fromAttacker.Normalized() * 1.5f;
                CombatEffects.Sparks(this, chest + fromAttacker.Normalized() * 0.5f, blocked: true);
                return;
            }
            // Guard broken.
            damage *= 0.35f;
            Stagger(0.75f);
        }
        else if (heavy || Role == FighterRole.Crew)
        {
            Stagger(heavy ? 0.5f : 0.22f);
        }

        Health -= damage;
        _hitFlash = 1f;
        _knockback = -fromAttacker.Normalized() * (heavy ? 5.5f : 2f);
        CombatEffects.Sparks(this, chest, blocked: false);

        if (Health <= 0f)
            Die();
    }

    private void Stagger(float seconds)
    {
        CurrentState = State.Staggered;
        _timer = seconds;
        _comboQueued = false;
    }

    private void Die()
    {
        Health = 0f;
        CurrentState = State.Dead;
        CollisionLayer = 0;
        RemoveFromGroup(Group);
        if (_nameLabel != null)
            _nameLabel.Visible = false;
        EmitSignal(SignalName.Died, this);

        Tween tween = CreateTween();
        tween.TweenProperty(_visual, "rotation:x", -Mathf.Pi * 0.5f, 0.45f)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.TweenProperty(_visual, "position:y", -0.25f, 0.2f);
        tween.TweenInterval(5f);
        tween.TweenCallback(Callable.From(QueueFree));
    }

    // ---------------- Simulation ----------------

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _dodgeCooldown = Mathf.Max(0f, _dodgeCooldown - dt);
        _hitFlash = Mathf.Max(0f, _hitFlash - dt * 6f);

        Vector3 velocity = Velocity;
        if (!IsOnFloor())
            velocity.Y -= 20f * dt;
        else
            velocity.Y = Mathf.Min(velocity.Y, 0f);

        Vector3 horizontal = Vector3.Zero;
        if (!IsDead)
        {
            UpdateState(dt);
            horizontal = DesiredHorizontalVelocity();
            UpdateFacing(dt);
        }

        _knockback = _knockback.MoveToward(Vector3.Zero, 14f * dt);
        horizontal += _knockback;
        velocity.X = horizontal.X;
        velocity.Z = horizontal.Z;
        Velocity = velocity;
        MoveAndSlide();

        // Fell overboard.
        if (!IsDead && GlobalPosition.Y < -4f)
            Die();
    }

    private void UpdateState(float dt)
    {
        _timer -= dt;
        switch (CurrentState)
        {
            case State.Free:
                if (_blockHeld)
                    CurrentState = State.Blocking;
                break;
            case State.Blocking:
                if (!_blockHeld)
                    CurrentState = State.Free;
                break;
            case State.Windup:
                if (_timer <= 0f)
                {
                    Strike();
                    CurrentState = State.Recover;
                    _timer = _heavy ? 0.5f : 0.3f;
                    _swingSweep = 1f;
                }
                break;
            case State.Recover:
                if (_comboQueued && !_heavy && _timer < 0.2f)
                {
                    _combo++;
                    StartWindup(heavy: false);
                }
                else if (_timer <= 0f)
                {
                    CurrentState = _blockHeld ? State.Blocking : State.Free;
                    _combo = 0;
                }
                break;
            case State.Dodging:
            case State.Staggered:
                if (_timer <= 0f)
                    CurrentState = State.Free;
                break;
        }
    }

    private Vector3 DesiredHorizontalVelocity()
    {
        Vector3 move = MoveInput with { Y = 0f };
        if (move.LengthSquared() > 1f)
            move = move.Normalized();

        return CurrentState switch
        {
            State.Free => move * MoveSpeed,
            State.Blocking => move * MoveSpeed * 0.4f,
            State.Windup => move * MoveSpeed * 0.15f,
            // A short lunge just after the strike.
            State.Recover => Facing.Normalized() * (_swingSweep > 0.6f ? 2.5f : 0f) + move * MoveSpeed * 0.2f,
            State.Dodging => _dashVelocity,
            _ => Vector3.Zero,
        };
    }

    private void UpdateFacing(float dt)
    {
        Vector3 want;
        if (FaceDirection is { } face && face.LengthSquared() > 0.001f)
            want = face;
        else if (MoveInput.LengthSquared() > 0.01f)
            want = MoveInput;
        else
            return;

        want.Y = 0f;
        float turnSpeed = CurrentState switch
        {
            State.Windup => _heavy ? 3f : 10f,
            State.Dodging or State.Staggered => 0f,
            _ => 14f,
        };
        float targetYaw = Mathf.Atan2(-want.X, -want.Z);
        Rotation = Rotation with { Y = Mathf.LerpAngle(Rotation.Y, targetYaw, 1f - Mathf.Exp(-turnSpeed * dt)) };
    }

    private void Strike()
    {
        float reach = _heavy ? HeavyReach : LightReach;
        float damage = (_heavy ? HeavyDamage : _combo >= 2 ? ComboFinisherDamage : LightDamage) * DamageMultiplier;
        float halfArc = Mathf.DegToRad(AttackArcDegrees);
        Vector3 me = GlobalPosition;
        Vector3 facing = Facing;

        var hits = new List<Fighter>();
        foreach (Node node in GetTree().GetNodesInGroup(Group))
        {
            if (node is not Fighter other || other == this || other.Team == Team || other.IsDead)
                continue;
            Vector3 to = (other.GlobalPosition - me) with { Y = 0f };
            if (to.Length() <= reach && facing.AngleTo(to) <= halfArc && Mathf.Abs(other.GlobalPosition.Y - me.Y) < 1.5f)
                hits.Add(other);
        }
        foreach (Fighter f in hits)
            f.TakeHit(this, damage, _heavy);
    }

    // ---------------- Visuals ----------------

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (IsDead)
            return;

        Vector3 target = CurrentState switch
        {
            State.Windup => _heavy ? PoseHeavyWindup : PoseLightWindup,
            State.Recover => _heavy ? PoseHeavyStrike : PoseLightStrike,
            State.Blocking => PoseBlock,
            State.Staggered => new Vector3(0.6f, 0.4f, 0.6f),
            _ => PoseIdle,
        };
        float sharp = CurrentState == State.Recover && _swingSweep > 0.5f ? 40f : CurrentState == State.Windup && _heavy ? 6f : 16f;
        _swordPose = _swordPose.Lerp(target, 1f - Mathf.Exp(-sharp * dt));
        _swordPivot.Rotation = _swordPose;
        _swingSweep = Mathf.Max(0f, _swingSweep - dt * 4f);

        // Heavy wind-up glows so it can be read and dodged.
        Color baseColor = CoatColor;
        if (IsHeavyWindup)
            baseColor = baseColor.Lerp(new Color(1f, 0.75f, 0.2f), 0.5f + 0.3f * Mathf.Sin((float)Time.GetTicksMsec() * 0.03f));
        _coat.AlbedoColor = baseColor.Lerp(Colors.White, _hitFlash * 0.8f);

        // Lean during dodge.
        float lean = CurrentState == State.Dodging ? -0.35f : 0f;
        _visual.Rotation = _visual.Rotation with { X = Mathf.Lerp(_visual.Rotation.X, lean, 1f - Mathf.Exp(-12f * dt)) };

        if (_nameLabel != null)
            _nameLabel.Text = $"{DisplayName}\n{HealthBar()}";
    }

    private string HealthBar()
    {
        int filled = Mathf.CeilToInt(Mathf.Clamp(Health / MaxHealth, 0f, 1f) * 12f);
        return new string('|', filled) + new string('.', 12 - filled);
    }

    private void BuildBody()
    {
        float scale = Role == FighterRole.Captain ? 1.1f : 1f;
        AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.35f * scale, Height = 1.8f * scale },
            Position = new Vector3(0f, 0.9f * scale, 0f),
        });

        _visual = new Node3D { Name = "Visual", Scale = Vector3.One * scale };
        AddChild(_visual);

        _coat = new StandardMaterial3D { AlbedoColor = CoatColor, Roughness = 0.9f };
        var skin = new StandardMaterial3D { AlbedoColor = new Color(0.78f, 0.58f, 0.44f), Roughness = 0.9f };
        var hat = new StandardMaterial3D { AlbedoColor = HatColor, Roughness = 0.9f };
        var steel = new StandardMaterial3D { AlbedoColor = new Color(0.8f, 0.82f, 0.85f), Metallic = 0.8f, Roughness = 0.3f };
        var dark = new StandardMaterial3D { AlbedoColor = new Color(0.15f, 0.1f, 0.07f), Roughness = 1f };

        _visual.AddChild(new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.33f, Height = 1.35f, Material = _coat }, Position = new Vector3(0f, 0.9f, 0f) });
        _visual.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.2f, Height = 0.4f, Material = skin }, Position = new Vector3(0f, 1.72f, 0f) });
        // Face marker so facing reads clearly.
        _visual.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.22f, 0.05f, 0.05f), Material = dark }, Position = new Vector3(0f, 1.76f, -0.19f) });
        if (Role == FighterRole.Captain)
        {
            // Tricorn-ish hat.
            _visual.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.36f, BottomRadius = 0.36f, Height = 0.06f, Material = hat }, Position = new Vector3(0f, 1.9f, 0f) });
            _visual.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.2f, Height = 0.22f, Material = hat }, Position = new Vector3(0f, 2.0f, 0f) });
        }
        else
        {
            _visual.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.21f, Height = 0.22f, Material = hat }, Position = new Vector3(0f, 1.82f, 0f) });
        }

        _swordPivot = new Node3D { Name = "SwordArm", Position = new Vector3(0.38f, 1.25f, -0.05f) };
        _visual.AddChild(_swordPivot);
        _swordPivot.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.05f, 0.1f, 1.0f), Material = steel }, Position = new Vector3(0f, 0f, -0.6f) });
        _swordPivot.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.25f, 0.05f, 0.05f), Material = dark }, Position = new Vector3(0f, 0f, -0.1f) });
        _swordPose = PoseIdle;

        if (Role == FighterRole.Captain && ShowNameLabel)
        {
            _nameLabel = new Label3D
            {
                Position = new Vector3(0f, 2.55f, 0f),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                FixedSize = true,
                PixelSize = 0.0011f,
                FontSize = 22,
                OutlineSize = 8,
                NoDepthTest = true,
            };
            AddChild(_nameLabel);
        }
    }
}
