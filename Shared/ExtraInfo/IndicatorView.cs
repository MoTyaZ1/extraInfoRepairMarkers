using System;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace ModSupport
{
    internal sealed class IndicatorView
    {
        private const double InsideConfirmationSeconds = 0.15;
        private const double FadeOutSeconds = 0.35;
        private Character insideCharacter;
        private Submarine insideSubmarine;
        private double showInsideAfter;

        internal void Reset()
        {
            insideCharacter = null;
            insideSubmarine = null;
            showInsideAfter = 0;
        }

        internal Submarine SelectSubmarine(Character character, bool onlyOnSubmarine)
        {
            Submarine submarine = character.Submarine;
            if (!onlyOnSubmarine)
            {
                if (insideCharacter != null) { Reset(); }
                return submarine ?? Submarine.FindClosest(character.WorldPosition, ignoreOutposts: true,
                    teamType: character.TeamID) ?? Submarine.MainSub;
            }

            // The physics attachment can outlast the character's presence in a room near an exit.
            if (submarine == null || Hull.FindHull(character.WorldPosition, character.CurrentHull)?.Submarine != submarine)
            {
                Reset();
                return null;
            }
            double now = Timing.TotalTime;
            if (insideCharacter != character || insideSubmarine != submarine)
            {
                insideCharacter = character;
                insideSubmarine = submarine;
                showInsideAfter = now + InsideConfirmationSeconds;
            }
            return now >= showInsideAfter ? submarine : null;
        }

        internal static float VisibilityFade(double elapsed)
        {
            float t = (float)Math.Clamp(elapsed / FadeOutSeconds, 0.0, 1.0);
            return (1f - t) * (1f - t) * (1f + 2f * t);
        }

        internal static float DistanceOpacity(float distance, float radius, float baseOpacity) =>
            baseOpacity * Math.Clamp((radius - distance) / (radius * 0.5f), 0f, 1f);

        internal static float CursorOpacity(float distance, float range, float minimum) =>
            MathHelper.Lerp(minimum, 1f, Math.Clamp((distance - 100f) / range, 0f, 1f));
    }
}
