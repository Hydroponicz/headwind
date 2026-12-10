using Godot;
using Headwind.Ocean;
using Headwind.Ships;
using Headwind.World;

namespace Headwind.Combat;

/// <summary>
/// Sandbox only: keeps a few enemy ships around the player for combat testing,
/// replaces them when they sink, and puts the player back afloat after sinking.
/// Real encounters come from the world/encounter system later.
/// </summary>
public partial class CombatTestSpawner : Node
{
    [Export] public PackedScene? EnemyScene { get; set; }
    [Export] public ShipController? Player { get; set; }
    [Export] public OceanSurface? Ocean { get; set; }
    [Export] public WindSystem? Wind { get; set; }

    [Export(PropertyHint.Range, "0,10,1")] public int EnemyCount { get; set; } = 1;

    [ExportGroup("Enemy Strength")]
    /// <summary>Merchants carry fewer guns and men than a pirate sloop.</summary>
    [Export(PropertyHint.Range, "1,40,1")] public int EnemyGunsPerSide { get; set; } = 3;
    [Export(PropertyHint.Range, "1,500,1")] public int EnemyCrew { get; set; } = 30;
    [Export(PropertyHint.Range, "1,1000,1")] public float EnemyHull { get; set; } = 90f;
    /// <summary>Scatter of enemy shot in degrees (the player's is 1.2).</summary>
    [Export(PropertyHint.Range, "0,10,0.1,degrees")] public float EnemySpread { get; set; } = 2.2f;
    [ExportGroup("")]
    [Export(PropertyHint.Range, "100,3000,10,suffix:m")] public float SpawnDistance { get; set; } = 700f;
    [Export(PropertyHint.Range, "0,60,0.5,suffix:s")] public float RespawnDelay { get; set; } = 6f;
    /// <summary>How long a captured ship stays before it leaves and a new one spawns.</summary>
    [Export(PropertyHint.Range, "0,120,1,suffix:s")] public float PrizeLingerSeconds { get; set; } = 15f;
    /// <summary>Spawns stay in this direction from the player (compass), so they keep clear of Jamaica.</summary>
    [Export(PropertyHint.Range, "0,360,1,degrees")] public float SpawnBearing { get; set; } = 160f;

    private int _spawned;
    private Vector3 _playerStart;

    public override void _Ready()
    {
        if (Player != null)
        {
            _playerStart = Player.GlobalPosition;
            ShipCombat? combat = ShipCombat.Of(Player);
            if (combat != null)
                combat.Sunk += OnPlayerSunk;
        }
        for (int i = 0; i < EnemyCount; i++)
            CallDeferred(MethodName.SpawnEnemy);
    }

    private void SpawnEnemy()
    {
        if (EnemyScene == null || Player == null)
            return;

        var ship = EnemyScene.Instantiate<ShipController>();
        ship.Name = $"Enemy{++_spawned}";
        ship.Ocean = Ocean;
        ship.Wind = Wind;

        float bearing = SpawnBearing + (float)GD.RandRange(-50.0, 50.0);
        Vector3 at = Player.GlobalPosition + Compass.ToVector(bearing) * SpawnDistance;
        ship.Position = at with { Y = 0f };
        // Facing roughly toward the player.
        ship.Rotation = new Vector3(0f, Mathf.DegToRad(-(bearing + 180f + (float)GD.RandRange(-40.0, 40.0))), 0f);

        ShipCombat? combat = ShipCombat.Of(ship);
        if (combat != null)
        {
            combat.Team = 1;
            combat.DisplayName = $"Merchant sloop {_spawned}";
            combat.MaxCrew = EnemyCrew;
            combat.CrewForFullGunnery = Mathf.Max(1, EnemyCrew * 3 / 5);
            combat.MaxHull = EnemyHull;
        }
        ShipCannons? cannons = ship.GetNodeOrNull<ShipCannons>("Cannons");
        if (cannons != null)
        {
            cannons.GunsPerSide = EnemyGunsPerSide;
            cannons.Spread = EnemySpread;
        }
        ship.AddChild(new EnemyShipAI { Name = "AI" });
        DarkenSails(ship);

        GetParent().AddChild(ship);
        if (combat != null)
        {
            combat.Sunk += () => GetTree().CreateTimer(RespawnDelay).Timeout += SpawnEnemy;
            // A captured prize sails off with a prize crew after a while, and a new ship appears.
            combat.Captured += () => GetTree().CreateTimer(PrizeLingerSeconds).Timeout += () =>
            {
                if (IsInstanceValid(ship))
                    ship.QueueFree();
                SpawnEnemy();
            };
        }
    }

    private void OnPlayerSunk()
    {
        GetTree().CreateTimer(RespawnDelay).Timeout += () =>
        {
            if (Player == null)
                return;
            Player.GlobalPosition = _playerStart;
            Player.ResetPhysicsInterpolation();
            ShipCombat.Of(Player)?.Restore();
        };
    }

    private static void DarkenSails(ShipController ship)
    {
        if (ship.SailRig == null)
            return;
        var dark = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.2f, 0.18f), Roughness = 1f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        foreach (Node pivot in ship.SailRig.GetChildren())
        {
            foreach (Node child in pivot.GetChildren())
            {
                if (child is MeshInstance3D mesh)
                    mesh.MaterialOverride = dark;
            }
        }
    }
}
