using System;

namespace SoulRelease.Enemies
{
    /// <summary>
    /// How the Ravager's pictures follow its body: the legs go as far as it does (backwards when it steps back), in the air
    /// the pose follows its speed up or down, and it bends its knees when it lands. Frames: tools/make_ravager_moves.py.
    /// </summary>
    public sealed partial class EnemyActor
    {
        private const float StrideLength = 76f; // pixels it covers in one round of "stride"
        private float stride;                   // where in that round it is (frames; at 0 it stands like in "idle")
        private float airTime, landTime = 9f;

        private void Gait(float dt)
        {
            if (Data.Ravager == null || !sprites.Has("stride") || dt <= 0f) return;
            if (Current == State.Climb) { airTime = 0f; landTime = 9f; stride = 3f; return; } // up on the ledge it goes on from the pose it ends in
            if (Current != State.Chase) { airTime = 0f; landTime = 9f; stride = 0f; return; }
            if (!Body.Grounded)
            {
                airTime += dt;
                if (airTime < 0.04f) return; // only a bump in the floor
                var leap = sprites.Get("leap");
                Animator.Hold(leap, (int)MathF.Round(Math.Clamp((Body.Velocity.Y + 330f) / 590f, 0f, 1f) * (leap.Frames.Length - 1)));
                return;
            }
            landTime = airTime > 0.12f ? 0f : landTime + dt;
            if (airTime > 0f) { airTime = 0f; stride = 0f; }

            var steps = sprites.Get("stride");
            int count = steps.Frames.Length;
            float speed = Body.Velocity.X * Facing;
            if (landTime < (MathF.Abs(speed) > 20f ? 0.09f : 0.22f)) { Animator.Hold(sprites.Get("land"), (int)(landTime * 27f)); return; }
            if (evading) { Animator.Hold(sprites.Get("leap"), 6); return; }
            if (MathF.Abs(speed) > 6f) stride += speed * dt / StrideLength * count;
            else if (stride != 0f)
            {
                // it has stopped in the middle of a step: brings its feet together the shorter way
                float home = stride > count * 0.5f ? count : 0f, go = 55f * dt;
                stride = MathF.Abs(home - stride) <= go ? 0f : stride + MathF.Sign(home - stride) * go;
            }
            stride -= MathF.Floor(stride / count) * count;
            if (stride != 0f) Animator.Hold(steps, (int)stride);
            else if (Animator.Current?.Name != "idle") Animator.Play(sprites.Get("idle"));
        }
    }
}
