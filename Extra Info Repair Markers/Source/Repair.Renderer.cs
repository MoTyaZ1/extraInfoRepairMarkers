using System;
using System.Collections.Generic;
using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace MoreInfoRepair
{
    internal sealed class RepairInfoRenderer
    {
        private const double DeviceRefreshSeconds = 0.5;
        private const double VisibilityRefreshSeconds = 0.1;
        private const float CursorFadeRange = 100f;
        private const float MinimumCursorOpacity = 0.3f;
        private const float MarkerScale = 0.75f;
        private static readonly Color RepairColor = new Color(255, 207, 94);
        private static readonly Color CriticalColor = new Color(255, 92, 78);

        private readonly HudSettings settings;
        private readonly IndicatorSight sight = new();
        private readonly HudOptions options;
        private readonly IndicatorView view = new();
        private readonly List<Item> devices = new List<Item>();
        private readonly List<(Vector2 Target, Color Tint)> edgeMarkers = new();
        private readonly List<Vector2> edgePositions = new();
        private readonly Dictionary<Item, bool> interactable = new();
        private readonly Dictionary<Item, bool> visibility = new Dictionary<Item, bool>();
        private readonly record struct LastSeen(double Time, float Severity, float Opacity);
        private Dictionary<Item, LastSeen> previousMarkers = new();
        private Dictionary<Item, LastSeen> currentMarkers = new();

        private Submarine cachedSubmarine;
        private ISpatialEntity visibilityObserver;
        private Submarine observerSubmarine;
        private double nextVisibilityRefresh;
        private int cachedItemCount;
        private double nextRefresh;
        private double retryDrawAfter;
        private bool reportedDrawError;

        public RepairInfoRenderer(HudSettings settings, HudOptions options)
        {
            this.settings = settings;
            this.options = options;
        }

        // A deliberate filter counts as a successful draw, even when it produces no markers.
        public bool TryDraw(SpriteBatch spriteBatch, Character character, Camera camera)
        {
            if (camera == null || character == null || character.Removed || character.IsDead)
            {
                return true;
            }

            float baseOpacity = options.Opacity;
            if (baseOpacity == 0f) { return true; }
            if (Timing.TotalTime < retryDrawAfter) { return false; }

            try
            {
                float radius = options.Radius;
                float radiusSquared = radius * radius;
                bool fadeByDistance = options.DistanceFade;
                bool fadeOnHide = options.VisibilityFade;
                Submarine submarine = view.SelectSubmarine(character, settings.OnlyOnSubmarine);
                if (submarine == null) { return true; }

                Sprite sprite = GUIStyle.BrokenIcon?.Value?.Sprite;
                if (sprite == null || sprite.size.X <= 0f) { return false; }

                RefreshDevices(submarine);
                double now = Timing.TotalTime;
                (previousMarkers, currentMarkers) = (currentMarkers, previousMarkers);
                currentMarkers.Clear();
                ISpatialEntity observer = character;
                if (settings.LineOfSightOnly &&
                    character.AnimController?.GetLimb(LimbType.Head) is { IsSevered: false, Removed: false } head)
                {
                    observer = head;
                }
                if (visibilityObserver != observer) { previousMarkers.Clear(); }
                if (now >= nextVisibilityRefresh || visibilityObserver != observer || observerSubmarine != character.Submarine)
                {
                    visibility.Clear();
                    interactable.Clear();
                    visibilityObserver = observer;
                    observerSubmarine = character.Submarine;
                    nextVisibilityRefresh = Timing.TotalTime + VisibilityRefreshSeconds;
                }
                bool showOffscreen = settings.ShowOffscreenMarkers;
                Vector2 observerPosition = character.WorldPosition;
                Vector2 cursorPosition = camera.ScreenToWorld(PlayerInput.MousePosition);
                Rectangle viewport = new Rectangle(0, 0, GameMain.GraphicsWidth, GameMain.GraphicsHeight);
                edgeMarkers.Clear();

                foreach (Item item in devices)
                {
                    if (item.Removed || item.Submarine != submarine || item.ParentInventory != null)
                    {
                        continue;
                    }
                    if (!TryGetSeverity(item, out float severity)) { continue; }

                    float distanceSquared = Vector2.DistanceSquared(observerPosition, item.WorldPosition);
                    if (distanceSquared >= radiusSquared) { continue; }
                    Vector2 position = item.DrawPosition;
                    Vector2 screen = camera.WorldToScreen(position);
                    if (!TryPlaceMarker(viewport, screen, showOffscreen, out bool createOffset))
                    {
                        continue;
                    }

                    if (!CanShowDevice(item, character)) { continue; }
                    float alpha = fadeByDistance
                        ? IndicatorView.DistanceOpacity(MathF.Sqrt(distanceSquared), radius, baseOpacity) : baseOpacity;
                    alpha *= IndicatorView.CursorOpacity(Vector2.Distance(cursorPosition, position),
                        CursorFadeRange, MinimumCursorOpacity);
                    if (settings.LineOfSightOnly)
                    {
                        if (HasLineOfSight(observer, item))
                        {
                            if (fadeOnHide) { currentMarkers[item] = new LastSeen(now, severity, alpha); }
                        }
                        else
                        {
                            if (!fadeOnHide || !previousMarkers.TryGetValue(item, out var seen)) { continue; }
                            float fade = IndicatorView.VisibilityFade(now - seen.Time);
                            if (fade <= 0f) { continue; }
                            currentMarkers[item] = seen;
                            severity = seen.Severity;
                            alpha = Math.Min(alpha, seen.Opacity) * fade;
                        }
                    }
                    Color color = Color.Lerp(RepairColor, CriticalColor, severity);
                    if (!createOffset)
                    {
                        GUI.DrawIndicator(spriteBatch, position, camera, 0f, sprite, color,
                            createOffset: false, scaleMultiplier: MarkerScale, overrideAlpha: alpha);
                        continue;
                    }

                    edgeMarkers.Add((screen, color * alpha));
                }

                float scale = Math.Min(64f / sprite.size.X, 1f) * MarkerScale * GUI.Scale;
                float densityScale = LayoutOffscreen(viewport, sprite.size * scale);
                scale *= densityScale;
                for (int i = 0; i < edgePositions.Count; i++)
                {
                    // Offset the icon only. Its arrow must still point at the actual device.
                    var (target, tint) = edgeMarkers[i];
                    Vector2 center = edgePositions[i];
                    if (center == Vector2.Zero) { continue; }
                    Vector2 direction = Vector2.Normalize(target - center);
                    sprite.Draw(spriteBatch, center, tint, 0f, scale);
                    GUI.Arrow.Draw(spriteBatch, center + direction * (sprite.size.X * scale * 0.7f), tint,
                        MathF.Atan2(direction.Y, direction.X) + MathHelper.PiOver2, 0.5f * densityScale);
                }
                return true;
            }
            catch (Exception ex)
            {
                retryDrawAfter = Timing.TotalTime + 1.0;
                if (!reportedDrawError)
                {
                    reportedDrawError = true;
                    NativeSettings.Log.ThrowError($"[More Info Repair] Could not draw repair markers: {ex}");
                }
                return false;
            }
        }

        private static bool TryPlaceMarker(Rectangle viewport, Vector2 screen, bool showOffscreen, out bool createOffset)
        {
            // DrawIndicator also clamps visible icons near the edges when offsetting is enabled.
            createOffset = !viewport.Contains(screen);
            return !createOffset || showOffscreen;
        }

        private float LayoutOffscreen(Rectangle viewport, Vector2 size)
        {
            // Only shrink the edge icons if they actually run out of space. Keep the
            // middle of the viewport clear and never stack overflow at the player.
            const float minScale = 0.4f;
            for (float scale = 1f; ; scale = Math.Max(minScale, scale * 0.8f))
            {
                edgePositions.Clear();
                foreach (var marker in edgeMarkers)
                {
                    Vector2 center = PlaceOffscreen(viewport, marker.Target, size * scale);
                    if (center == Vector2.Zero && scale > minScale) { break; }
                    edgePositions.Add(center);
                }
                if (edgePositions.Count == edgeMarkers.Count) { return scale; }
            }
        }

        private Vector2 PlaceOffscreen(Rectangle viewport, Vector2 target, Vector2 size)
        {
            Vector2 origin = new Vector2(viewport.Center.X, viewport.Center.Y);
            Vector2 radius = new Vector2(viewport.Width, viewport.Height) * 0.4f;
            Vector2 delta = target - origin;
            float angle = MathF.Atan2(delta.Y / radius.Y, delta.X / radius.X);
            float spacing = Math.Max(size.X, size.Y) + 4f;

            // Search alternately on either side of the true bearing. Limit angular drift
            // for a cluster of distant machines by starting a new row further in.
            float innerLimit = Math.Min(radius.X, radius.Y) * 0.5f;
            while (radius.X >= innerLimit && radius.Y >= innerLimit && innerLimit > 0f)
            {
                float step = spacing / Math.Max(radius.X, radius.Y);
                int steps = (int)(MathHelper.PiOver4 / step);
                for (int i = 0; i <= 2 * steps; i++)
                {
                    int offset = (i & 1) == 0 ? i / 2 : -(i + 1) / 2;
                    float a = angle + offset * step;
                    Vector2 candidate = origin + new Vector2(MathF.Cos(a) * radius.X, MathF.Sin(a) * radius.Y);
                    bool free = true;
                    foreach (Vector2 other in edgePositions)
                    {
                        if (Math.Abs(candidate.X - other.X) >= size.X + 4f ||
                            Math.Abs(candidate.Y - other.Y) >= size.Y + 4f) { continue; }
                        free = false;
                        break;
                    }
                    if (!free) { continue; }
                    return candidate;
                }
                radius -= new Vector2(spacing);
            }
            return Vector2.Zero;
        }

        public void Reset()
        {
            devices.Clear();
            edgeMarkers.Clear();
            edgePositions.Clear();
            previousMarkers.Clear();
            currentMarkers.Clear();
            view.Reset();
            visibility.Clear();
            interactable.Clear();
            visibilityObserver = null;
            observerSubmarine = null;
            cachedSubmarine = null;
            nextRefresh = 0;
            retryDrawAfter = 0;
            reportedDrawError = false;
        }

        private void RefreshDevices(Submarine submarine)
        {
            double now = Timing.TotalTime;
            int itemCount = Item.RepairableItems.Count;
            if (submarine == cachedSubmarine && itemCount == cachedItemCount && now < nextRefresh)
            {
                return;
            }

            devices.Clear();
            if (submarine != cachedSubmarine)
            {
                visibility.Clear();
                interactable.Clear();
                previousMarkers.Clear();
                currentMarkers.Clear();
            }
            foreach (Item item in Item.RepairableItems)
            {
                if (item.Submarine == submarine && !item.Removed)
                {
                    devices.Add(item);
                }
            }

            cachedSubmarine = submarine;
            cachedItemCount = itemCount;
            nextRefresh = now + DeviceRefreshSeconds;
        }

        private bool CanShowDevice(Item item, Character character)
        {
            if (item.IsHidden) { return false; }
            // The game's check enumerates held components. Reuse it for the same short interval as LOS.
            if (!interactable.TryGetValue(item, out bool allowed))
            {
                allowed = item.IsInteractable(character);
                interactable[item] = allowed;
            }
            return allowed;
        }

        private static bool TryGetSeverity(Item item, out float severity)
        {
            // All Repairables on this device compare the same condition against their own threshold.
            float condition = item.ConditionPercentageRelativeToDefaultMaxCondition;
            float threshold = 0f;
            foreach (Repairable repairable in item.Repairables)
            {
                float limit = repairable.RepairThreshold;
                if (limit > threshold && condition < limit) { threshold = limit; }
            }

            severity = threshold > 0f ? Math.Clamp(1f - condition / threshold, 0f, 1f) : 0f;
            return threshold > 0f;
        }

        private bool HasLineOfSight(ISpatialEntity observer, Item item)
        {
            if (visibility.TryGetValue(item, out bool visible)) { return visible; }

            Vector2 delta = ConvertUnits.ToSimUnits(item.WorldPosition - observer.WorldPosition);
            Vector2 end = item.SimPosition;
            visible = observer.Submarine == item.Submarine ||
                sight.PickBlocker(observer.SimPosition, observer.SimPosition + delta, item.Submarine) == null;
            if (visible)
            {
                var hit = sight.PickBlocker(end - delta, end);
                visible = hit == null || ReferenceEquals(hit.UserData, item);
            }
            visibility[item] = visible;
            return visible;
        }
    }
}
