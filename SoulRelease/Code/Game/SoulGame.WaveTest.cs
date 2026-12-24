using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SoulRelease.Enemies;
using SoulRelease.Physics2D;
using SoulRelease.Waves;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public sealed partial class SoulGame
    {
        /// <summary>
        /// --moves --wave-test --map castle: plays waves 1-10 without drawing, with the hero waiting at five spots across the
        /// map. An enemy that gets to him is taken off; one that hasn't after 60 s is written down with where it is (a player
        /// has to go to it). Nobody may spawn in stone or acid, or die by itself. Writes wave_test_[map].txt.
        /// </summary>
        private void WaveTest()
        {
            const float dt = 1f / 60f;
            var log = new StringBuilder();
            int bad = 0, lost = 0, all = 0, came = 0;
            bool after = args.Contains("--after-seraph"); // with the floor closed as she leaves it: nobody may stay where he can't go
            StartRun();
            if (after) FillPit();
            var start = map.FindMarker('P', player.Body.Feet);
            var nav = new NavGraph(map, 0f, 1100f, 150f, player.Body.Height, player.Body.Width);
            var floors = nav.Segments.Where(s => s.X1 - s.X0 >= 3 && (!after || waves.HeroCanReach(start, new Vector2((s.Left + s.Right) / 2f, s.FeetY)))).OrderBy(s => s.X0 + s.X1).ToList();
            var spots = Enumerable.Range(0, 5).Select(i => floors[(int)((i + 0.5f) * floors.Count / 5f)]).ToList();
            var shut = new SortedDictionary<string, float>(); // seconds spent where he can't go
            foreach (var spot in spots)
            {
                var at = new Vector2((spot.Left + spot.Right) / 2f, spot.FeetY);
                log.AppendLine($"hero waits on floor {spot.Floor} [{spot.X0}-{spot.X1}]");
                for (int wave = args.Contains("--late") ? 11 : 1; wave <= (args.Contains("--late") ? 20 : 10); wave++)
                {
                    startWave = wave; // places the bosses change are as they are by then
                    StartRun();
                    if (after) FillPit();
                    while (waves.Wave < wave) waves.SkipWave();
                    int died = 0; void Died(object e) => died++;
                    GameEvents.EnemyDied += Died;
                    var seen = new Dictionary<EnemyActor, float>(); var late = new List<string>(); float t = 0f; int spawned = 0;
                    for (; t < 400f && waves.Current is WaveDirector.Phase.Banner or WaveDirector.Phase.Fighting && t < 400f; t += dt)
                    {
                        player.Heal(99); player.Body.Feet = at; player.Body.Velocity = Vector2.Zero;
                        foreach (var s in waves.Update(dt, enemies.Count(e => e.Alive), at))
                        {
                            SpawnEnemy(enemyFile.Enemies.First(k => k.Id == s.EnemyId), s.Feet); spawned++;
                            var e = enemies[^1];
                            int c = TileMap.ToTile(s.Feet.X), r = TileMap.ToTile(s.Feet.Y - 1f);
                            if (map.Get(c, r) != TileKind.Empty || map.InAcid(e.Body.Box, 0f)) { bad++; log.AppendLine($"  WRONG {s.EnemyId} spawned in {map.Get(c, r)} at {s.Feet.X:0},{s.Feet.Y:0}"); }
                            if (e.Data.Boss) log.AppendLine($"  wave {wave}: {s.EnemyId} rises at tile {c},{r + 1}");
                        }
                        foreach (var e in enemies)
                        {
                            if (!seen.ContainsKey(e)) seen[e] = t;
                            if (e.Data.NeedsSight && !after) e.Alert();
                            e.Update(enemyContext, dt);
                            if (after && (int)(t * 60f) % 30 == 0 && Stranded(e))
                                shut[e.Data.Id] = shut.GetValueOrDefault(e.Data.Id) + 0.5f;
                        }
                        SpawnSummoned();
                        EnemyActor.HealNearby(enemies, dt);
                        EnemyActor.Separate(enemies, map, dt);
                        if (!args.Contains("--no-rescue")) BringBackStranded(dt);
                        foreach (var e in enemies.ToList())
                        {
                            if (!e.Alive) { if (e.Remove) enemies.Remove(e); continue; }
                            if (e.Current == EnemyActor.State.Attack || Vector2.Distance(e.Body.Feet, at) < 40f) { came++; enemies.Remove(e); }
                            else if (t - seen[e] > 60f) { late.Add($"{e.Data.Id} at {e.Body.Feet.X / 16f:0},{e.Body.Feet.Y / 16f:0}"); enemies.Remove(e); }
                        }
                    }
                    GameEvents.EnemyDied -= Died;
                    all += spawned; lost += died;
                    if (waves.Current != WaveDirector.Phase.Cleared) { bad++; log.AppendLine($"  WRONG wave {wave} hangs: {waves.Current}, {waves.RemainingToSpawn} to spawn, {enemies.Count} alive"); }
                    log.AppendLine($"  wave {wave}: {spawned} spawned, done after {t:0} s, died by themselves {died}{(late.Count > 0 ? ", wait for him: " + string.Join("; ", late) : "")}");
                }
            }
            if (after) log.AppendLine($"seconds where the hero can't go: {(shut.Count == 0 ? "none" : string.Join(", ", shut.Select(p => $"{p.Key} {p.Value:0}")))}; brought back {broughtBack}");
            log.AppendLine($"{all} enemies, {came} came to him, {lost} died by themselves, {bad} WRONG");
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, $"wave_test_{runMap}.txt"), log.ToString());
        }
    }
}