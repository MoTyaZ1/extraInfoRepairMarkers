using Barotrauma;
using Microsoft.Xna.Framework;

namespace ModSupport
{
    internal sealed partial class HudUI
    {
        private static readonly Color LegacyBorder = new Color(255, 255, 255, 80);

        private void ApplyLegacyToolbarStyle(GUIButton gear)
        {
            toggleButton.TextColor = Accent;
            toggleButton.OutlineColor = LegacyBorder;

            gear.Color = new Color(38, 38, 38, 210);
            gear.HoverColor = new Color(65, 105, 125, 220);
            gear.PressedColor = gear.HoverColor;
            gear.OutlineColor = LegacyBorder;
        }

        private void ApplyLegacyButtonColors(ToolbarState state)
        {
            (Color color, Color hover) = state switch
            {
                ToolbarState.Enabled or ToolbarState.Hotkey => (new Color(30, 90, 50, 220), new Color(45, 120, 70, 240)),
                ToolbarState.Hidden => (new Color(90, 30, 30, 220), new Color(120, 45, 45, 240)),
                _ => (new Color(60, 60, 60, 220), new Color(80, 80, 80, 240))
            };
            toggleButton.Color = color;
            toggleButton.HoverColor = hover;
            toggleButton.PressedColor = hover;
        }
    }
}
