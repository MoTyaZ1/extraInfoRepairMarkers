using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Barotrauma;
using Barotrauma.Plugins;
using HarmonyLib;
using Microsoft.Xna.Framework.Graphics;

namespace MoreInfoRepair
{
    public sealed class RepairInfoPlugin : IBarotraumaPlugin
    {
        private static RepairInfoPlugin active;

        private Harmony harmony;
        private HudUI ui;
        private RepairInfoRenderer renderer;

        private HudOptions options;

        public void Init()
        {
            options = new HudOptions("Extra Info Repair Markers", "Marker", 600, 1800, 10);
            harmony = PluginServiceProvider.GetService<IHarmonyProvider>().GetHarmony();
        }

        public void OnContentLoaded()
        {
            if (active != null) return;
            var settings = HudSettings.Load();
            ui = options.CreateUI(settings);
            renderer = new RepairInfoRenderer(settings, options);

            try
            {
                harmony.PatchAll(typeof(RepairInfoPlugin).Assembly);
                active = this;
            }
            catch (Exception ex)
            {
                Dispose();
                NativeSettings.Log.ThrowError($"[More Info Repair] Could not install HUD hooks: {ex}");
            }
        }

        public void Dispose()
        {
            if (ReferenceEquals(active, this)) { active = null; }
            harmony?.UnpatchSelf();
            harmony = null;
            ui?.Dispose();
            ui = null;
            renderer?.Reset();
            renderer = null;
        }

        [HarmonyPatch(typeof(GameScreen), nameof(GameScreen.AddToGUIUpdateList))]
        private static class GameScreenGuiPatch
        {
            private static void Postfix() => active?.ui.Register();
        }

        [HarmonyPatch(typeof(GameScreen), nameof(GameScreen.Deselect))]
        private static class GameScreenDeselectPatch
        {
            private static void Postfix()
            {
                active?.ui.Dispose();
                active?.renderer.Reset();
            }
        }

        [HarmonyPatch(typeof(GUI), nameof(GUI.TogglePauseMenu), new Type[0])]
        private static class PauseMenuPatch
        {
            private static bool Prefix() => active?.ui.TryHandleEscape() != true;
        }

        [HarmonyPatch(typeof(CharacterHUD), nameof(CharacterHUD.Draw),
            typeof(SpriteBatch), typeof(Character), typeof(Camera))]
        private static class CharacterHudPatch
        {
            private static readonly List<Item> NoBrokenItems = new List<Item>();

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var code = new List<CodeInstruction>(instructions);
                FieldInfo field = typeof(CharacterHUD).GetField("brokenItems",
                    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                MethodInfo enumerate = typeof(List<Item>).GetMethod(nameof(List<Item>.GetEnumerator));
                int match = -1;
                if (field?.FieldType == typeof(List<Item>) && enumerate != null)
                {
                    for (int i = 0; i + 1 < code.Count; i++)
                    {
                        if (code[i].opcode != OpCodes.Ldsfld || !Equals(code[i].operand, field) ||
                            !code[i + 1].Calls(enumerate)) { continue; }
                        if (match >= 0) { match = -1; break; }
                        match = i;
                    }
                }

                // Preserve the original loop if another patch or a game update changed it.
                if (match < 0)
                {
                    NativeSettings.Log?.AddWarning("Repair loop changed. Keeping vanilla repair markers.");
                    return code;
                }

                MethodInfo draw = AccessTools.DeclaredMethod(typeof(CharacterHudPatch), nameof(DrawRepairMarkers));
                code.InsertRange(match + 1, new[] {
                    CodeInstruction.LoadArgument(0), CodeInstruction.LoadArgument(1),
                    CodeInstruction.LoadArgument(2), new CodeInstruction(OpCodes.Call, draw)
                });
                return code;
            }

            private static List<Item> DrawRepairMarkers(List<Item> brokenItems, SpriteBatch spriteBatch,
                Character character, Camera camera)
            {
                RepairInfoPlugin plugin = active;
                if (plugin?.ui.ModEnabled != true || character != Character.Controlled)
                {
                    return brokenItems;
                }

                if (HudUI.IsUsingPeriscopeOrTurret(character)) { return NoBrokenItems; }
                if (plugin.ui.ShouldDraw && plugin.renderer.TryDraw(spriteBatch, character, camera))
                {
                    return NoBrokenItems;
                }

                return plugin.ui.HotkeyMode ? NoBrokenItems : brokenItems;
            }
        }
    }
}
