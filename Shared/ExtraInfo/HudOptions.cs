using System;
using Barotrauma.Plugins;

namespace ModSupport
{
    // Registered once per plugin. HudSettings holds the separate in-round preferences.
    internal sealed class HudOptions
    {
        private readonly BooleanSetting distanceFade, visibilityFade;
        private readonly IntSetting radius, transparency;
        private readonly StringSetting buttonStyle, panelStyle, buttonSize;
        private readonly BooleanSetting enabled;

        internal HudOptions(string package, string prefix, int minRadius, int maxRadius, int defaultTransparency)
        {
            NativeSettings.Init(package);
            enabled = NativeSettings.Toggle("ModEnabled");
            distanceFade = NativeSettings.Toggle("DistanceFade");
            visibilityFade = NativeSettings.Toggle("VisibilityFade");
            buttonStyle = NativeSettings.Choice("HudButtonStyle", "New", "New", "Legacy", "Matte", "Outline");
            panelStyle = NativeSettings.Choice("HudPanelStyle", "New", "New", "Matte", "Outline", "Health");
            buttonSize = NativeSettings.Choice("HudButtonSize", "Normal", "Small", "Normal", "Large", "ExtraLarge");
            radius = NativeSettings.Number(prefix + "FadeRadius", 1000, minRadius, maxRadius, 50);
            transparency = NativeSettings.Number(prefix + "Transparency", defaultTransparency, 0, 100, 5);
            NativeSettings.ImportLegacy();
        }

        internal HudUI CreateUI(HudSettings settings) => new(settings, enabled, buttonStyle, panelStyle, buttonSize);
        internal bool DistanceFade => distanceFade.Value;
        internal bool VisibilityFade => visibilityFade.Value;
        internal float Radius => Math.Clamp(radius.Value, radius.Range.X, radius.Range.Y);
        internal float Opacity => (100 - Math.Clamp(transparency.Value, 0, 100)) / 100f;
    }
}
