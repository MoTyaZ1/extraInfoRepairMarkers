using System;
using System.Linq.Expressions;
using System.Reflection;
using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;

namespace ModSupport
{
    internal sealed class IndicatorSight
    {
        private static readonly Identifier GlassTag = "glass".ToIdentifier();
        private static readonly Func<Door, Vector2, Vector2, bool> HitsFrame = CreateFrameTest();
        private readonly Predicate<Fixture> blocksSight;
        private Vector2 start, end;
        private Submarine ignoredSubmarine;
        private Structure ignoredLayer;

        internal IndicatorSight() => blocksSight = BlocksSight;

        // CheckVisibility executes the predicate synchronously. Each renderer owns one query.
        public Body PickBlocker(Vector2 start, Vector2 end, Submarine ignoredSubmarine = null,
            Structure ignoredLayer = null)
        {
            this.start = start;
            this.end = end;
            this.ignoredSubmarine = ignoredSubmarine;
            this.ignoredLayer = ignoredLayer;
            try { return Submarine.CheckVisibility(start, end, blocksVisibilityPredicate: blocksSight); }
            finally
            {
                this.ignoredSubmarine = null;
                this.ignoredLayer = null;
            }
        }

        private bool BlocksSight(Fixture fixture)
        {
            object owner = fixture.Body.UserData;
            if (ignoredSubmarine != null && ReferenceEquals(owner, ignoredSubmarine)) { return false; }
            if (owner is Structure structure)
            {
                return structure != ignoredLayer && structure.CastShadow && !structure.Tags.Contains(GlassTag);
            }
            if (HitsFrame != null && owner is Item item && item.GetComponent<Door>() is { HasWindow: true } door)
            {
                return HitsFrame(door, ConvertUnits.ToDisplayUnits(start), ConvertUnits.ToDisplayUnits(end));
            }
            return true;
        }

        // ConvexHull is internal. Bind once so a ray needs no boxed vectors or reflection calls.
        private static Func<Door, Vector2, Vector2, bool> CreateFrameTest()
        {
            try
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                var door = Expression.Parameter(typeof(Door));
                var from = Expression.Parameter(typeof(Vector2));
                var to = Expression.Parameter(typeof(Vector2));
                Expression Test(string name)
                {
                    var field = typeof(Door).GetField(name, flags) ?? throw new MissingFieldException(name);
                    var frame = Expression.Field(door, field);
                    var intersects = field.FieldType.GetMethod("LosIntersects", new[] { typeof(Vector2), typeof(Vector2) })
                        ?? throw new MissingMethodException("LosIntersects");
                    return Expression.OrElse(Expression.Equal(frame, Expression.Constant(null, field.FieldType)),
                        Expression.AndAlso(Expression.Property(frame, "Enabled"), Expression.Call(frame, intersects, from, to)));
                }

                return Expression.Lambda<Func<Door, Vector2, Vector2, bool>>(
                    Expression.OrElse(Test("convexHull"), Test("convexHull2")), door, from, to).Compile();
            }
            catch (Exception ex)
            {
                NativeSettings.Log?.AddWarning("Window frames unavailable, treating doors as opaque: " + ex.Message);
                return null;
            }
        }
    }
}
