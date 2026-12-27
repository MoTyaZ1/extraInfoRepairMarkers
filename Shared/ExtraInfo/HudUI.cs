using System;
using System.Xml.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace ModSupport
{
    internal sealed partial class HudUI : IDisposable
    {
        private const string RepairWidthKey = "ExtraInfo.RepairMarkers.ToolbarWidth";
        private const string ActivePanelKey = "ExtraInfo.Hud.CloseActivePanel";
        private readonly Action closePanel;
        partial void PublishWidth(int width);
        private const int ToolbarWidth = 132;
        private const int ToolbarHeight = 26;
        private const int MinimumPanelWidth = 284;
        private Point layoutSize;
        private const int PanelInset = 8;
        private const int PanelRowHeight = 22;
        private const int PanelRowStep = 26;
        private const int PanelGap = 8;
        private const int PanelFooterGap = 10;
        private const int HotkeyRowY = 34;
        private const int FirstVisibilityRowY = HotkeyRowY + PanelRowStep;
        private const int PanelFooterY = FirstVisibilityRowY + (VisibilityRowCount - 1) * PanelRowStep + PanelRowHeight + PanelFooterGap;
        private const int PanelHeight = PanelFooterY + PanelGap + PanelRowStep + PanelInset;
        private const float CompactFontRatio = 0.88f;
        private const int PreferredMinimumLabelPixels = 12;
        private const float ToolbarButtonOpacity = 0.72f;
        private const float PanelButtonOpacity = 0.9f;
        private const float StandardButtonBrightness = 0.74f;

        private static readonly Color PanelSurface = new Color(0, 1, 0, 252);
        private static readonly Color Border = new Color(41, 54, 46);
        private static readonly Color PanelAccent = new Color(112, 134, 115);
        private static readonly Color SecondaryButtonHover = new Color(18, 27, 21);
        private static readonly Color SecondaryButtonPressed = new Color(11, 18, 13);
        private static readonly Color Ink = new Color(228, 215, 169);
        private static readonly Color MutedInk = new Color(154, 167, 152);
        private static readonly Color EnabledInk = new Color(119, 222, 130);
        private static readonly Color HiddenInk = new Color(249, 118, 118);
        private static readonly Color Accent = new Color(171, 192, 161);
        private static readonly Color Highlight = new Color(238, 205, 135);
        private static readonly FlatPalette MattePalette = new FlatPalette(
            new Color(23, 25, 27), new Color(63, 69, 75), new Color(232, 233, 235),
            new Color(33, 36, 39), new Color(47, 51, 55), new Color(27, 30, 33), OutlineButtons: false);
        private static readonly FlatPalette OutlinePalette = new FlatPalette(
            new Color(14, 18, 23), new Color(84, 99, 112), new Color(222, 232, 240),
            new Color(16, 21, 27), new Color(31, 41, 50), new Color(22, 30, 38), OutlineButtons: true);

        private sealed record FlatPalette(Color Surface, Color Border, Color Ink,
            Color Button, Color Hover, Color Pressed, bool OutlineButtons);

        private enum MoveMode { Off, Ready, Dragging }
        private enum InterfaceStyle { Standard, Legacy, Matte, Outline, Health }
        private enum ToolbarState { Enabled, Hidden, HotkeyReady, Hotkey, Move }

        private readonly HudSettings settings;
        private readonly BaseSetting<bool> modEnabled;
        private readonly BaseSetting<string> hudButtonStyle;
        private readonly BaseSetting<string> hudPanelStyle;
        private readonly BaseSetting<string> hudButtonSize;
        private GUIFont toolbarFont;
        private float toolbarTextScale;
        private LanguageIdentifier toolbarLabelLanguage;
        private InterfaceStyle toolbarStyle;
        private InterfaceStyle panelStyle;
        private GUIFrame toolbar;
        private GUIFrame panel;
        private GUIButton toggleButton;
        private GUIButton keyButton;
        private GUIFont compactFont;
        private int compactFontBaseSize;
        private float gameTextScale;
        private ToolbarState? toolbarState;
        private MoveMode moveMode;
        private bool capturingKey;
        private bool toggleButtonPressed;
        private Point dragStart;
        private Point dragOrigin;
        private Point dragPosition;
        private float scale;
        private float toolbarScale;
        private double escapeHandledAt = double.NaN;

        public HudUI(HudSettings settings, BaseSetting<bool> modEnabled, BaseSetting<string> hudButtonStyle,
            BaseSetting<string> hudPanelStyle, BaseSetting<string> hudButtonSize)
        {
            this.settings = settings;
            this.modEnabled = modEnabled;
            this.hudButtonStyle = hudButtonStyle;
            this.hudPanelStyle = hudPanelStyle;
            this.hudButtonSize = hudButtonSize;
            closePanel = ClosePanel;
        }

        public bool ModEnabled => modEnabled?.Value != false;
        public bool HotkeyMode => settings.HotkeyMode;
        public bool ShouldDraw =>
            CanUseHud && (settings.HotkeyMode ? IsShowKeyHeld : settings.Visible);

        private bool CanUseHud => ModEnabled && !GUI.DisableHUD && !GUI.InputBlockingMenuOpen;
        private GUIFont BodyFont => panelStyle == InterfaceStyle.Health ? GUIStyle.SmallFont : compactFont ?? GUIStyle.SmallFont;
        private Color PanelInk => panelStyle == InterfaceStyle.Health
            ? panel?.Style?.TextColor ?? GUIStyle.TextColorNormal.Value : GetFlatPalette(panelStyle)?.Ink ?? Ink;

        private static InterfaceStyle GetStyle(string value, bool panel) => value switch
        {
            "Legacy" when !panel => InterfaceStyle.Legacy,
            "Matte" => InterfaceStyle.Matte,
            "Outline" => InterfaceStyle.Outline,
            "Health" when panel => InterfaceStyle.Health,
            _ => InterfaceStyle.Standard
        };

        private static FlatPalette GetFlatPalette(InterfaceStyle style) => style switch
        {
            InterfaceStyle.Matte => MattePalette,
            InterfaceStyle.Outline => OutlinePalette,
            _ => null
        };

        private bool IsShowKeyHeld =>
            !capturingKey && moveMode == MoveMode.Off && GameMain.WindowActive &&
            GUI.KeyboardDispatcher?.Subscriber == null && PlayerInput.KeyDown(settings.ShowKey);

        private static readonly Identifier PeriscopeTag = "periscope".ToIdentifier();

        internal static bool IsUsingPeriscopeOrTurret(Character character)
        {
            if (character?.ViewTarget is Item target && target.GetComponent<Turret>() != null) { return true; }

            Item selected = character?.SelectedItem;
            return selected?.GetComponent<Controller>() is Controller controller &&
                controller.User == character && selected.HasTag(PeriscopeTag);
        }

        public void Register()
        {
            if (!CanUseHud || IsUsingPeriscopeOrTurret(Character.Controlled))
            {
                PublishWidth(0);
                if (toolbar != null) { toolbar.Visible = false; }
                ClosePanel();
                moveMode = MoveMode.Off;
                return;
            }

            RectTransform canvas = GUI.Canvas;
            Rectangle bounds = canvas.Rect;
            if (bounds.Width <= 0 || bounds.Height <= 0) { return; }

            float nextScale = Math.Min(Math.Clamp(GUI.Scale, 0.72f, 2.25f),
                Math.Min(bounds.Width / (MinimumPanelWidth + 16f), bounds.Height / (PanelHeight + 2 * PanelRowStep + PanelGap + 16f)));
            float nextToolbarScale = GetToolbarScale(bounds, hudButtonSize?.Value);
            float nextTextScale = GameSettings.CurrentConfig.Graphics.TextScale;
            float compactSize = GUIStyle.SmallFont.Size * CompactFontRatio / Math.Max(0.01f, nextTextScale);
            int nextFontBaseSize = Math.Max(8, (int)Math.Round(Math.Min(compactSize, 12f * nextScale)));
            InterfaceStyle nextToolbarStyle = GetStyle(hudButtonStyle?.Value, panel: false);
            InterfaceStyle nextPanelStyle = GetStyle(hudPanelStyle?.Value, panel: true);

            bool rebuildLayout = toolbar == null || toolbar.RectTransform.Parent != canvas || scale != nextScale || layoutSize != bounds.Size ||
                compactFontBaseSize != nextFontBaseSize || gameTextScale != nextTextScale ||
                toolbarLabelLanguage != GameSettings.CurrentConfig.Language;
            bool rebuildPanel = panel != null && (rebuildLayout || panelStyle != nextPanelStyle);
            if (rebuildLayout)
            {
                Dispose();
                scale = nextScale;
                layoutSize = bounds.Size;
                compactFontBaseSize = nextFontBaseSize;
                gameTextScale = nextTextScale;
                toolbarLabelLanguage = GameSettings.CurrentConfig.Language;
            }
            else if (toolbarScale != nextToolbarScale || toolbarStyle != nextToolbarStyle)
            {
                RemoveToolbar();
            }

            if (toolbar == null)
            {
                toolbarScale = nextToolbarScale;
                toolbarStyle = nextToolbarStyle;
                BuildToolbar(canvas);
            }
            panelStyle = nextPanelStyle;
            if (rebuildPanel)
            {
                ClosePanel();
                OpenPanel();
            }

            TryHandleEscape();
            if (!GameMain.WindowActive)
            {
                FinishKeyCapture();
                moveMode = MoveMode.Off;
            }

            toolbar.Visible = true;
            PublishWidth(toolbar.Rect.Width);
            toolbar.RectTransform.AbsoluteOffset = GetToolbarPosition(bounds);
            if (moveMode != MoveMode.Off)
            {
                UpdateMove(bounds);
                toolbar.RectTransform.AbsoluteOffset = GetToolbarPosition(bounds);
            }
            UpdateKeyCapture();
            RefreshToolbar();

            toolbar.AddToGUIUpdateList(order: 1);
            if (panel != null)
            {
                PositionPanel(bounds);
                panel.AddToGUIUpdateList(order: 1);
            }
        }

        public bool TryHandleEscape()
        {
            if (!ModEnabled || !PlayerInput.KeyHit(Keys.Escape)) { return false; }
            if (escapeHandledAt == Timing.TotalTime) { return true; }

            if (capturingKey) { FinishKeyCapture(); }
            else if (moveMode != MoveMode.Off) { moveMode = MoveMode.Off; }
            else if (panel != null) { ClosePanel(); }
            else { return false; }

            escapeHandledAt = Timing.TotalTime;
            return true;
        }

        public void Dispose()
        {
            ClosePanel();
            RemoveToolbar();
            if (compactFont?.Prefabs.ActivePrefab is GUIFontPrefab prefab)
            {
                compactFont.Prefabs.Remove(prefab);
            }
            compactFont = null;
            escapeHandledAt = double.NaN;
        }

        private void RemoveToolbar()
        {
            PublishWidth(0);
            RemoveFrame(ref toolbar);
            toolbarFont = null;
            toggleButton = null;
            toolbarState = null;
            moveMode = MoveMode.Off;
            toggleButtonPressed = false;
        }

        private static GUIFont CreateCompactFont(int size)
        {
            const string name = HudSettings.RootName + "CompactFont";
            if (GUIStyle.SmallFont.Prefabs.ActivePrefab?.ContentFile is not UIStyleFile styleFile)
            {
                return null;
            }

            var definition = new XElement(name,
                new XAttribute("file", "Content/Fonts/Exo2-SemiBold.otf"),
                new XAttribute("dynamicloading", true),
                new XElement("override",
                    new XAttribute("language", "Simplified Chinese,Korean"),
                    new XAttribute("file", "Content/Fonts/NotoSans/NotoSansCJKsc-Medium.otf"),
                    new XAttribute("dynamicloading", true),
                    new XAttribute("iscjk", true)),
                new XElement("override",
                    new XAttribute("language", "Traditional Chinese"),
                    new XAttribute("file", "Content/Fonts/NotoSans/NotoSansTC-Medium.otf"),
                    new XAttribute("dynamicloading", true),
                    new XAttribute("iscjk", true)),
                new XElement("override",
                    new XAttribute("language", "Japanese"),
                    new XAttribute("file", "Content/Fonts/NotoSans/NotoSansJP-Medium.otf"),
                    new XAttribute("dynamicloading", true),
                    new XAttribute("isjapanese", true)),
                new XElement("size", new XAttribute("size", size)));

            var font = new GUIFont(name);
            font.Prefabs.Add(new GUIFontPrefab(new ContentXElement(styleFile.ContentPackage, definition), styleFile),
                isOverride: false);
            return font;
        }

        private (GUIFont Font, float TextScale, int Width) MeasureToolbar(int canvasWidth)
        {
            // Pick an existing game font once. Changing fonts on a populated button can
            // make Barotrauma read a new dynamic glyph atlas back from the GPU.
            float baseSize = toolbarStyle == InterfaceStyle.Legacy
                ? GUIStyle.SmallFont.Size : (float)Math.Round(compactFontBaseSize * gameTextScale);
            float pixels = Math.Max(PreferredMinimumLabelPixels, (float)Math.Round(baseSize * toolbarScale / scale));
            GUIFont font = Math.Abs(GUIStyle.Font.Size - pixels) < Math.Abs(GUIStyle.SmallFont.Size - pixels)
                ? GUIStyle.Font : GUIStyle.SmallFont;
            float textScale = pixels / Math.Max(1f, font.Size);

            string prefix = toolbarStyle == InterfaceStyle.Legacy ? "Legacy." : "Hud.";
            bool uppercase = GetFlatPalette(toolbarStyle) == null; // GUIButtonSmallFreeScale
            float longest = 0f;
            foreach (string tag in new[] { prefix + "Enabled", prefix + "Hidden", "Hud.Hotkey", "Hud.Move", "Panel.Enable" })
            {
                LocalizedString caption = Text(tag);
                float labelWidth = font.MeasureString(uppercase ? caption.ToUpper() : caption).X;
                longest = Math.Max(longest, labelWidth * textScale);
            }
            int availableWidth = (int)((canvasWidth / 2f - Pixels(12, toolbarScale)) / toolbarScale);
            int width = Math.Clamp((int)Math.Ceiling(longest / toolbarScale) + 40, ToolbarHeight * 2,
                Math.Max(ToolbarHeight * 2, availableWidth));
            return (font, textScale, width);
        }

        private void BuildToolbar(RectTransform canvas)
        {
            (toolbarFont, toolbarTextScale, int width) = MeasureToolbar(canvas.Rect.Width);
            toolbar = new GUIFrame(new RectTransform(Size(width, ToolbarHeight, toolbarScale), canvas, isFixedSize: true),
                style: null, color: Color.Transparent)
            {
                CanBeFocused = false
            };

            float opacity = toolbarStyle == InterfaceStyle.Legacy ? 1f : ToolbarButtonOpacity;
            toggleButton = Button(toolbar.RectTransform, 2, 2, width - 30, 22, LocalizedString.EmptyString, opacity, toolbarScale);
            toggleButton.TextBlock.AutoScaleVertical = true;
            toggleButton.TextBlock.RoundToNearestPixel = true;
            toggleButton.TextBlock.OverflowClip = true;
            GUIButton gear = Button(toolbar.RectTransform, width - 24, 2, 22, 22, LocalizedString.EmptyString, opacity, toolbarScale);
            new GUIImage(new RectTransform(new Vector2(0.6f), gear.RectTransform, Anchor.Center),
                style: "GUIButtonSettings", scaleToFit: true) { CanBeFocused = false };
            if (toolbarStyle == InterfaceStyle.Legacy) { ApplyLegacyToolbarStyle(gear); }

            toggleButton.ToolTip = Text("Hud.ToggleTip");
            toggleButton.OnButtonDown = () => toggleButtonPressed = moveMode == MoveMode.Off;
            toggleButton.OnClicked = (_, _) =>
            {
                if (!toggleButtonPressed || moveMode != MoveMode.Off || settings.HotkeyMode) { return false; }
                toggleButtonPressed = false;
                settings.Visible = !settings.Visible;
                settings.Save();
                RefreshToolbar();
                return true;
            };

            gear.ToolTip = Text("Hud.SettingsTip");
            gear.OnClicked = (_, _) =>
            {
                if (moveMode != MoveMode.Off) { moveMode = MoveMode.Off; }
                else if (panel == null) { OpenPanel(); }
                else { ClosePanel(); }
                return true;
            };
        }

        private void RefreshToolbar()
        {
            ToolbarState state = ToolbarState.Hidden;
            if (moveMode != MoveMode.Off) { state = ToolbarState.Move; }
            else if (settings.HotkeyMode) { state = IsShowKeyHeld ? ToolbarState.Hotkey : ToolbarState.HotkeyReady; }
            else if (settings.Visible) { state = ToolbarState.Enabled; }

            if (state == toolbarState) { return; }

            toolbarState = state;
            LocalizedString label = state switch
            {
                ToolbarState.HotkeyReady => Text("Panel.Enable"),
                ToolbarState.Enabled when toolbarStyle == InterfaceStyle.Legacy => Text("Legacy.Enabled"),
                ToolbarState.Hidden when toolbarStyle == InterfaceStyle.Legacy => Text("Legacy.Hidden"),
                _ => Text("Hud." + state)
            };
            toggleButton.ToolTip = state switch
            {
                ToolbarState.Move => Text("Hud.MoveTip"),
                ToolbarState.HotkeyReady or ToolbarState.Hotkey => Text("Panel.EnableTip"),
                _ => Text("Hud.ToggleTip")
            };
            toggleButton.Text = label;
            // GUITextBlock resets the scale on text changes, then fits it to both axes.
            toggleButton.TextBlock.TextScale = toolbarTextScale;
            if (toolbarStyle == InterfaceStyle.Legacy)
            {
                ApplyLegacyButtonColors(state);
                return;
            }

            Color textColor = state switch
            {
                ToolbarState.Enabled => EnabledInk,
                ToolbarState.Hidden => HiddenInk,
                ToolbarState.Hotkey or ToolbarState.Move => Highlight,
                _ => MutedInk
            };
            toggleButton.TextColor = textColor;
            toggleButton.HoverTextColor = textColor;
            toggleButton.SelectedTextColor = textColor;
        }

        private void OpenPanel()
        {
            if (panelStyle != InterfaceStyle.Health) { compactFont ??= CreateCompactFont(compactFontBaseSize); }
            LocalizedString keyLabel = GetKeyLabel();
            LocalizedString pressKey = Text("Panel.PressKey");
            float keyTextWidth = Math.Max(BodyFont.MeasureString(keyLabel).X, BodyFont.MeasureString(pressKey).X);
            int Measure(string tag, GUIFont font) => (int)Math.Ceiling(font.MeasureString(Text(tag)).X / scale) + 2;
            int maxWidth = (int)(layoutSize.X / scale) - 2 * PanelInset;
            int keyWidth = Math.Clamp((int)Math.Ceiling(keyTextWidth / scale) + PanelGap + 2, 76, maxWidth / 2);
            int actionMinimum = Math.Max(Measure("Panel.Move", BodyFont), Measure("Panel.Reset", BodyFont)) + PanelGap;
            bool health = panelStyle == InterfaceStyle.Health;
            GUIFont titleFont = health ? GUIStyle.SubHeadingFont : GUIStyle.Font;
            LocalizedString title = Text("Panel.Title");
            int titleInset = health ? PanelRowHeight + PanelGap : 0;
            int titleWidth = health
                ? (int)Math.Ceiling(titleFont.MeasureString(title.Value.ToUpperInvariant()).X / scale) + 2
                : Measure("Panel.Title", titleFont);
            int desired = Math.Max(titleWidth + titleInset + PanelRowHeight + PanelGap,
                2 * actionMinimum + PanelGap);
            foreach (string tag in VisibilityTags)
            {
                desired = Math.Max(desired, Measure(tag, BodyFont) + PanelRowHeight + PanelGap);
            }
            desired = Math.Max(desired, Measure("Panel.Enable", BodyFont) + PanelRowHeight + 2 * PanelGap + keyWidth);
            int panelWidth = Math.Min(maxWidth, Math.Max(MinimumPanelWidth, desired + 2 * PanelInset));
            int contentWidth = panelWidth - 2 * PanelInset;
            bool stackActions = 2 * actionMinimum + PanelGap > contentWidth;
            int keyX = panelWidth - PanelInset - keyWidth;
            int inlineToggleWidth = contentWidth - keyWidth - PanelGap;
            int inlineTextWidth = Pixels(inlineToggleWidth) - Pixels(PanelRowHeight) - Pixels(PanelGap);
            LocalizedString hotkeyMode = Text("Panel.Enable");
            bool separateKeyRow = BodyFont.MeasureString(hotkeyMode).X > inlineTextWidth - 1;
            int keyRowOffset = separateKeyRow ? PanelRowStep : 0;
            int keyRowY = HotkeyRowY + keyRowOffset;

            FlatPalette palette = GetFlatPalette(panelStyle);
            Color panelBorder = palette?.Border ?? Border;
            var rect = new RectTransform(Size(panelWidth, PanelHeight + keyRowOffset + (stackActions ? PanelRowStep + PanelGap : 0)),
                toolbar.RectTransform.Parent, isFixedSize: true);
            panel = health
                ? new GUIFrame(rect, style: "GUIFrameListBox")
                : new GUIFrame(rect, style: null, color: palette?.Surface ?? PanelSurface)
                    { OutlineColor = panelBorder, OutlineThickness = 1f };

            switch (panelStyle)
            {
                case InterfaceStyle.Health:
                    panelBorder = panel.Color * 0.45f;
                    Frame(panel.RectTransform, PanelInset, 29, contentWidth, 1, panelBorder);
                    break;
                case InterfaceStyle.Matte:
                    Frame(panel.RectTransform, 1, 1, panelWidth - 2, 26, palette.Button);
                    break;
                case InterfaceStyle.Outline:
                    Frame(panel.RectTransform, PanelInset, 27, contentWidth, 1, panelBorder);
                    break;
                default:
                    Frame(panel.RectTransform, 1, 1, panelWidth - 2, 2, PanelAccent);
                    break;
            }
            Label(panel.RectTransform, PanelInset + titleInset, 4, contentWidth - titleInset - PanelRowHeight - PanelGap,
                PanelRowHeight, title, PanelInk, titleFont, centered: health);
            GUIButton close = Button(panel.RectTransform, panelWidth - PanelInset - PanelRowHeight, 4,
                PanelRowHeight, PanelRowHeight, "×");
            close.ToolTip = TextManager.Get("Close");
            close.OnClicked = (_, _) => { ClosePanel(); return true; };

            AddToggle(HotkeyRowY, "Panel.Enable", settings.HotkeyMode, settings.SetHotkeyMode,
                separateKeyRow ? contentWidth : inlineToggleWidth);
            if (separateKeyRow)
            {
                Label(panel.RectTransform, PanelInset + PanelRowHeight + PanelGap, keyRowY,
                    inlineToggleWidth - PanelRowHeight - PanelGap, PanelRowHeight, Text("Panel.Hotkey"), PanelInk, BodyFont);
            }
            keyButton = Button(panel.RectTransform, keyX, keyRowY, keyWidth, PanelRowHeight, keyLabel);
            keyButton.TextBlock.ForceUpperCase = ForceUpperCase.No;
            keyButton.ToolTip = Text("Panel.HotkeyTip");
            keyButton.OnClicked = (_, _) =>
            {
                if (capturingKey) { FinishKeyCapture(); }
                else
                {
                    capturingKey = true;
                    keyButton.Text = pressKey;
                }
                return true;
            };

            int visibilityY = FirstVisibilityRowY + keyRowOffset;
            AddVisibilityRows(visibilityY, contentWidth);

            int footerY = PanelFooterY + keyRowOffset;
            Frame(panel.RectTransform, PanelInset, footerY, contentWidth, 1, panelBorder);
            int actionWidth = stackActions ? contentWidth : (contentWidth - PanelGap) / 2;
            int actionY = footerY + PanelGap;
            GUIButton move = Button(panel.RectTransform, PanelInset, actionY, actionWidth, PanelRowStep,
                Text("Panel.Move"));
            move.ToolTip = Text("Hud.MoveTip");
            move.OnClicked = (_, _) =>
            {
                ClosePanel();
                toggleButtonPressed = false;
                moveMode = MoveMode.Ready;
                return true;
            };

            GUIButton reset = Button(panel.RectTransform, stackActions ? PanelInset : PanelInset + actionWidth + PanelGap,
                stackActions ? actionY + PanelRowStep + PanelGap : actionY,
                actionWidth, PanelRowStep, Text("Panel.Reset"), secondary: true);
            reset.OnClicked = (_, _) =>
            {
                settings.ToolbarAnchor = null;
                settings.Save();
                return true;
            };

            ClaimPanel();
        }

        // Each plugin has its own copy of HudUI. Share only a weak callback across assemblies.
        private void ClaimPanel()
        {
            var domain = AppDomain.CurrentDomain;
            if (domain.GetData(ActivePanelKey) is WeakReference<Action> active &&
                active.TryGetTarget(out var close) && close != closePanel)
            {
                close();
            }
            domain.SetData(ActivePanelKey, new WeakReference<Action>(closePanel));
        }

        private void AddToggle(int y, string tag, bool value, Action<bool> set, int width)
        {
            RectTransform transform = At(panel.RectTransform, PanelInset, y, width, PanelRowHeight);
            Point size = transform.NonScaledSize;
            var tick = new GUITickBox(transform, Text(tag), BodyFont)
            {
                Selected = value,
                TextColor = PanelInk,
                ToolTip = Text(tag + "Tip")
            };
            // Fit the stock checkbox into the compact settings row.
            tick.Box.RectTransform.MinSize = Point.Zero;
            tick.Box.RectTransform.MaxSize = new Point(size.Y, size.Y);
            transform.MinSize = Point.Zero;
            transform.MaxSize = size;
            transform.Resize(size);
            tick.TextBlock.Padding = new Vector4(Pixels(PanelGap), 0f, 0f, 0f);
            tick.ResizeBox();
            tick.TextBlock.AutoScaleHorizontal = true;
            tick.TextBlock.TextScale = 1f;
            tick.OnSelected = _ =>
            {
                set(tick.Selected);
                settings.Save();
                RefreshToolbar();
                return true;
            };
        }

        private void UpdateKeyCapture()
        {
            if (!capturingKey) { return; }
            if (GUI.KeyboardDispatcher?.Subscriber != null)
            {
                FinishKeyCapture();
                return;
            }

            foreach (Keys key in PlayerInput.GetKeyboardState.GetPressedKeys())
            {
                if (!HudSettings.IsBindable(key) || !PlayerInput.KeyHit(key)) { continue; }
                settings.ShowKey = key;
                settings.Save();
                FinishKeyCapture();
                return;
            }
        }

        private void FinishKeyCapture()
        {
            if (!capturingKey) { return; }
            capturingKey = false;
            if (keyButton != null) { keyButton.Text = GetKeyLabel(); }
        }

        private LocalizedString GetKeyLabel()
        {
            (string side, string name) = settings.ShowKey switch
            {
                Keys.LeftAlt => ("Left", "Alt"),
                Keys.RightAlt => ("Right", "Alt"),
                Keys.LeftControl => ("Left", "Ctrl"),
                Keys.RightControl => ("Right", "Ctrl"),
                Keys.LeftShift => ("Left", "Shift"),
                Keys.RightShift => ("Right", "Shift"),
                _ => (null, settings.ShowKey.ToString())
            };
            return side == null ? name :
                TextManager.GetWithVariable(HudSettings.RootName + ".Panel.Key" + side, "[key]", name);
        }

        private void UpdateMove(Rectangle bounds)
        {
            if (moveMode == MoveMode.Off) { return; }
            if (PlayerInput.SecondaryMouseButtonClicked())
            {
                moveMode = MoveMode.Off;
                return;
            }

            Point mouse = PlayerInput.MousePosition.ToPoint();
            if (moveMode == MoveMode.Ready)
            {
                if (PlayerInput.PrimaryMouseButtonDown() && toggleButton.Rect.Contains(mouse))
                {
                    dragStart = mouse;
                    dragOrigin = toolbar.RectTransform.AbsoluteOffset;
                    dragPosition = dragOrigin;
                    moveMode = MoveMode.Dragging;
                }
                return;
            }

            dragPosition = ClampToCanvas(dragOrigin + mouse - dragStart, toolbar.Rect.Size, bounds);
            if (!PlayerInput.PrimaryMouseButtonHeld())
            {
                moveMode = MoveMode.Off;
                if (dragPosition == dragOrigin) { return; }

                Point screenPosition = dragPosition + bounds.Location;
                settings.ToolbarAnchor = new Vector2(
                    screenPosition.X / (float)Math.Max(1, GameMain.GraphicsWidth),
                    screenPosition.Y / (float)Math.Max(1, GameMain.GraphicsHeight));
                settings.Save();
            }
        }

        private Point GetToolbarPosition(Rectangle bounds)
        {
            if (moveMode == MoveMode.Dragging) { return dragPosition; }
            Point size = toolbar.Rect.Size;
            Point position;
            if (settings.ToolbarAnchor is Vector2 anchor)
            {
                position = new Point((int)Math.Round(anchor.X * GameMain.GraphicsWidth),
                    (int)Math.Round(anchor.Y * GameMain.GraphicsHeight)) - bounds.Location;
            }
            else
            {
                float spacingScale = GetToolbarScale(bounds, null);
                int gap = Pixels(6, spacingScale);
                int rightInset = Pixels(8, spacingScale) + NeighborInset(gap);
                position = new Point(bounds.Width - size.X - rightInset,
                    HUDLayoutSettings.ButtonAreaTop.Bottom - bounds.Top + gap);
            }

            return ClampToCanvas(position, size, bounds);
        }

        private void PositionPanel(Rectangle bounds)
        {
            Point position = toolbar.RectTransform.AbsoluteOffset;
            Point size = panel.Rect.Size;
            int gap = Pixels(7);
            int y = position.Y + toolbar.Rect.Height + gap;
            if (y + size.Y > bounds.Height) { y = position.Y - size.Y - gap; }
            panel.RectTransform.AbsoluteOffset = ClampToCanvas(
                new Point(position.X + toolbar.Rect.Width - size.X, y), size, bounds);
        }

        private static Point ClampToCanvas(Point position, Point size, Rectangle bounds) => new Point(
            Math.Clamp(position.X, 0, Math.Max(0, bounds.Width - size.X)),
            Math.Clamp(position.Y, 0, Math.Max(0, bounds.Height - size.Y)));

        private void ClosePanel()
        {
            if (panel != null && AppDomain.CurrentDomain.GetData(ActivePanelKey) is WeakReference<Action> active &&
                active.TryGetTarget(out var close) && close == closePanel)
            {
                AppDomain.CurrentDomain.SetData(ActivePanelKey, null);
            }
            capturingKey = false;
            keyButton = null;
            RemoveFrame(ref panel);
        }

        private static void RemoveFrame(ref GUIFrame frame)
        {
            if (frame == null) { return; }
            frame.Visible = false;
            frame.RemoveFromGUIUpdateList();
            frame.RectTransform.Parent = null;
            frame = null;
        }

        private GUIButton Button(RectTransform parent, int x, int y, int width, int height, LocalizedString text,
            float opacity = PanelButtonOpacity, float? layoutScale = null, bool secondary = false)
        {
            InterfaceStyle style = layoutScale.HasValue ? toolbarStyle : panelStyle;
            FlatPalette palette = GetFlatPalette(style);
            bool health = style == InterfaceStyle.Health;
            Color ink = health ? GUIStyle.TextColorNormal.Value : palette?.Ink ?? Ink;
            var button = new GUIButton(At(parent, x, y, width, height, layoutScale), text,
                style: palette == null && (!secondary || health) ? "GUIButtonSmallFreeScale" : null)
            {
                Font = layoutScale.HasValue ? toolbarFont : BodyFont,
                TextColor = ink
            };
            GUIFrame background = button.Frame;
            if (health)
            {
                button.HoverTextColor = GUIStyle.TextColorBright;
                button.SelectedTextColor = ink;
            }
            else if (palette != null || secondary)
            {
                background.Color = secondary ? Color.Transparent : palette.Button;
                background.HoverColor = palette?.Hover ?? SecondaryButtonHover;
                background.PressedColor = palette?.Pressed ?? SecondaryButtonPressed;
                background.SelectedColor = background.HoverColor;
                button.HoverTextColor = ink;
                button.SelectedTextColor = ink;
                if (secondary || palette.OutlineButtons)
                {
                    Color outline = palette?.Border ?? Border;
                    background.OutlineColor = secondary
                        ? Color.Lerp(outline, palette?.Surface ?? PanelSurface, 0.28f)
                        : outline;
                    background.OutlineThickness = 1f;
                }
            }
            else
            {
                float brightness = style == InterfaceStyle.Standard ? StandardButtonBrightness : 1f;
                float activeOpacity = (1f + opacity) * 0.5f;
                background.Color = TintButton(background.Color, brightness, opacity);
                background.DisabledColor = TintButton(background.DisabledColor, brightness, opacity);
                background.HoverColor = TintButton(background.HoverColor, brightness, activeOpacity);
                background.PressedColor = TintButton(background.PressedColor, brightness, activeOpacity);
                background.SelectedColor = TintButton(background.SelectedColor, brightness, activeOpacity);
            }

            int padding = Pixels(4, layoutScale);
            button.TextBlock.Padding = new Vector4(padding, 0f, padding, 0f);
            button.TextBlock.AutoScaleHorizontal = true;
            return button;
        }

        private static Color TintButton(Color color, float brightness, float opacity) => new Color(
            (int)Math.Round(color.R * brightness), (int)Math.Round(color.G * brightness),
            (int)Math.Round(color.B * brightness), (int)Math.Round(color.A * opacity));

        private GUIFrame Frame(RectTransform parent, int x, int y, int width, int height, Color color) =>
            new GUIFrame(At(parent, x, y, width, height), style: null, color: color) { CanBeFocused = false };

        private void Label(RectTransform parent, int x, int y, int width, int height,
            LocalizedString text, Color color, GUIFont font, bool centered = false)
        {
            new GUITextBlock(At(parent, x, y, width, height), text, textColor: color, font: font,
                textAlignment: centered ? Alignment.Center : Alignment.CenterLeft)
            {
                CanBeFocused = false,
                AutoScaleHorizontal = true
            };
        }

        private static float GetToolbarScale(Rectangle bounds, string size)
        {
            float multiplier = size switch
            {
                "Small" => 0.75f,
                "Large" => 1.25f,
                "ExtraLarge" => 1.5f,
                _ => 1f
            };
            float preferred = Math.Clamp(GUI.Scale, 0.72f, 2.25f) * multiplier;
            // Leave room for both default toolbars even on a narrow canvas.
            return Math.Min(preferred, Math.Min(bounds.Width / (2f * ToolbarWidth + 30f),
                bounds.Height / (ToolbarHeight + 16f)));
        }

        private RectTransform At(RectTransform parent, int x, int y, int width, int height, float? layoutScale = null) =>
            new RectTransform(Size(width, height, layoutScale), parent, isFixedSize: true)
            {
                AbsoluteOffset = Size(x, y, layoutScale)
            };

        private Point Size(int width, int height, float? layoutScale = null) =>
            new Point(Pixels(width, layoutScale), Pixels(height, layoutScale));
        private int Pixels(int value, float? layoutScale = null) => (int)Math.Round(value * (layoutScale ?? scale));
        private static LocalizedString Text(string tag) => TextManager.Get(HudSettings.RootName + "." + tag);
    }
}
