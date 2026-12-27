using System;
using System.Globalization;
using System.IO;
using System.Xml.Linq;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace ModSupport
{
    internal sealed partial class HudSettings
    {
        public bool HotkeyMode { get; private set; }
        public bool Visible { get; set; } = true;
        public bool OnlyOnSubmarine { get; set; }
        public Keys ShowKey { get; set; } = Keys.LeftAlt;
        public Vector2? ToolbarAnchor { get; set; }

        // Holding the key only overrides visibility while this mode is active.
        public void SetHotkeyMode(bool enabled) => HotkeyMode = enabled;

        public static HudSettings Load()
        {
            try
            {
                string playerConfig = Path.GetFullPath(GameSettings.PlayerConfigPath);
                string legacy = Path.Combine(Path.GetDirectoryName(playerConfig), RootName, "settings.xml");
                return Load(Path.Combine(NativeSettings.SaveFolder, "Hud.xml"), legacy);
            }
            catch (Exception ex)
            {
                NativeSettings.Log.AddWarning($"[{RootName}] Could not load HUD settings: {ex.Message}");
                return new HudSettings();
            }
        }

        private string savePath;

        internal static HudSettings Load(string path, string legacy)
        {
            var settings = new HudSettings { savePath = path };
            bool migrate = !File.Exists(path);
            if (migrate && !File.Exists(legacy)) { return settings; }

            XElement root = XElement.Load(migrate ? legacy : path);
            if (root.Name != RootName)
            {
                throw new FormatException($"Expected a {RootName} settings element.");
            }

            bool legacyEnabled = ReadBool(root, "modenabled", true);
            bool hasHotkeyMode = bool.TryParse((string)root.Attribute("hotkeymode"), out bool hotkeyMode);
            settings.Visible = (hasHotkeyMode || legacyEnabled) &&
                ReadBool(root, VisibilityAttribute, settings.Visible);
            settings.HotkeyMode = hasHotkeyMode ? hotkeyMode : legacyEnabled && !settings.Visible;
            settings.LoadOptions(root);
            settings.OnlyOnSubmarine = ReadBool(root, "onlyonsubmarine", settings.OnlyOnSubmarine);
            if (Enum.TryParse((string)root.Attribute("hotkeytoshow"), true, out Keys key) && IsBindable(key))
            {
                settings.ShowKey = key;
            }

            float x = ReadCoordinate(root, "anchorx");
            float y = ReadCoordinate(root, "anchory");
            if (IsAnchorCoordinate(x) && IsAnchorCoordinate(y))
            {
                settings.ToolbarAnchor = new Vector2(x, y);
            }

            if (migrate) { settings.Save(); }
            return settings;
        }

        public void Save()
        {
            string temporaryPath = null;
            try
            {
                string path = savePath ?? Path.Combine(NativeSettings.SaveFolder, "Hud.xml");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";

                var root = new XElement(RootName,
                    new XAttribute("anchorx", ToolbarAnchor?.X ?? -1f),
                    new XAttribute("anchory", ToolbarAnchor?.Y ?? -1f),
                    new XAttribute("hotkeymode", HotkeyMode),
                    new XAttribute(VisibilityAttribute, Visible),
                    new XAttribute("onlyonsubmarine", OnlyOnSubmarine),
                    new XAttribute("hotkeytoshow", ShowKey));

                SaveOptions(root);
                root.Save(temporaryPath);
                File.Move(temporaryPath, path, overwrite: true);
                temporaryPath = null;
            }
            catch (Exception ex)
            {
                NativeSettings.Log.ThrowError($"[{RootName}] Could not save settings: {ex.Message}");
            }
            finally
            {
                if (temporaryPath != null)
                {
                    try { File.Delete(temporaryPath); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        public static bool IsBindable(Keys key) =>
            key != Keys.None && key != Keys.Escape && Enum.IsDefined(key);

        private static bool ReadBool(XElement root, string name, bool fallback) =>
            bool.TryParse((string)root.Attribute(name), out bool value) ? value : fallback;

        private static float ReadCoordinate(XElement root, string name)
        {
            return float.TryParse((string)root.Attribute(name), NumberStyles.Float,
                CultureInfo.InvariantCulture, out float value) ? value : -1f;
        }

        private static bool IsAnchorCoordinate(float value) => value >= 0f && value <= 1f;
    }
}
