using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SoulRelease.Combat;
using SoulRelease.Data;
using SoulRelease.Enemies;
using SoulRelease.Waves;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public sealed partial class SoulGame
    {
        /// <summary>
        /// --moves --hunt-test --map graveyard: do the ones who haven't seen the hero come looking for him, one after the other and
        /// no more than waves.json "hunt" allows? Plays a minute of several waves without drawing, with a hero who walks about on his floor and
        /// kills the nearest one every few seconds. Writes hunt_test_[map].txt with how many are after him; --no-hunt = without it, to compare.
        /// </summary>
        private void HuntTest()
        {
            const float dt = 1f / 60f;
            bool off = args.Contains("--no-hunt");
            var data = GameData.Load<WaveFileData>("data/waves.json").Hunt;
            var log = new StringBuilder(); var random = new Random(3);
            int wrong = 0, sent = 0, found = 0, gaveUp = 0, early = 0;
            float sumAfter = 0f, sumAlive = 0f, sumTime = 0f, least = 99f, closest = 99f; int heard = 0;
            void Check(bool ok, string what) { if (!ok) wrong++; log.AppendLine($"{(ok ? "ok   " : "WRONG")} {what}"); }
            var missed = new SortedDictionary<string, (int All, int Lost)>();
            int over = 0, shootersOver = 0;
            foreach (int wave in new[] { 4, 7, 9, 12, 14, 16, 18 })
            {
                startWave = wave; StartRun(); while (waves.Wave < wave) waves.SkipWave();
                var limit = data.Limits.Last(l => l.Wave <= wave);
                float home = player.Body.Feet.X, floor = player.Body.Feet.Y, x = home, goal = home, last = -99f, after = 0f, alive = 0f, time = 0f;
                int most = 0;
                var hunting = new HashSet<EnemyActor>(); var born = new Dictionary<EnemyActor, float>(); var knew = new HashSet<EnemyActor>();
                for (float t = 0f; t < 60f; t += dt)
                {
                    if ((int)(t * 60f) % 180 == 0) goal = home + random.Next(-200, 200);
                    float to = x + Math.Clamp(goal - x, -150f * dt, 150f * dt);
                    var spot = new Vector2(to, floor);
                    if (map.Get(Physics2D.TileMap.ToTile(to), Physics2D.TileMap.ToTile(floor + 2f)) == Physics2D.TileKind.Solid && map.Get(Physics2D.TileMap.ToTile(to), Physics2D.TileMap.ToTile(floor - 10f)) == Physics2D.TileKind.Empty) x = to; else spot.X = x;
                    player.Heal(99); player.Body.Feet = spot; player.Body.Velocity = Vector2.Zero;
                    foreach (var s in waves.Update(dt, enemies.Count(e => e.Alive), spot)) SpawnEnemy(enemyFile.Enemies.First(k => k.Id == s.EnemyId), s.Feet);
                    foreach (var e in enemies) { if (!born.ContainsKey(e)) born[e] = t; e.Update(enemyContext, dt); if (e.Aggro) knew.Add(e); }
                    foreach (var e in hunting.ToList()) if (!e.Hunting) { hunting.Remove(e); if (e.Aggro) found++; }
                    var before = enemies.Where(e => e.Hunting).ToHashSet();
                    var ears = enemies.Where(e => e.Heard).ToHashSet();
                    if (!off) hunt.Update(enemies, map, wave, dt);
                    foreach (var e in before) if (!e.Hunting) { gaveUp++; hunting.Remove(e); }
                    // besides the one that has just set out (whoever gave up in this very step no longer counts)
                    int now = enemies.Count(e => e.After) - 1, shoot = enemies.Count(e => e.After && e.Shoots) - 1;
                    foreach (var e in enemies.Where(e => e.Hunting && !before.Contains(e)))
                    {
                        sent++; hunting.Add(e); knew.Add(e); if (ears.Contains(e)) { heard++; closest = MathF.Min(closest, t - last); } else least = MathF.Min(least, t - last); last = t;
                        if (now >= limit.After + (ears.Contains(e) ? data.Alarm.Extra : 0)) over++;
                        if (e.Shoots && shoot >= limit.Shooters) shootersOver++;
                        if (!ears.Contains(e) && t - born[e] < data.Patience[0]) early++;
                    }
                    SpawnSummoned();
                    EnemyActor.Separate(enemies, map, dt); BringBackStranded(dt);
                    enemies.RemoveAll(e => e.Remove);
                    int on = enemies.Count(e => e.After);
                    most = Math.Max(most, on); after += on; alive += enemies.Count(e => e.Alive); time++;
                    if ((int)(t * 60f) % 240 == 0 && enemies.Where(e => e.After && e.CanBeHit && !e.Data.Boss).OrderBy(e => Vector2.Distance(e.Body.Feet, spot)).FirstOrDefault() is { } near)
                        near.TakeHit(new HitInfo(player, near, "test", 99, near.Body.Feet), Vector2.Zero);
                }
                foreach (var (e, from) in born) if (e.Data.NeedsSight && 60f - from > 20f) { missed.TryGetValue(e.Data.Id, out var m); missed[e.Data.Id] = (m.All + 1, m.Lost + (knew.Contains(e) ? 0 : 1)); }
                log.AppendLine($"      wave {wave}: {alive / time:0.0} alive, {after / time:0.0} after him, at most {most}");
                sumAfter += after; sumAlive += alive; sumTime += time;
            }
            log.AppendLine($"      in all {sumAlive / sumTime:0.0} alive, {sumAfter / sumTime:0.0} after him; never came: {string.Join(", ", missed.Select(m => $"{m.Key} {m.Value.Lost} of {m.Value.All}"))}");
            if (!off)
            {
                Check(sent > 5 && over == 0, $"{sent} set out to look for him, {over} of them over the limit");
                Check(shootersOver == 0, $"{shootersOver} shooters over their limit");
                Check(least > data.Gap - 0.05f, $"never less than {least:0.0} s between two");
                Check(closest > data.Alarm.Gap - 0.05f, $"{heard} of them had heard an alarm, never less than {closest:0.0} s between two");
                Check(early == 0, $"{early} set out sooner than after {data.Patience[0]:0} s");
                Check(found > gaveUp, $"{found} found him, {gaveUp} gave up");
            }
            log.AppendLine($"wrong: {wrong}");
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, $"hunt_test_{runMap}{(off ? "_off" : "")}.txt"), log.ToString());
        }
    }
}
