using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SoulRelease.Enemies;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public sealed partial class SoulGame
    {
        /// <summary>
        /// --moves --reach-test --map castle: can the hero get everywhere without a dash? From every floor he makes several
        /// hundred plain runs and jumps (his real physics), and every floor he comes down on counts as reached from there.
        /// Writes reach_test.txt with the way to each floor, and the floors nothing leads to or that nothing leads out of.
        /// </summary>
        private void ReachTest()
        {
            const float dt = 1f / 60f;
            StartRun();
            var log = new StringBuilder();
            var nav = new NavGraph(map, 0f, 1100f, 150f, player.Body.Height, player.Body.Width);
            var segs = nav.Segments;
            var ways = segs.ToDictionary(s => s, _ => new Dictionary<NavGraph.Segment, int>());
            var rng = new Random(7);
            bool[] modes = { false, true };
            var withDash = segs.ToDictionary(s => s, _ => new HashSet<NavGraph.Segment>());
            NavGraph.Segment first = nav.SegmentAt(player.Body.Feet, false);
            void Step(float move, bool jump, bool held, bool dash)
            {
                input.Override(move, jump, held, false, false, false, dash, false);
                player.Update(input, map, enemies, dt);
            }
            foreach (bool dashes in modes)
            foreach (var s in segs)
            for (int n = 0; n < (dashes ? 600 : 4000); n++)
            {
                player.Heal(99);
                player.Body.Velocity = Vector2.Zero;
                float x = s.Left + 9f + (float)rng.NextDouble() * MathF.Max(0f, s.Right - s.Left - 18f);
                if (n % 2 == 0) x = n % 4 == 0 ? MathF.Min(s.Right - 6f, s.Left + 9f + rng.Next(40)) : MathF.Max(s.Left + 6f, s.Right - 9f - rng.Next(40));
                player.Body.Feet = new Vector2(x, s.FeetY);
                Step(0f, false, false, false); Step(0f, false, false, false);
                if (!player.Body.Grounded || nav.SegmentAt(player.Body.Feet, false) != s) continue;
                int dir = rng.Next(2) * 2 - 1, run = rng.Next(20), turn = rng.Next(60), stop = rng.Next(20, 90), dashAt = dashes ? rng.Next(5, 45) : -999, hp = player.Health;
                int mid = rng.Next(3) - 1;
                int again = player.DoubleJump && n % 4 != 1 ? run + rng.Next(8, 36) : -1; // the second jump, once he has it (key up for a moment before)
                for (int i = 0; i < 150; i++)
                {
                    float move = i < run ? dir : i < run + turn ? (n % 3 == 0 ? dir : mid) : i < run + turn + stop ? (n % 3 == 0 ? mid : dir) : 0f;
                    Step(move, i == run || i == again, i >= run && i != again - 1, i == run + dashAt);
                    if (player.Health < hp) break;
                    if (i > run + 3 && player.Body.Grounded)
                    {
                        var to = nav.SegmentAt(player.Body.Feet, false);
                        if (to != null && to != s) { if (dashes) withDash[s].Add(to); else ways[s][to] = ways[s].GetValueOrDefault(to) + 1; }
                        break;
                    }
                }
            }
            HashSet<NavGraph.Segment> Spread(Func<NavGraph.Segment, IEnumerable<NavGraph.Segment>> next, NavGraph.Segment from)
            {
                var seen = new HashSet<NavGraph.Segment> { from }; var todo = new Queue<NavGraph.Segment>(seen);
                while (todo.Count > 0) foreach (var t in next(todo.Dequeue())) if (seen.Add(t)) todo.Enqueue(t);
                return seen;
            }
            var reached = Spread(s => ways[s].Keys, first);
            var dashed = Spread(s => ways[s].Keys.Concat(withDash[s]), first);
            var back = Spread(s => segs.Where(o => ways[o].ContainsKey(s)), first);
            log.AppendLine($"start: floor {first.Floor} [{first.X0}-{first.X1}], {segs.Count} floors");
            foreach (var s in segs)
                log.AppendLine($"{(reached.Contains(s) ? "ok      " : dashed.Contains(s) ? "DASH    " : "NO WAY  ")}{(back.Contains(s) ? "" : "(no way back without a dash) ")}floor {s.Floor} [{s.X0}-{s.X1}] from " +
                    string.Join(", ", segs.Where(o => ways[o].ContainsKey(s)).OrderByDescending(o => ways[o][s]).Take(5).Select(o => $"{o.Floor}[{o.X0}-{o.X1}]x{ways[o][s]}")));
            var dashBack = Spread(s => segs.Where(o => ways[o].ContainsKey(s) || withDash[o].Contains(s)), first);
            log.AppendLine($"without a dash {reached.Count} of {segs.Count}, with it {dashed.Count}; back to the start without a dash from {back.Count}, with it from {dashBack.Count}");
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "reach_test.txt"), log.ToString());
        }
    }
}