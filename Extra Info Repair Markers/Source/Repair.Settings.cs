using System.Xml.Linq;

namespace ModSupport
{
    internal sealed partial class HudSettings
    {
        internal const string RootName = "MoreInfoRepair";
        private const string VisibilityAttribute = "markersvisible";
        public bool LineOfSightOnly { get; set; } = true;
        public bool ShowOffscreenMarkers { get; set; } = true;

        private void LoadOptions(XElement root)
        {
            LineOfSightOnly = ReadBool(root, "honestmode", LineOfSightOnly);
            ShowOffscreenMarkers = ReadBool(root, "showoffscreenmarkers", ShowOffscreenMarkers);
        }

        private void SaveOptions(XElement root)
        {
            root.SetAttributeValue("honestmode", LineOfSightOnly);
            root.SetAttributeValue("showoffscreenmarkers", ShowOffscreenMarkers);
        }
    }
}
