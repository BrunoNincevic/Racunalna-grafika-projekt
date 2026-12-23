using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SoulRelease.Enemies;
using SoulRelease.Player;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public sealed partial class SoulGame
    {
        /// <summary>
        /// --moves --jump-test --map castle: does the hero ever twitch in a jump? From every floor he makes a few hundred plain
        /// jumps (no dash, no attack) and every frame in the air is checked: the body may only move as far as its speed says, the
        /// picture may not slide on the body, he may not turn round by himself, and no pose may flash by. Writes jump_test.txt.
        /// </summary>
        private void JumpTest()
        {
            const float dt = 1f / 60f;
            StartRun();
            enemies.Clear();
            var nav = new NavGraph(map, 0f, 1100f, 150f, player.Body.Height, player.Body.Width);
            var rng = new Random(5);
            var count = new Dictionary<string, int>(); var worst = new Dictionary<string, (float Size, string Where)>();
            int jumps = 0, bad = 0;
            foreach (var s in nav.Segments)
            for (int n = 0; n < 300; n++)
            {
                player.Heal(99);
                player.Body.Velocity = Vector2.Zero;
                player.Body.Feet = new Vector2(s.Left + 9f + (float)rng.NextDouble() * MathF.Max(0f, s.Right - s.Left - 18f), s.FeetY);
                void Step(float move, bool jump, bool held) { input.Override(move, jump, held, false, false, false, false, false); player.Update(input, map, enemies, dt); }
                for (int i = 0; i < 40; i++) Step(0f, false, false);
                if (!player.Body.Grounded) continue;
                int dir = rng.Next(3) - 1, hold = rng.Next(4, 40), change = n % 2 == 0 ? 999 : rng.Next(5, 45), dir2 = rng.Next(3) - 1, hp = player.Health;
                jumps++;
                bool twitched = false;
                string pose = null; int since = 0; float lastMove = 0f;
                for (int i = 0; i < 110; i++)
                {
                    float move = i < change ? dir : dir2;
                    Vector2 feet = player.Body.Feet, gap = player.ArtFeet - feet; int facing = player.Facing; var state = player.Current; var v0 = player.Body.Velocity;
                    Vector2 mid = Middle(); string was = player.Animator.Current?.Name; int wasFrame = player.Animator.Frame;
                    Step(move, i == 0, i < hold);
                    if (player.Health < hp) break;
                    if (player.Body.Grounded) { if (i > 3) break; continue; }
                    if (state == PlayerController.State.Mantle || player.Current == PlayerController.State.Mantle) break;
                    void Note(string what, float size)
                    {
                        twitched = true;
                        count[what] = count.GetValueOrDefault(what) + 1;
                        if (size > worst.GetValueOrDefault(what).Size) worst[what] = (size, $"frame {i}, feet {player.Body.Feet.X:0},{player.Body.Feet.Y:0}, move {move}, {player.Animator.Current?.Name}, jumped from {s.Left:0}-{s.Right:0} at {s.FeetY:0}");
                    }
                    var d = player.Body.Feet - feet; var v1 = player.Body.Velocity;
                    float reachX = MathF.Max(MathF.Abs(v0.X), MathF.Abs(v1.X)) * dt + 0.6f, reachY = MathF.Max(MathF.Abs(v0.Y), MathF.Abs(v1.Y)) * dt + 0.6f;
                    if (MathF.Abs(d.X) > reachX && i > 0 && state != PlayerController.State.WallSlide || MathF.Abs(d.Y) > reachY && i > 0) Note("body moved further than its speed", d.Length());
                    float slide = ((player.ArtFeet - player.Body.Feet) - gap).Length();
                    if ((player.ArtFeet.X - player.Body.Feet.X - gap.X) * v0.X < 0f) slide = MathF.Max(0f, slide - MathF.Abs(v0.X) * dt); // the picture waits at a wall for the body: no twitch
                    if (slide > 1.6f) Note($"picture slid on the body ({player.Current})", slide);
                    if (player.Facing != facing && player.Current != PlayerController.State.WallSlide && (move == 0f || MathF.Sign(move) != player.Facing) ) Note("turned round by himself", 1f);
                    float hop = (Middle() - mid - (player.Body.Feet - feet)).Length();
                    if (hop > 9f && player.Facing == facing) Note($"middle of the picture jumps, {was} {wasFrame} to {player.Animator.Current?.Name} {player.Animator.Frame}, facing {facing} by {Middle() - mid - (player.Body.Feet - feet)}", hop);
                    string now = player.Animator.Current?.Name;
                    if (now != pose) { if (pose != null && since < 6 && move == lastMove) Note($"pose flashed by: {pose} before {now}", 10f - since); pose = now; since = 0; }
                    since++; lastMove = move;
                }
                if (twitched) bad++;
            }
            Vector2 Middle() // of everything painted, where it is drawn
            {
                var a = player.Animator.Current; int f = player.Animator.Frame; var sum = Vector2.Zero;
                for (int i = 0; i < a.Painted[f].Length; i++) sum += a.PaintedPoint(f, i, player.ArtFeet, player.Facing);
                var shift = a.OffsetOf(f);
                return sum / a.Painted[f].Length + new Vector2(player.Facing != a.Facing ? -shift.X : shift.X, shift.Y);
            }
            var log = new StringBuilder();
            foreach (var (k, c) in count.OrderByDescending(p => p.Value)) log.AppendLine($"{c,6}x {k}: worst {worst[k].Size:0.0}: {worst[k].Where}");
            log.AppendLine($"{bad} of {jumps} jumps twitched");
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "jump_test.txt"), log.ToString());
        }
    }
}
