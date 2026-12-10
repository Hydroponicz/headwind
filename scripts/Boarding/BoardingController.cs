using System.Collections.Generic;
using Godot;
using Headwind.Cameras;
using Headwind.Combat;
using Headwind.Ships;

namespace Headwind.Boarding;

/// <summary>
/// Runs boarding from the player's ship (child node "Boarding").
///   1. Close to within BoardRange of an enemy at a similar speed, press Board.
///   2. Grapples fly; the enemy is hauled alongside over GrappleSeconds.
///   3. A struck ship is simply taken. Otherwise both crews fight across the two decks:
///      each fighter on deck stands for CrewPerFighter sailors, and the fallen are replaced
///      from below until a side runs out.
///   4. Drop their captain and she strikes (your crew leave him to you: the duel); lose your captain and
///      you're thrown back. Crew counts are written back to both ships either way.
/// All numbers are prototype defaults for tuning.
/// </summary>
public partial class BoardingController : Node
{
    public enum Phase { Idle, Grappling, Fighting, Ending }

    /// <summary>Team of the player's side in the current fight (for FighterAI).</summary>
    public static int PlayerTeam { get; private set; }

    [Export] public BoardingCamera? BoardingCamera { get; set; }
    [Export] public SailingCamera? SailingCamera { get; set; }

    [ExportGroup("Starting a boarding")]
    [Export(PropertyHint.Range, "10,100,1,suffix:m")] public float BoardRange { get; set; } = 40f;
    [Export(PropertyHint.Range, "0,10,0.1,suffix:m/s")] public float MaxRelativeSpeed { get; set; } = 4f;
    [Export(PropertyHint.Range, "0.5,10,0.1,suffix:s")] public float GrappleSeconds { get; set; } = 3f;
    /// <summary>Centre-to-centre distance once lashed together.</summary>
    [Export(PropertyHint.Range, "6,20,0.5,suffix:m")] public float LashedDistance { get; set; } = 9f;

    [ExportGroup("The fight")]
    [Export(PropertyHint.Range, "1,20,1")] public int CrewPerFighter { get; set; } = 5;
    [Export(PropertyHint.Range, "1,30,1")] public int MaxFightersOnDeck { get; set; } = 10;
    [Export(PropertyHint.Range, "0,10,0.1,suffix:s")] public float ReinforcementDelay { get; set; } = 1.5f;
    [Export] public float PlayerCaptainHealth { get; set; } = 220f;
    [Export] public float EnemyCaptainHealth { get; set; } = 160f;
    [Export] public float CrewHealth { get; set; } = 60f;
    [Export(PropertyHint.Range, "0,10,0.1,suffix:s")] public float EndingSeconds { get; set; } = 3f;

    public Phase CurrentPhase { get; private set; } = Phase.Idle;
    /// <summary>Text for the HUD prompt line ("" when nothing to say).</summary>
    public string Prompt { get; private set; } = "";
    /// <summary>Big centre message and how long it has left.</summary>
    public string Message { get; private set; } = "";
    public float MessageTime { get; private set; }

    public Fighter? PlayerCaptain { get; private set; }
    public Fighter? EnemyCaptain { get; private set; }
    public ShipCombat? Enemy { get; private set; }
    public int PlayerFightersLeft => _sides[0].OnDeck + _sides[0].Reserve;
    public int EnemyFightersLeft => _sides[1].OnDeck + _sides[1].Reserve;

    private ShipController _ship = null!;
    private ShipCombat _own = null!;
    private ShipCombat? _candidate;
    private float _phaseTime;
    private Transform3D _enemyFrom;
    private Transform3D _enemyTo;
    private float _side;
    private Node3D? _scene;
    private readonly List<MeshInstance3D> _ropes = new();
    private readonly Side[] _sides = { new(), new() };
    private bool _playerWon;
    private bool _duelAnnounced;

    private sealed class Side
    {
        public int Team;
        public int OnDeck;
        public int Reserve;
        public int Lost;
        public float Respawn;
    }

    public override void _Ready()
    {
        _ship = GetParent<ShipController>();
        _own = ShipCombat.Of(_ship)!;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _phaseTime += dt;
        MessageTime = Mathf.Max(0f, MessageTime - dt);

        switch (CurrentPhase)
        {
            case Phase.Idle: UpdateIdle(); break;
            case Phase.Grappling: UpdateGrapple(); break;
            case Phase.Fighting: UpdateFight(dt); break;
            case Phase.Ending:
                if (_phaseTime >= EndingSeconds)
                    Finish();
                break;
        }
        UpdateRopes();
    }

    // ---------------- 1. Approach ----------------

    private void UpdateIdle()
    {
        _candidate = null;
        Prompt = "";
        if (!_own.CanFight)
            return;

        float best = BoardRange;
        foreach (ShipCombat other in ShipCombat.AllActive(GetTree()))
        {
            if (!_own.IsHostileTo(other) || other.IsCaptured || other.IsSinking || other.IsSunk)
                continue;
            float d = other.Ship.GlobalPosition.DistanceTo(_ship.GlobalPosition);
            if (d < best)
            {
                best = d;
                _candidate = other;
            }
        }
        if (_candidate == null)
            return;

        float relative = (_ship.Forward * _ship.Speed - _candidate.Ship.Forward * _candidate.Ship.Speed).Length();
        if (relative > MaxRelativeSpeed)
        {
            Prompt = "Match her speed to board";
            return;
        }
        Prompt = _candidate.HasStruck ? "[F] Board and take her" : "[F] Board!";
        if (Input.IsActionJustPressed("board"))
            StartGrapple(_candidate);
    }

    /// <summary>Begin boarding a ship (also callable from tests).</summary>
    public void StartGrapple(ShipCombat enemy)
    {
        Enemy = enemy;
        Prompt = "";
        foreach (ShipController s in new[] { _ship, enemy.Ship })
        {
            s.Disabled = true;
            s.Halt();
            s.HoldPoseLevel = true;
        }

        _side = (enemy.Ship.GlobalPosition - _ship.GlobalPosition).Dot(_ship.Starboard) >= 0f ? 1f : -1f;
        _enemyFrom = enemy.Ship.GlobalTransform;
        _enemyTo = new Transform3D(_ship.GlobalBasis, _ship.GlobalPosition + _ship.Starboard * _side * LashedDistance);

        for (int i = 0; i < 3; i++)
        {
            var rope = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.05f, Height = 1f, RadialSegments = 5, Material = RopeMaterial },
                TopLevel = true,
            };
            AddChild(rope);
            _ropes.Add(rope);
        }

        ShowMessage(enemy.HasStruck ? "Grapples away! She offers no fight." : "Grapples away!", GrappleSeconds);
        SetPhase(Phase.Grappling);
    }

    // ---------------- 2. Grapple ----------------

    private void UpdateGrapple()
    {
        if (Enemy == null || !IsInstanceValid(Enemy))
        {
            Release();
            return;
        }
        _ship.Halt();
        float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp(_phaseTime / GrappleSeconds, 0f, 1f));
        Enemy.Ship.GlobalTransform = _enemyFrom.InterpolateWith(_enemyTo, t).Orthonormalized();
        Enemy.Ship.Halt();

        if (_phaseTime < GrappleSeconds)
            return;

        if (Enemy.HasStruck)
        {
            Enemy.Capture();
            _playerWon = true;
            ShowMessage($"{Enemy.DisplayName} is yours.", EndingSeconds);
            SetPhase(Phase.Ending);
        }
        else
        {
            StartFight();
        }
    }

    private static StandardMaterial3D? _ropeMaterial;
    private static StandardMaterial3D RopeMaterial =>
        _ropeMaterial ??= new StandardMaterial3D { AlbedoColor = new Color(0.45f, 0.36f, 0.22f), Roughness = 1f };

    private void UpdateRopes()
    {
        if (_ropes.Count == 0 || Enemy == null || !IsInstanceValid(Enemy))
            return;
        float flight = CurrentPhase == Phase.Grappling ? Mathf.Clamp(_phaseTime / 0.6f, 0f, 1f) : 1f;
        for (int i = 0; i < _ropes.Count; i++)
        {
            float along = (i - 1) * 5f;
            Vector3 a = _ship.GlobalPosition + Vector3.Up * 2.6f + _ship.Starboard * _side * 2.9f + _ship.Forward * along;
            Vector3 b = Enemy.Ship.GlobalPosition + Vector3.Up * 2.6f - Enemy.Ship.Starboard * _side * 2.9f + Enemy.Ship.Forward * along;
            b = a.Lerp(b, flight);
            Vector3 span = b - a;
            float length = Mathf.Max(span.Length(), 0.01f);
            Vector3 y = span / length;
            Vector3 x = Mathf.Abs(y.Dot(Vector3.Up)) > 0.99f ? Vector3.Right : y.Cross(Vector3.Up).Normalized();
            Vector3 z = x.Cross(y);
            _ropes[i].GlobalTransform = new Transform3D(new Basis(x, y * length, z), (a + b) * 0.5f);
        }
    }

    // ---------------- 3. Fight ----------------

    private void StartFight()
    {
        if (Enemy == null)
            return;
        PlayerTeam = _own.Team;
        _duelAnnounced = false;
        _sides[0] = new Side { Team = _own.Team };
        _sides[1] = new Side { Team = Enemy.Team };

        _scene = new Node3D { Name = "BoardingFight" };
        CombatEffects.WorldRoot(this).AddChild(_scene);
        BuildArena();

        // Captains first, then as many crew as fit; the rest wait below.
        PlayerCaptain = Spawn(0, FighterRole.Captain, "You", PlayerCaptainHealth, DeckPoint(0, 0f, 2f));
        PlayerCaptain.AddChild(new PlayerFighterInput { Name = "Input", Camera = BoardingCamera });
        EnemyCaptain = Spawn(1, FighterRole.Captain, "Their captain", EnemyCaptainHealth, DeckPoint(1, 0f, 2f));
        EnemyCaptain.AddChild(new FighterAI { Name = "AI" });

        for (int s = 0; s < 2; s++)
        {
            ShipCombat ship = s == 0 ? _own : Enemy;
            int total = Mathf.CeilToInt(ship.Crew / (float)CrewPerFighter);
            int onDeck = Mathf.Min(total, MaxFightersOnDeck);
            _sides[s].Reserve = total - onDeck;
            for (int i = 0; i < onDeck; i++)
                SpawnCrew(s, i);
        }

        if (BoardingCamera != null)
        {
            Camera3D? previous = GetViewport().GetCamera3D();
            Transform3D from = previous?.GlobalTransform ?? BoardingCamera.GlobalTransform;
            // Look across at the enemy deck from behind the player.
            float yaw = Mathf.RadToDeg(Mathf.Atan2(_ship.Starboard.X * -_side, _ship.Starboard.Z * -_side));
            BoardingCamera.Activate(PlayerCaptain, from, yaw);
        }
        if (SailingCamera != null)
            SailingCamera.ProcessMode = ProcessModeEnum.Disabled;

        ShowMessage("Boarders away! Cut down their captain!", 3f);
        SetPhase(Phase.Fighting);
    }

    private void UpdateFight(float dt)
    {
        for (int s = 0; s < 2; s++)
        {
            Side side = _sides[s];
            if (side.Reserve > 0 && side.OnDeck < MaxFightersOnDeck)
            {
                side.Respawn -= dt;
                if (side.Respawn <= 0f)
                {
                    side.Reserve--;
                    SpawnCrew(s, GD.RandRange(0, 9), fromBelow: true);
                    side.Respawn = ReinforcementDelay;
                }
            }
        }

        bool enemyCaptainDown = EnemyCaptain == null || EnemyCaptain.IsDead;
        bool playerDown = PlayerCaptain == null || PlayerCaptain.IsDead;

        if (playerDown)
        {
            _playerWon = false;
            ShowMessage("You're cut down! Your crew drag you back aboard.", EndingSeconds);
            EndFight();
        }
        else if (enemyCaptainDown)
        {
            _playerWon = true;
            ShowMessage("Their captain falls. She strikes her colours!", EndingSeconds);
            EndFight();
        }
        else if (!_duelAnnounced && _sides[1].OnDeck == 0 && _sides[1].Reserve == 0)
        {
            _duelAnnounced = true;
            ShowMessage("Their crew are beaten. Only the captain stands. Finish it!", 3f);
        }
    }

    private void EndFight()
    {
        // Stop everyone swinging while the result shows.
        foreach (Node node in GetTree().GetNodesInGroup(Fighter.Group))
        {
            if (node is not Fighter f)
                continue;
            f.GetNodeOrNull("AI")?.SetProcessMode(ProcessModeEnum.Disabled);
            f.GetNodeOrNull("Input")?.SetProcessMode(ProcessModeEnum.Disabled);
            f.MoveInput = Vector3.Zero;
            f.SetBlock(false);
            f.CurrentTarget = null;
        }

        if (Enemy != null)
        {
            _own.SetCrew(_own.Crew - _sides[0].Lost * CrewPerFighter);
            Enemy.SetCrew(Enemy.Crew - _sides[1].Lost * CrewPerFighter);
            if (_playerWon)
            {
                Enemy.StrikeColours();
                Enemy.Capture();
            }
        }
        SetPhase(Phase.Ending);
    }

    private Fighter Spawn(int side, FighterRole role, string name, float health, Vector3 at)
    {
        bool player = side == 0;
        var fighter = new Fighter
        {
            ShowNameLabel = !(player && role == FighterRole.Captain),
            Name = $"{(player ? "Ours" : "Theirs")}{role}",
            Team = _sides[side].Team,
            Role = role,
            DisplayName = name,
            MaxHealth = health,
            CoatColor = player ? new Color(0.16f, 0.24f, 0.45f) : new Color(0.55f, 0.16f, 0.12f),
            HatColor = role == FighterRole.Captain ? new Color(0.08f, 0.06f, 0.05f) : (player ? new Color(0.8f, 0.78f, 0.7f) : new Color(0.35f, 0.25f, 0.15f)),
            Position = at,
        };
        _scene!.AddChild(fighter);
        // Face the other deck.
        fighter.LookAt(at - _ship.Starboard * _side * (player ? -1f : 1f), Vector3.Up);
        fighter.ResetPhysicsInterpolation();
        fighter.Died += OnFighterDied;
        if (role == FighterRole.Crew)
            _sides[side].OnDeck++;
        return fighter;
    }

    private void SpawnCrew(int side, int index, bool fromBelow = false)
    {
        // Spread along the deck; reinforcements come up near the middle (the hatch).
        float along = fromBelow ? (float)GD.RandRange(-1.5, 1.5) : ((index % 5) - 2) * 2.6f + (float)GD.RandRange(-0.4, 0.4);
        float across = fromBelow ? 0f : (index < 5 ? 0.8f : -1.4f);
        Fighter f = Spawn(side, FighterRole.Crew, "", CrewHealth, DeckPoint(side, across, along));
        f.AddChild(new FighterAI { Name = "AI" });
        if (side == 0)
            f.AddToGroup("player_crew");
    }

    private void OnFighterDied(Fighter fighter)
    {
        if (fighter.Role != FighterRole.Crew)
            return;
        int s = fighter.Team == _sides[0].Team ? 0 : 1;
        _sides[s].OnDeck--;
        _sides[s].Lost++;
        if (_sides[s].Respawn <= 0f)
            _sides[s].Respawn = ReinforcementDelay;
    }

    /// <summary>
    /// A point on a deck in world space. side 0 = ours, 1 = theirs; across is metres toward
    /// the other ship from that deck's centreline, along is metres toward the bow.
    /// </summary>
    private Vector3 DeckPoint(int side, float across, float along)
    {
        Vector3 toEnemy = _ship.Starboard * _side;
        Vector3 centre = _ship.GlobalPosition + (side == 0 ? Vector3.Zero : toEnemy * LashedDistance);
        float sign = side == 0 ? 1f : -1f;
        return centre + toEnemy * across * sign + _ship.Forward * along + Vector3.Up * 2.1f;
    }

    // Deck top is at y = 2 on both hulls (see Sloop.tscn). One walkable slab spans both
    // decks and the gap, with low invisible walls so nobody walks off into the sea.
    private void BuildArena()
    {
        const float deckHalfBeam = 3f;
        const float length = 18f;
        float width = LashedDistance + deckHalfBeam * 2f;
        Vector3 toEnemy = _ship.Starboard * _side;
        Vector3 centre = _ship.GlobalPosition + toEnemy * (LashedDistance * 0.5f);
        var basis = new Basis(toEnemy, Vector3.Up, toEnemy.Cross(Vector3.Up)); // x across, z along the ships
        var body = new StaticBody3D
        {
            Name = "Arena",
            CollisionLayer = PhysicsLayers.Decks,
            CollisionMask = 0,
            Transform = new Transform3D(basis, centre),
        };
        _scene!.AddChild(body);

        void Box(Vector3 size, Vector3 pos)
        {
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = pos });
        }
        Box(new Vector3(width, 1f, length), new Vector3(0f, 1.5f, 0f));
        Box(new Vector3(width, 3f, 0.3f), new Vector3(0f, 3.5f, length * 0.5f));
        Box(new Vector3(width, 3f, 0.3f), new Vector3(0f, 3.5f, -length * 0.5f));
        Box(new Vector3(0.3f, 3f, length), new Vector3(width * 0.5f, 3.5f, 0f));
        Box(new Vector3(0.3f, 3f, length), new Vector3(-width * 0.5f, 3.5f, 0f));

        // Planks laid across the gap.
        var wood = new StandardMaterial3D { AlbedoColor = new Color(0.5f, 0.36f, 0.22f), Roughness = 0.9f };
        float gap = LashedDistance - deckHalfBeam * 2f + 1f;
        for (int i = -3; i <= 3; i++)
        {
            body.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(gap, 0.12f, 0.9f), Material = wood },
                Position = new Vector3(0f, 2.02f, i * 2.4f),
                Rotation = new Vector3(0f, 0f, (float)GD.RandRange(-0.03, 0.03)),
            });
        }
    }

    // ---------------- 4. Wrap up ----------------

    private void Finish()
    {
        if (_scene != null && IsInstanceValid(_scene))
            _scene.QueueFree();
        _scene = null;
        PlayerCaptain = EnemyCaptain = null;
        BoardingCamera?.Deactivate();
        if (SailingCamera != null)
        {
            SailingCamera.ProcessMode = ProcessModeEnum.Inherit;
            SailingCamera.Camera?.MakeCurrent();
        }
        Release();
    }

    private void Release()
    {
        foreach (MeshInstance3D rope in _ropes)
            rope.QueueFree();
        _ropes.Clear();

        _ship.Disabled = false;
        _ship.HoldPoseLevel = false;
        if (Enemy != null && IsInstanceValid(Enemy))
        {
            Enemy.Ship.HoldPoseLevel = false;
            if (!Enemy.HasStruck && !Enemy.IsSinking && !Enemy.IsSunk)
                Enemy.Ship.Disabled = false;
        }
        Enemy = null;
        SetPhase(Phase.Idle);
    }

    private void SetPhase(Phase phase)
    {
        CurrentPhase = phase;
        _phaseTime = 0f;
    }

    private void ShowMessage(string text, float seconds)
    {
        Message = text;
        MessageTime = seconds;
    }

    public override void _ExitTree()
    {
        if (_scene != null && IsInstanceValid(_scene))
            _scene.QueueFree();
    }
}
