using System;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Enemies
{
    /// <summary>
    /// Pulling itself up onto a ledge its jump doesn't quite reach (enemies.json "climb": the Ravager). The paths are planned
    /// as if it could jump that much higher (EnemyData.NavJump); it jumps only as high as it can and as the way needs.
    /// </summary>
    public sealed partial class EnemyActor
    {
        private const float ClimbHang = 0.2f;                    // seconds it hangs there before it pulls itself up
        private const float Hands = 60f, LeastHop = 20f;          // how far under a ledge its feet are when it hangs by its hands; the least it jumps for that
        private Vector2 climbFrom, climbTo;
        private float climbTime;
        private NavGraph.Link lastJump; // the low jump it has just tried
        private float sinceJump;
        private bool byHands;           // this jump is only meant to bring its hands to the ledge
        public bool Climbing => Current == State.Climb;

        /// <summary>Upward speed for the jump of this path move.</summary>
        private float TakeOff(NavGraph nav, NavGraph.Segment from, NavGraph.Link jump)
        {
            float full = Data.NavJump * jump.Lift;
            byHands = false;
            if (Data.Climb <= 0f || jump.Speed > 0f) return full; // over a gap it needs all of it
            float g = Data.Gravity, rise = Body.Feet.Y - jump.To.FeetY, far = MathF.Abs(jump.LandX - Body.Feet.X);
            // a low ledge: onto it in one jump. A higher one: only until its hands reach it
            float high = rise + 12f <= Data.JumpVelocity * Data.JumpVelocity / (2f * g) ? MathF.Max(0f, rise + 12f) : MathF.Max(LeastHop, rise - Hands);
            float reach = LedgeReach(jump.To), edge = MathF.Max(0f, MathF.Max(jump.To.Left - reach - Body.Feet.X, Body.Feet.X - jump.To.Right - reach));
            if (jump != lastJump || sinceJump > 3f) // (here again so soon: the low jump wasn't enough, so all of it this time)
                for (float up = MathF.Sqrt(2f * g * high); up < full; up += 15f)
                {
                    float over = up * up / (2f * g) - rise;
                    if (over < -Data.Climb) continue;
                    // seconds until it is there: down on the ledge, or at the top of the jump with a hand on it
                    float time = over > 4f ? up / g + MathF.Sqrt(2f * over / g) : up / g;
                    if ((over > 4f ? far : edge) > LeapSpeed * time * 0.8f || over > 4f && !nav.Flies(from, jump, Body.Feet.X, up)) continue;
                    lastJump = jump; sinceJump = 0f;
                    byHands = over <= 4f;
                    return up;
                }
            lastJump = null;
            return full;
        }

        /// <summary>One that climbs rather walks up to a ledge than leaps at it from far away: seconds such a leap counts for more.</summary>
        private float FarLeap(NavGraph.Link l)
        {
            if (Data.Climb <= 0f || l.Kind != NavGraph.Move.Jump || l.Speed > 0f) return 0f;
            float from = (l.FromMin + l.FromMax) * 0.5f, off = MathF.Max(l.To.Left - from, from - l.To.Right) - LedgeReach(l.To);
            return off > 26f ? 1.5f : 0f;
        }

        /// <summary>How far beside a ledge its middle may be when it takes hold of it.</summary>
        private float LedgeReach(NavGraph.Segment to) => to.OneWay ? 12f : Body.Width * 0.5f + 6f;

        /// <summary>In a jump that ends under its ledge: takes hold of it.</summary>
        private bool BeginClimb(TileMap map)
        {
            if (Data.Climb <= 0f || navMove == null || navMove.Kind != NavGraph.Move.Jump || Body.Grounded) return false;
            var to = navMove.To;
            float x = Body.Feet.X, half = Body.Width * 0.5f, under = Body.Feet.Y - to.FeetY;
            if (under < 1f || under > Hands + 4f || Body.Velocity.Y < -10f && !byHands) return false; // (at the top of the jump, or as soon as its hands are there)
            float reach = LedgeReach(to);
            if (x < to.Left - reach || x > to.Right + reach) return false;
            // stands with all of its body on it, or in the middle of a narrow one
            float left = to.Left + half, right = to.Right - half;
            var feet = new Vector2(left <= right ? Math.Clamp(x, left, right) : (to.Left + to.Right) * 0.5f, to.FeetY);
            if (Physics.InStone(Body, map, feet - Body.Feet)) feet.X = navMove.LandX;
            if (Physics.InStone(Body, map, feet - Body.Feet)) return false;
            for (float up = 0f; up <= under; up += 8f) if (Physics.InStone(Body, map, new Vector2(0f, -up))) return false; // no room to pull itself up here
            climbFrom = Body.Feet; climbTo = feet; climbTime = 0f;
            Current = State.Climb;
            lastJump = null;
            Body.Velocity = Vector2.Zero;
            if (MathF.Abs(feet.X - x) > 1f) Facing = feet.X < x ? -1 : 1;
            return true;
        }

        private void UpdateClimb(float dt)
        {
            climbTime += dt;
            float high = climbFrom.Y - climbTo.Y, rests = high > 45f ? ClimbHang : 0.05f; // it hangs only if it had to reach for it
            float k = Math.Clamp((climbTime - rests) / (0.18f + high * 0.0055f), 0f, 1f);
            // up beside it first, then over it: never through the corner. Both start and end softly
            float up = MathUtil.SmoothStep(MathF.Min(1f, k / 0.8f)), over = MathUtil.SmoothStep(MathF.Max(0f, (k - 0.66f) / 0.34f));
            Body.Feet = new Vector2(MathUtil.Lerp(climbFrom.X, climbTo.X, over), MathUtil.Lerp(climbFrom.Y, climbTo.Y, up));
            Body.Velocity = Vector2.Zero;
            var pull = sprites.Get("climb");
            int last = pull.Frames.Length - 1;
            if (climbTime < rests && high > 45f) { var hang = sprites.Get("hang"); Animator.Hold(hang, (int)(climbTime / rests * hang.Frames.Length)); } // swings in
            else Animator.Hold(pull, (int)MathF.Round(Math.Clamp(1f - (Body.Feet.Y - climbTo.Y) / 62f, 0f, 1f) * last)); // the hands stay on the edge
            if (k < 1f) return;
            Current = State.Chase;
            navMove = null; repathTimer = 0f;
        }
    }
}
