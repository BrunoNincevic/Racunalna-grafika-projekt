using System;
using System.Linq;
using SoulRelease.Combat;
using SoulRelease.Enemies;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public partial class SoulGame
    {
        private int hallFrame;
        private float hallOver, airTime;
        private bool onLedge;

        /// <summary>
        /// --autoplay --hall --map castle --wave 5: walks into the great hall, sees Gormaul come and fights him like a careful
        /// player, then leaves by the right door (add --record 40 for a video). --last: he has little health.
        /// </summary>
        private void HallPlay(GameInput input)
        {
            var p = player;
            if (hallFrame++ == 0) p.Body.Feet = new Vector2(hall.Left - 90f, hall.Floor);
            enemies.RemoveAll(e => !e.Data.Boss); // only the two of them
            float move = 0f; bool jump = false, light = false, dash = false;
            void Go() => input.Override(move, jump, true, false, light, false, dash, false);
            if (gormaul == null) { if (p.Body.Feet.X < hall.Left - 70f) move = 0.4f; Go(); return; }
            var him = gormaul.Boss;
            float x = p.Body.Feet.X, dx = him.Body.Feet.X - x, gap = MathF.Abs(dx), to = MathF.Sign(dx);
            if (gormaul.Current is GormaulFight.Stage.Waiting or GormaulFight.Stage.Entering)
            {
                if (x < hall.Left + 175f) move = 1f;
                else if (p.Facing > 0) move = -0.3f; // turns to the door
                Go(); return;
            }
            if (!him.Alive)
            {
                hallOver += GameClock.Delta;
                if (hallOver > 2.6f) { move = 1f; jump = p.Body.Grounded && p.Body.WallContact > 0; }
                Go(); return;
            }
            if (args.Contains("--last") && him.Health == him.MaxHealth) him.Health = 9;
            if (args.Contains("--end") && him.Body.Grounded) him.TakeHit(new HitInfo(p, him, "test", 999, him.Body.Feet), Vector2.Zero); // straight to what comes after
            bool ground = p.Body.Grounded, tick = hallFrame % 8 == 0;
            float away = x < hall.Left + 90f ? 1f : x > hall.Right - 90f ? -1f : -to;
            if (him.Current == EnemyActor.State.Attack)
            {
                int f = him.Animator.Frame;
                if (f < 9) { move = gap < 110f ? away : 0f; dash = f is 4 or 5 && gap < 90f; }
                else { if (gap > 44f) move = to; else if (p.Facing != to) move = to * 0.4f; light = gap < 62f && tick; }
            }
            else if (MathF.Abs(him.Body.Feet.Y - p.Body.Feet.Y) < 30f) move = gap > 56f ? to : 0f; // close enough to make him strike
            Go();
        }

        /// <summary>After the Hollow Seraph: up to the high ledge and out of the roof on his new wings.</summary>
        private void FlyOut(GameInput input)
        {
            hallOver += GameClock.Delta;
            var p = player; var at = p.Body.Feet; float move = 0f; bool jump = false;
            if (p.Body.Grounded) onLedge = at.Y < hall.Floor - 100f;
            bool ledge = onLedge;
            float from = ledge ? 1648f : 1606f, goal = ledge ? 1600f : 1672f;
            if (hallOver > 4.5f && at.Y > 330f)
            {
                if (p.Body.Grounded)
                {
                    airTime = 0f;
                    if (MathF.Abs(at.X - from) > 5f) move = MathF.Sign(from - at.X) * 0.7f; else jump = true;
                }
                else
                {
                    airTime += GameClock.Delta;
                    jump = airTime is > 0.36f and < 0.38f;
                    if (airTime > 0.45f && MathF.Abs(goal - at.X) > 4f) move = MathF.Sign(goal - at.X);
                    if (ledge && at.Y < 322f) move = 1f;
                }
            }
            input.Override(move, jump, p.Body.Grounded || airTime < 0.33f || airTime > 0.35f, false, false, false, false, false);
        }
    }
}
