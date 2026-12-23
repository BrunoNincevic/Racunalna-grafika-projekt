using System;
using System.Linq;
using SoulRelease.Combat;
using SoulRelease.Enemies;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public partial class SoulGame
    {
        private int seraphFrame;
        private EnemyActor.SeraphMove seraphMove;
        private float seraphMoveTime;

        /// <summary>
        /// --autoplay --seraph --map abbey --wave 10: a hero who knows her moves fights the Hollow Seraph, dodging and
        /// striking back like a careful player (add --record 80 for a video). Notes what happens in seraph_play.txt.
        /// </summary>
        private void SeraphPlay(GameInput input)
        {
            var p = player;
            if (seraphFrame++ == 0)
            {
                var room = SeraphRoom.OnMap[runMap].Room;
                p.Body.Feet = new Vector2(room[0] * 16, room[2] * 16);
                string file = System.IO.Path.Combine(AppContext.BaseDirectory, "seraph_play.txt");
                System.IO.File.WriteAllText(file, "");
                GameEvents.Hit += h => { if (h.Target == p) System.IO.File.AppendAllText(file, $"{seraphFrame / 60f:0.0}s hero hit by {h.AttackId}, {p.Health} hearts left, her health {seraph?.Boss.Health}\n"); };
            }
            float move = 0f; bool jump = false, light = false, dash = false;
            void Go() => input.Override(move, jump, true, false, light, false, dash, false);
            if (hall != null && p.Alive && seraph is { Boss.Alive: false }) { FlyOut(input); return; }
            if (seraph == null || !p.Alive || !seraph.Boss.Alive) { Go(); return; }
            var her = seraph.Boss;
            float x = p.Body.Feet.X, dx = her.Body.Feet.X - x, gap = MathF.Abs(dx), to = MathF.Sign(dx);
            if (seraph.Current != SeraphFight.Stage.Fighting)
            {
                if (x < seraph.Left + 233f && seraph.Sleeping) move = 0.6f;
                Go(); return;
            }
            if (args.Contains("--half") && her.Health == her.MaxHealth) her.Health = her.MaxHealth / 2 + 3; // straight to the second half
            if (args.Contains("--last") && her.Health == her.MaxHealth) her.Health = 7; // only her last moves and her death
            if (args.Contains("--end")) her.TakeHit(new HitInfo(p, her, "test", 999, her.Body.Feet), Vector2.Zero); // straight to what comes after
            if (her.Act != seraphMove)
            {
                seraphMove = her.Act; seraphMoveTime = 0f;
                if (seraphMove != EnemyActor.SeraphMove.None) System.IO.File.AppendAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "seraph_play.txt"), $"{seraphFrame / 60f:0.0}s {seraphMove}, her health {her.Health}\n");
            }
            float t = seraphMoveTime += GameClock.Delta;
            var d = seraph.Data;
            bool ground = p.Body.Grounded, tick = seraphFrame % 8 == 0;
            void Strike()
            {
                if (gap > 50f) move = to; else if (p.Facing != to) move = to * 0.4f;
                light = gap < 62f && tick;
            }
            float away = x < seraph.Left + 90f ? 1f : x > seraph.Right - 90f ? -1f : -to;

            switch (her.Act)
            {
                case EnemyActor.SeraphMove.None:
                    move = gap < 95f ? away : gap > 190f ? to : 0f; // keeps her at arm's length until she commits
                    break;
                case EnemyActor.SeraphMove.Rake:
                    if (her.Open) Strike(); else if (gap < 170f) { if (t > d.RakeTell - 0.12f) jump = ground; }
                    break;
                case EnemyActor.SeraphMove.Slam:
                    if (her.Open && !seraph.Threat(x)) Strike(); else if (!her.Open && gap < 150f) { move = away; dash = t > 0.35f && t < 0.4f; } else jump = ground && seraph.WaveNear(x, 46f);
                    break;
                case EnemyActor.SeraphMove.Rain:
                    { float g = seraph.Gap(x) - x; if (seraph.Threat(x) && MathF.Abs(g) > 2f) move = MathF.Sign(g); else if (gap > 62f && !seraph.Threat(x + to * 26f)) move = to; else if (gap < 62f) { if (p.Facing != to) move = to * 0.4f; light = tick; } }
                    break;
                case EnemyActor.SeraphMove.Devour:
                    if (her.Open) Strike(); else if (t > d.DevourTell && gap < 115f && to == -her.Facing) { move = to; dash = true; }
                    break;
                case EnemyActor.SeraphMove.Hands:
                    {
                        float last = d.HandsTell + 3f * d.HandsEvery;
                        if (t > last + 0.3f) Strike();
                        else if (t > last - 0.14f) jump = ground && t < last;
                        else { if (x < seraph.Left + 40f) seraphRun = 1f; if (x > seraph.Right - 40f) seraphRun = -1f; move = seraphRun; }
                    }
                    break;
                case EnemyActor.SeraphMove.Lights:
                    {
                        float eyes = 0.95f + d.LightsScrape;
                        if (her.Open && !seraph.Threat(x)) Strike();
                        else if (t > eyes + 0.15f && t < eyes + d.LightsEyes + 0.2f) { move = x > (seraph.Left + seraph.Right) / 2f ? -1f : 1f; dash = t > eyes + 0.3f && t < eyes + 0.35f; }
                        else jump = ground && seraph.WaveNear(x, 46f);
                    }
                    break;
                case EnemyActor.SeraphMove.Scream:
                    if (MathF.Abs(x - seraph.ChandelierX) < 90f) move = x < seraph.ChandelierX ? -1f : 1f; else if (t > 1.7f) Strike();
                    break;
            }
            Go();
        }
        private float seraphRun = 1f;
    }
}
