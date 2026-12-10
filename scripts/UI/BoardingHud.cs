using Godot;
using Headwind.Boarding;

namespace Headwind.UI;

/// <summary>
/// Placeholder boarding HUD: the "board" prompt while sailing, a centre message for
/// grapples and results, and during the fight both captains' health and crew left.
/// </summary>
public partial class BoardingHud : Control
{
    [Export] public BoardingController? Boarding { get; set; }
    /// <summary>Hidden while the deck fight is on.</summary>
    [Export] public Control? SailingHud { get; set; }

    private Label _prompt = null!;
    private Label _message = null!;
    private Label _crew = null!;

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        _prompt = MakeLabel(28, new Vector2(0f, 0.72f));
        _message = MakeLabel(34, new Vector2(0f, 0.22f));
        _crew = MakeLabel(20, new Vector2(0f, 0.06f));
    }

    private Label MakeLabel(int size, Vector2 anchorY)
    {
        var label = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = anchorY.Y,
            AnchorBottom = anchorY.Y,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_outline_color", Colors.Black);
        label.AddThemeConstantOverride("outline_size", 8);
        AddChild(label);
        return label;
    }

    public override void _Process(double delta)
    {
        if (Boarding == null)
            return;
        _prompt.Text = Boarding.Prompt;
        _message.Text = Boarding.MessageTime > 0f ? Boarding.Message : "";
        _message.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(Boarding.MessageTime * 2f, 0f, 1f));

        bool fighting = Boarding.CurrentPhase is BoardingController.Phase.Fighting or BoardingController.Phase.Ending
                        && Boarding.PlayerCaptain != null;
        if (SailingHud != null)
            SailingHud.Visible = !fighting;
        _crew.Text = fighting
            ? $"Your boarders  {Boarding.PlayerFightersLeft}        vs        {Boarding.EnemyFightersLeft}  Their crew"
            : "";
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Boarding?.CurrentPhase is not (BoardingController.Phase.Fighting or BoardingController.Phase.Ending))
            return;
        Vector2 size = GetViewportRect().Size;
        DrawBar(Boarding.PlayerCaptain, new Vector2(40f, size.Y - 70f), "You", new Color(0.3f, 0.55f, 0.95f));
        DrawBar(Boarding.EnemyCaptain, new Vector2(size.X - 40f - 360f, size.Y - 70f), "Their captain", new Color(0.9f, 0.3f, 0.25f));
    }

    private void DrawBar(Fighter? fighter, Vector2 at, string name, Color color)
    {
        if (fighter == null || !IsInstanceValid(fighter))
            return;
        var rect = new Rect2(at, new Vector2(360f, 22f));
        DrawRect(rect.Grow(3f), new Color(0f, 0f, 0f, 0.6f));
        float fraction = Mathf.Clamp(fighter.Health / fighter.MaxHealth, 0f, 1f);
        DrawRect(new Rect2(at, new Vector2(360f * fraction, 22f)), color);
        Font font = ThemeDB.FallbackFont;
        DrawString(font, at + new Vector2(0f, -8f), name, fontSize: 18);
    }
}
