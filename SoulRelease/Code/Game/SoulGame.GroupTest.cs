using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SoulRelease.Combat;
using SoulRelease.Enemies;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public sealed partial class SoulGame
    {
        /// <summary>
        /// --moves --group-test --map graveyard: do enemies pass each other while they walk (but not a boss), and spread out when they stand,
        /// so that each can be seen? Also how often a crowd hits a hero who stands there. Writes group_test_[map].txt.
        /// </summary>
        private void GroupTest()
        {
            const float dt = 1f / 60f;
            var log = new StringBuilder(); int wrong = 0;
            StartRun();
            float floor = player.Body.Feet.Y, mid = map.PixelWidth / 2f;
            void Say(bool ok, string what) { if (!ok) wrong++; log.AppendLine($"{(ok ? "ok   " : "WRONG")} {what}"); }
            EnemyActor Put(string id, float x) { SpawnEnemy(enemyFile.Enemies.First(e => e.Id == id), new Vector2(x, floor)); return enemies[^1]; }
            void Step(float heroX, bool alert = true)
            {
                player.Heal(99); GameClock.Tick(dt); float d = GameClock.Delta;
                input.Override(0f, false, false, false, false, false, false, false);
                player.Update(input, map, enemies.Cast<IHittable>(), d);
                player.Body.Feet = new Vector2(heroX, floor); player.Body.Velocity = Vector2.Zero;
                foreach (var e in enemies) { if (alert && e.Data.NeedsSight) e.Alert(); e.Update(enemyContext, d); }
                SpawnSummoned(); EnemyActor.Separate(enemies, map, d); enemies.RemoveAll(e => e.Remove);
            }
            void Fresh(float heroX) { StartRun(); enemies.Clear(); player.Body.Feet = new Vector2(heroX, floor); }

            // ---- a fast one behind a slow one (needs a long level floor)
            if (runMap == "graveyard") foreach (var (fast, slow) in new[] { ("ghoul", "husk_brute"), ("ravager", "husk_brute"), ("ravager", "shieldbearer"), ("shieldbearer", "husk_brute") })
            {
                float Time(bool blocked)
                {
                    float sum = 0f;
                    for (int n = 0; n < 6; n++)
                    {
                        Fresh(mid - 200f);
                        if (blocked) { var s = Put(slow, mid + 60f); s.Alert(); }
                        var f = Put(fast, mid + 110f); while (f.Current == EnemyActor.State.Spawning) Step(mid - 200f, false);
                        if (blocked) enemies[0].Body.Feet = new Vector2(mid + 60f, floor);
                        f.Body.Feet = new Vector2(mid + 110f, floor); f.Body.Velocity = Vector2.Zero;
                        float t = 0f; for (; t < 15f && MathF.Abs(f.Body.Feet.X - player.Body.Feet.X) > 60f; t += dt) Step(mid - 200f);
                        sum += t / 6f;
                    }
                    return sum;
                }
                float free = Time(false), held = Time(true);
                Say(held < free * 1.35f + 0.3f, $"{fast}: {free:0.0} s to him alone, {held:0.0} s with a {slow} in front");
            }

            // ---- a crowd around a hero who stands still
            foreach (var kinds in new[] { new[] { "ghoul", "ghoul", "ghoul", "ghoul", "ghoul" }, new[] { "ghoul", "ghoul", "ghoul", "shieldbearer", "ravager", "husk_brute" }, new[] { "husk_brute", "husk_brute", "shieldbearer", "shieldbearer" } })
            {
                Fresh(mid); int hits = 0, frames = 0, stacked = 0, pairs = 0, turns = 0, starts = 0;
                Action<HitInfo> count = h => { if (h.Target == player) hits++; }; GameEvents.Hit += count;
                for (int i = 0; i < kinds.Length; i++) Put(kinds[i], mid + 90f + i * 25f);
                var facing = new Dictionary<EnemyActor, int>(); var anim = new Dictionary<EnemyActor, string>();
                for (float t = 0f; t < 34f; t += dt)
                {
                    Step(mid); if (t < 4f || GameClock.Delta <= 0f) { if (t < 4f) hits = 0; continue; }
                    frames++;
                    for (int i = 0; i < enemies.Count; i++)
                    {
                        var a = enemies[i]; string now = a.Animator.Current?.Name;
                        if (facing.TryGetValue(a, out int was) && was != a.Facing) turns++; facing[a] = a.Facing;
                        if (anim.TryGetValue(a, out var old) && old != now && now is "run" or "walk") starts++; anim[a] = now;
                        for (int j = i + 1; j < enemies.Count; j++)
                        {
                            pairs++;
                            if (Vector2.Distance(a.Body.Feet, enemies[j].Body.Feet) < 6f) stacked++;
                        }
                    }
                }
                GameEvents.Hit -= count;
                float share = 100f * stacked / pairs, busy = (float)starts / frames * 60f / kinds.Length;
                int left = enemies.Count(e => e.Body.Feet.X < mid);
                Say(share < 12f, $"{string.Join(", ", kinds.GroupBy(k => k).Select(g => $"{g.Count()} {g.Key}"))}: two on one spot {share:0.0}% of the time, {hits} hits on him in 30 s, each starts walking {busy:0.00} and turns {(float)turns / frames * 60f / kinds.Length:0.00} times a second, {left} on his left at the end");
            }

            // ---- nobody walks through a boss
            {
                Fresh(mid - 200f); var boss = Put("husk_elder", mid); var brute = Put("husk_brute", mid + 80f); float nearest = 999f;
                while (boss.Current == EnemyActor.State.Spawning || brute.Current == EnemyActor.State.Spawning) Step(mid - 200f, false);
                for (float t = 0f; t < 8f; t += dt) { boss.Body.Feet = new Vector2(mid, floor); Step(mid - 200f); nearest = MathF.Min(nearest, brute.Body.Feet.X - mid); }
                Say(nearest > 10f, $"a brute behind Gormaul stays behind him ({nearest:0} px from his middle)");
            }
            log.AppendLine($"wrong: {wrong}");
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, $"group_test_{runMap}.txt"), log.ToString());
        }
    }
}
