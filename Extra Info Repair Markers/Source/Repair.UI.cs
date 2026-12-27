using System;

namespace ModSupport
{
    internal sealed partial class HudUI
    {
        private const int VisibilityRowCount = 3;
        private static readonly string[] VisibilityTags = new string[VisibilityRowCount]
        {
            "Panel.LineOfSight", "Panel.OnlySub", "Panel.Offscreen"
        };

        private void AddVisibilityRows(int y, int width)
        {
            AddToggle(y, VisibilityTags[0], settings.LineOfSightOnly, value => settings.LineOfSightOnly = value, width);
            AddToggle(y + PanelRowStep, VisibilityTags[1], settings.OnlyOnSubmarine, value => settings.OnlyOnSubmarine = value, width);
            AddToggle(y + 2 * PanelRowStep, VisibilityTags[2], settings.ShowOffscreenMarkers, value => settings.ShowOffscreenMarkers = value, width);
        }

        private static int NeighborInset(int gap) => 0;

        private int publishedWidth;

        partial void PublishWidth(int width)
        {
            if (publishedWidth == width) { return; }
            publishedWidth = width;
            AppDomain.CurrentDomain.SetData(RepairWidthKey, width > 0 ? (object)width : null);
        }
    }
}
