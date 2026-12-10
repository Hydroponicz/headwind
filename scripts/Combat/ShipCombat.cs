using System.Collections.Generic;
using Godot;
using Headwind.Ships;
using Headwind.World;

namespace Headwind.Combat;

/// <summary>
/// A ship's fighting condition: hull, sails and crew.
/// - Hull at zero: the ship sinks.
/// - Torn sails: lower top speed.
/// - Lost crew: slower reloading (and, later, weaker boarding).
/// Must be a direct child named "Combat" of a ShipController.
/// </summary>
public partial class ShipCombat : Node
{
    public const string Group = "combat_ships";

    [Signal] public delegate void DamagedEventHandler();
    [Signal] public delegate void SunkEventHandler();
    [Signal] public delegate void StruckEventHandler();
    [Signal] public delegate void CapturedEventHandler();

    /// <summary>Ships on different teams fight each other. The player is team 0.</summary>
    [Export] public int Team { get; set; }
    [Export] public string DisplayName { get; set; } = "Sloop";

    [Export(PropertyHint.Range, "1,1000,1")] public float MaxHull { get; set; } = 100f;
    [Export(PropertyHint.Range, "1,1000,1")] public float MaxSails { get; set; } = 100f;
    [Export(PropertyHint.Range, "1,500,1")] public int MaxCrew { get; set; } = 60;

    /// <summary>Crew needed to work the guns at full speed. Fewer means slower reloading.</summary>
    [Export(PropertyHint.Range, "1,500,1")] public int CrewForFullGunnery { get; set; } = 36;

    /// <summary>Reload time multiplier with almost no crew left.</summary>
    [Export(PropertyHint.Range, "1,10,0.1")] public float WorstReloadMultiplier { get; set; } = 2.5f;

    /// <summary>Top speed multiplier with sails shot to pieces.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float WorstSailSpeed { get; set; } = 0.35f;

    [Export(PropertyHint.Range, "1,60,0.5,suffix:s")] public float SinkDuration { get; set; } = 12f;
    [Export] public bool RemoveWhenSunk { get; set; } = true;

    /// <summary>Stops the player speeding up time when this ship is near. Off for the player's own ship.</summary>
    [Export] public bool CreatesSlowZone { get; set; } = true;
    [Export(PropertyHint.Range, "50,2000,10,suffix:m")] public float SlowZoneRadius { get; set; } = 600f;

    /// <summary>Floating name and condition above the ship.</summary>
    [Export] public bool ShowStatusLabel { get; set; } = true;

    public float Hull { get; private set; }
    public float Sails { get; private set; }
    public int Crew => Mathf.CeilToInt(_crew);
    public bool IsSinking { get; private set; }
    public bool IsSunk { get; private set; }
    /// <summary>Has surrendered: stops fighting, heaves to, and can be boarded without a fight.</summary>
    public bool HasStruck { get; private set; }
    public bool IsCaptured { get; private set; }
    public bool CanFight => !IsSinking && !IsSunk && !HasStruck && !IsCaptured;

    /// <summary>Overall fighting strength, for surrender decisions: crew, weighted by hull.</summary>
    public float Strength => _crew * (0.4f + 0.6f * HullFraction);

    public float HullFraction => Hull / MaxHull;
    public float SailFraction => Sails / MaxSails;

    public float ReloadMultiplier =>
        Mathf.Lerp(WorstReloadMultiplier, 1f, Mathf.Clamp(_crew / Mathf.Max(1, CrewForFullGunnery), 0f, 1f));

    public ShipController Ship { get; private set; } = null!;

    private float _crew;
    private MeshInstance3D? _flag;
    private float _sinkTime;
    private Area3D? _slowZone;
    private Label3D? _label;
    private uint _shipLayer;

    public static ShipCombat? Of(Node? node) => node?.GetNodeOrNull<ShipCombat>("Combat");

    /// <summary>Every ship that can still fight, on any team.</summary>
    public static IEnumerable<ShipCombat> AllActive(SceneTree tree)
    {
        foreach (Node node in tree.GetNodesInGroup(Group))
        {
            if (node is ShipCombat c && c.CanFight)
                yield return c;
        }
    }

    public bool IsHostileTo(ShipCombat other) => other != this && other.Team != Team;

    public override void _Ready()
    {
        Ship = GetParent<ShipController>();
        _shipLayer = Ship.CollisionLayer;
        AddToGroup(Group);
        Restore();

        if (CreatesSlowZone)
        {
            _slowZone = new Area3D { Name = "SlowZone", Monitorable = false, CollisionLayer = 0, CollisionMask = PhysicsLayers.Ships };
            _slowZone.AddToGroup(TimeAcceleration.SlowZoneGroup);
            _slowZone.AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = SlowZoneRadius } });
            Ship.CallDeferred(Node.MethodName.AddChild, _slowZone);
        }

        if (ShowStatusLabel)
        {
            _label = new Label3D
            {
                Name = "StatusLabel",
                Position = new Vector3(0f, 24f, 0f),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                NoDepthTest = true,
                FixedSize = true,
                PixelSize = 0.0012f,
                FontSize = 22,
                OutlineSize = 8,
            };
            Ship.CallDeferred(Node.MethodName.AddChild, _label);
        }
    }

    /// <summary>Back to full strength and afloat (used for respawning).</summary>
    public void Restore()
    {
        Hull = MaxHull;
        Sails = MaxSails;
        _crew = MaxCrew;
        IsSinking = false;
        IsSunk = false;
        HasStruck = false;
        IsCaptured = false;
        _sinkTime = 0f;
        _flag?.QueueFree();
        _flag = null;
        if (Ship != null)
        {
            Ship.Disabled = false;
            Ship.SinkProgress = 0f;
            Ship.CollisionLayer = _shipLayer;
        }
        if (_slowZone != null)
            _slowZone.Monitoring = true;
    }

    public void TakeHit(AmmoType ammo, Vector3 worldPoint)
    {
        if (!CanFight)
            return;

        float Vary() => 1f + (float)GD.RandRange(-ammo.DamageVariation, ammo.DamageVariation);
        Hull = Mathf.Max(0f, Hull - ammo.HullDamage * Vary());
        Sails = Mathf.Max(0f, Sails - ammo.SailDamage * Vary());
        _crew = Mathf.Max(0f, _crew - ammo.CrewDamage * Vary());

        CombatEffects.Splinters(this, worldPoint);
        EmitSignal(SignalName.Damaged);

        if (Hull <= 0f)
            StartSinking();
    }

    /// <summary>Set crew directly (boarding casualties).</summary>
    public void SetCrew(float crew) => _crew = Mathf.Clamp(crew, 0f, MaxCrew);

    /// <summary>Surrender: stop fighting, take in sail, show a white flag.</summary>
    public void StrikeColours()
    {
        if (HasStruck || IsSinking || IsSunk)
            return;
        HasStruck = true;
        Ship.Disabled = true;
        while (Ship.SailSetting > 0)
            Ship.LowerSail();
        if (Ship.Hull != null)
        {
            _flag = new MeshInstance3D
            {
                Name = "WhiteFlag",
                Mesh = new BoxMesh { Size = new Vector3(0.1f, 2.2f, 3.2f), Material = new StandardMaterial3D { AlbedoColor = Colors.White, Roughness = 1f } },
                Position = new Vector3(0f, 19.5f, 2.5f + 1.6f),
            };
            Ship.Hull.AddChild(_flag);
        }
        EmitSignal(SignalName.Struck);
    }

    /// <summary>Taken by boarding (or boarded after striking).</summary>
    public void Capture()
    {
        if (IsCaptured)
            return;
        HasStruck = true;
        IsCaptured = true;
        Ship.Disabled = true;
        EmitSignal(SignalName.Captured);
    }

    private void StartSinking()
    {
        IsSinking = true;
        Ship.Disabled = true;
        if (_slowZone != null)
            _slowZone.Monitoring = false;
    }

    public override void _PhysicsProcess(double delta)
    {
        Ship.SpeedMultiplier = Mathf.Lerp(WorstSailSpeed, 1f, SailFraction);

        if (!IsSinking || IsSunk)
            return;

        _sinkTime += (float)delta;
        Ship.SinkProgress = _sinkTime / SinkDuration;
        // Halfway under, it no longer blocks other ships or shot.
        if (Ship.SinkProgress > 0.5f)
            Ship.CollisionLayer = 0;

        if (_sinkTime >= SinkDuration)
        {
            IsSinking = false;
            IsSunk = true;
            EmitSignal(SignalName.Sunk);
            if (RemoveWhenSunk)
                Ship.QueueFree();
        }
    }

    public override void _Process(double delta)
    {
        if (_label == null)
            return;

        _label.Visible = !IsSunk;
        _label.Modulate = IsSinking ? new Color(1f, 0.5f, 0.4f) : HasStruck ? new Color(0.85f, 0.95f, 1f) : Colors.White;
        _label.Text = IsSinking ? $"{DisplayName}\nSinking"
            : IsCaptured ? $"{DisplayName}\nCaptured"
            : HasStruck ? $"{DisplayName}\nStruck her colours\nBoard to take her"
            : $"{DisplayName}\nHull {Bar(HullFraction)}\nSails {Bar(SailFraction)}\nCrew {Crew}";
    }

    private static string Bar(float fraction)
    {
        int filled = Mathf.RoundToInt(Mathf.Clamp(fraction, 0f, 1f) * 10f);
        return new string('|', filled) + new string('.', 10 - filled);
    }
}
