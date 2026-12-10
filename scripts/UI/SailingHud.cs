using Godot;
using Headwind.Combat;
using Headwind.Ships;
using Headwind.World;

namespace Headwind.UI;

/// <summary>
/// Placeholder sailing HUD: a wind compass plus a readout of speed, sail and point of
/// sail. It exists to make the wind system readable while tuning, not as final UI.
/// </summary>
public partial class SailingHud : Control
{
    [Export] public ShipController? Ship { get; set; }
    [Export] public WindSystem? Wind { get; set; }
    [Export] public Label? Readout { get; set; }
    [Export] public TimeAcceleration? Time { get; set; }
    [Export] public ShipCannons? Cannons { get; set; }
    [Export(PropertyHint.Range, "20,200,1")] public float CompassRadius { get; set; } = 60f;

    private const float MetresPerSecondToKnots = 1.943844f;

    private float _hitFlash;
    private float _lastHull = -1f;

    public override void _Process(double delta)
    {
        if (Ship == null)
            return;

        // Flash when our hull loses strength, so incoming fire is obvious.
        ShipCombat? own = Cannons?.Combat;
        if (own != null)
        {
            if (_lastHull >= 0f && own.Hull < _lastHull - 0.01f)
                _hitFlash = 1f;
            _lastHull = own.Hull;
        }
        _hitFlash = Mathf.Max(0f, _hitFlash - TimeAcceleration.Unscaled(delta) * 1.2f);

        if (Readout != null)
        {
            string sail = Ship.SailFraction switch
            {
                <= 0f => "Furled",
                < 1f => $"{Ship.SailFraction:P0}",
                _ => "Full",
            };
            float heading = Compass.FromVector(Ship.Forward);
            Readout.Text =
                $"Speed   {Ship.Speed * MetresPerSecondToKnots:0.0} kn\n" +
                $"Sails   {sail}  ({Ship.SailSetting + 1}/{Ship.SailSettings.Length})\n" +
                $"Heading {heading:000}°\n" +
                $"Wind    {PointOfSail(Ship.WindAngle01)}" +
                (Wind != null ? $"  from {Wind.FromDegrees:000}°  x{Wind.Strength:0.00}" : "") +
                TimeLine() +
                CombatLines();
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Ship == null)
            return;

        if (_hitFlash > 0f)
        {
            float a = _hitFlash;
            Color red = new(0.85f, 0.1f, 0.05f, 0.35f * a);
            float w = 26f;
            DrawRect(new Rect2(0f, 0f, Size.X, w), red);
            DrawRect(new Rect2(0f, Size.Y - w, Size.X, w), red);
            DrawRect(new Rect2(0f, 0f, w, Size.Y), red);
            DrawRect(new Rect2(Size.X - w, 0f, w, Size.Y), red);
            DrawString(ThemeDB.FallbackFont, new Vector2(Size.X * 0.5f - 70f, 70f), "TAKING FIRE",
                HorizontalAlignment.Left, -1, 26, new Color(1f, 0.85f, 0.8f, a));
        }

        Vector2 centre = new(CompassRadius + 24f, Size.Y - CompassRadius - 24f);
        DrawCircle(centre, CompassRadius, new Color(0f, 0f, 0f, 0.35f));
        DrawArc(centre, CompassRadius, 0f, Mathf.Tau, 48, new Color(1f, 1f, 1f, 0.6f), 2f);

        // Compass is ship-relative: the ship always points up.
        DrawArrow(centre, 0f, CompassRadius * 0.7f, new Color(0.95f, 0.8f, 0.45f), 4f);

        if (Wind != null)
        {
            float shipHeading = Compass.FromVector(Ship.Forward);
            float blowHeading = Compass.FromVector(Wind.BlowDirection);
            float rel = Mathf.DegToRad(blowHeading - shipHeading);
            DrawArrow(centre, rel, CompassRadius * 0.95f, new Color(0.55f, 0.85f, 1f), 3f);

            float northRel = Mathf.DegToRad(-shipHeading);
            Vector2 n = centre + new Vector2(Mathf.Sin(northRel), -Mathf.Cos(northRel)) * (CompassRadius + 12f);
            DrawString(ThemeDB.FallbackFont, n - new Vector2(5f, -5f), "N", HorizontalAlignment.Left, -1, 14);
        }
    }

    private void DrawArrow(Vector2 centre, float angle, float length, Color color, float width)
    {
        Vector2 dir = new(Mathf.Sin(angle), -Mathf.Cos(angle));
        Vector2 tail = centre - dir * length;
        Vector2 tip = centre + dir * length;
        DrawLine(tail, tip, color, width);
        Vector2 side = new(-dir.Y, dir.X);
        DrawLine(tip, tip - dir * 12f + side * 7f, color, width);
        DrawLine(tip, tip - dir * 12f - side * 7f, color, width);
    }

    private string CombatLines()
    {
        ShipCombat? combat = Cannons?.Combat;
        if (Cannons == null || combat == null)
            return "";
        if (combat.IsSinking)
            return "\n\nYOUR SHIP IS SINKING";
        return
            $"\n\nHull    {combat.HullFraction:P0}   Sails {combat.SailFraction:P0}   Crew {combat.Crew}" +
            $"\nAmmo    {Cannons.CurrentAmmo?.DisplayName ?? "-"}  ({Cannons.CurrentRange:0} m)" +
            $"\nPort    {Gun(BroadsideSide.Port)}   Starboard {Gun(BroadsideSide.Starboard)}";
    }

    private string Gun(BroadsideSide side)
    {
        float p = Cannons!.ReloadProgress(side);
        return p >= 1f ? "READY" : $"{p:P0}";
    }

    private string TimeLine()
    {
        if (Time == null)
            return "";
        float scale = TimeAcceleration.CurrentScale;
        if (Time.Requested && Time.Blocked)
            return "\nTime    x1  (land nearby)";
        return scale > 1.01f ? $"\nTime    x{scale:0.0}" : "";
    }

    private static string PointOfSail(float windAngle01) => windAngle01 switch
    {
        < 0.15f => "Running",
        < 0.40f => "Broad reach",
        < 0.60f => "Beam reach",
        < 0.85f => "Close-hauled",
        _ => "Into the wind",
    };
}
