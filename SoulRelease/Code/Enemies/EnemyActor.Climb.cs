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
        private const float ClimbHang = 0.1f, ClimbPull = 0.3f; // seconds it holds on, and pulls
        private Vector2 climbFrom, climbTo;
        private float climbTime;
        private NavGraph.Link lastJump; // the low jump it has just tried
        public bool Climbing => Current == State.Climb;

        /// <summary>Upward speed for the jump of this path move.</summary>
        private float TakeOff(NavGraph nav, NavGraph.Segment from, NavGraph.Link jump)
        {
            float full = Data.NavJump * jump.Lift;
            if (Data.Climb <= 0f || jump.Speed > 0f) return full; // over a gap it needs all of it
            float g = Data.Gravity, rise = Body.Feet.Y - jump.To.FeetY, far = MathF.Abs(jump.LandX - Body.Feet.X);
            if (jump != lastJump) // (here again: the low jump wasn't enough, so all of it this time)
                for (float up = MathF.Min(MathF.Min(full, Data.JumpVelocity), MathF.Sqrt(2f * g * MathF.Max(0f, rise + 12f))); up < full; up += 15f)
                {
                    float over = up * up / (2f * g) - rise;
                    if (over < -Data.Climb) continue;
                    // seconds until it is there: down on the ledge, or at the top of the jump with a hand on it
                    float time = over > 4f ? up / g + MathF.Sqrt(2f * over / g) : up / g;
                    if (far > LeapSpeed * time * 0.8f || over > 4f && !nav.Flies(from, jump, Body.Feet.X, up)) continue;
                    lastJump = jump;
                    return up;
                }
            lastJump = null;
            return full;
        }

        /// <summary>At the top of a jump that ends just under its ledge: takes hold of it.</summary>
        private bool BeginClimb(TileMap map)
        {
            if (Data.Climb <= 0f || navMove == null || navMove.Kind != NavGraph.Move.Jump || Body.Grounded || Body.Velocity.Y < -10f) return false;
            var to = navMove.To;
            float x = Body.Feet.X, half = Body.Width * 0.5f, under = Body.Feet.Y - to.FeetY;
            if (under < 1f || under > Data.Climb + 14f) return false;
            float reach = to.OneWay ? 12f : half + 6f;
            if (x < to.Left - reach || x > to.Right + reach) return false;
            // stands with all of its body on it, or in the middle of a narrow one
            float left = to.Left + half, right = to.Right - half;
            var feet = new Vector2(left <= right ? Math.Clamp(x, left, right) : (to.Left + to.Right) * 0.5f, to.FeetY);
            if (Physics.InStone(Body, map, feet - Body.Feet)) feet.X = navMove.LandX;
            if (Physics.InStone(Body, map, feet - Body.Feet)) return false;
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
            float k = Math.Clamp((climbTime - ClimbHang) / ClimbPull, 0f, 1f);
            // up beside it first, then over it: never through the corner
            float up = MathF.Min(1f, k / 0.7f), over = MathF.Max(0f, (k - 0.55f) / 0.45f);
            up = up * (2f - up);
            Body.Feet = new Vector2(MathUtil.Lerp(climbFrom.X, climbTo.X, over), MathUtil.Lerp(climbFrom.Y, climbTo.Y, up));
            Body.Velocity = Vector2.Zero;
            Animator.Hold(sprites.Get("run"), k <= 0f ? 1 : k < 0.6f ? 2 : 0); // a hand on the edge, a knee after it, up
            if (k < 1f) return;
            Current = State.Chase;
            navMove = null; repathTimer = 0f;
        }
    }
}
