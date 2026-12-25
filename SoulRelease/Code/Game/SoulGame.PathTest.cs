using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SoulRelease.Data;
using SoulRelease.Enemies;
using SoulRelease.Physics2D;
using SoulRelease.Waves;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    /// <summary>
    /// `--moves --path-test --map crypt`: puts every walking enemy on every platform (also half over its edges), the hero
    /// on every other one, and plays each case out without drawing. Writes path_test.txt: who never arrived although
    /// there is a way, and who turned left and right on the spot.
    /// </summary>
    public sealed partial class SoulGame
    {
        private void PathTest()
        {
            const float dt = 1f / 60f, seconds = 30f;
            StringBuilder text = new(), each = new(); // each: the time of every case, to compare two versions
            if (args.Contains("crypt"))
            {
                // A crawler in the left pit (a pillar stands at x 160-192): it must see the hero in there, but not behind the pillar
                var crawler = GameData.Load<EnemyDataFile>("data/enemies.json").Enemies.First(e => e.Brain == "crawler");
                crawler.SpawnTime = 0.01f;
                foreach (var (cx, hx) in new[] { (120f, 40f), (120f, 230f), (230f, 120f), (230f, 330f) })
                {
                    player.Body.Feet = new Vector2(hx, 336f);
                    var e = new EnemyActor(crawler, library.LoadSet(crawler.Sprites), new Vector2(cx, 336f));
                    bool saw = false;
                    for (int i = 0; i < 30; i++) { e.Update(enemyContext, dt); saw |= e.Aggro; }
                    text.AppendLine($"sight: crawler x {cx:0}, hero x {hx:0}: {(saw ? "sees" : "doesn't see")} {(saw == ((cx < 176f) == (hx < 176f)) ? "ok" : "WRONG")}");
                }
            }
            foreach (var data in GameData.Load<EnemyDataFile>("data/enemies.json").Enemies.Where(e => e.Brain is "chaser" or "crawler" or "ravager").Where(e => !args.Contains("--only") || args.Contains(e.Id)))
            {
                data.SpawnTime = 0.01f;
                data.Husk = null; // only how they walk: their moves reach farther than their feet
                bool chases = data.Brain != "crawler";
                var sprites = library.LoadSet(data.Sprites);
                float leap = data.LeapSpeed > 0f ? data.LeapSpeed : data.MoveSpeed * 1.7f, half = data.Body.W / 2f;
                var nav = enemyContext.NavFor(chases ? data.NavJump : 0f, data.Gravity, leap, data.Body.H, data.Body.W);
                int cases = 0, ways = 0, late = 0, shaky = 0; float took = 0f; int leapt = 0;
                bool big = map.Width > 60; // a big map: one start per platform, or it takes hours
                foreach (var from in nav.Segments)
                foreach (float x in big ? new[] { (from.Left + from.Right) / 2f } : new[] { from.Left - half + 3f, from.Left + 4f, (from.Left + from.Right) / 2f, from.Right - 4f, from.Right + half - 3f })
                {
                    if (InStone(new Vector2(x, from.FeetY), data.Body.W, data.Body.H)) continue;
                    foreach (var to in nav.Segments)
                    {
                        if (to == from) continue;
                        if (big && (!chases || MathF.Abs(to.Left - from.Left) > 420f || nav.NextMove(from, to) == null)) continue;
                        player.Body.Feet = new Vector2((to.Left + to.Right) / 2f, to.FeetY);
                        bool way = chases && nav.NextMove(from, to) != null;
                        var e = new EnemyActor(data, sprites, new Vector2(x, from.FeetY));
                        bool there = false;
                        int dir = 0, turns = 0, quick = 0;
                        float lastTurn = -9f, t = 0f;
                        for (; t < seconds && !there; t += dt)
                        {
                            e.Alert();
                            e.Update(enemyContext, dt);
                            there = e.Current == EnemyActor.State.Attack;
                            if (e.Facing == dir) continue;
                            if (dir != 0) { turns++; if (t - lastTurn < 0.35f) quick++; lastTurn = t; }
                            dir = e.Facing;
                        }
                        cases++; if (way) each.AppendLine($"{data.Id} {from.Id} {x:0} {to.Id} {t:0.00}");
                        if (way) { ways++; took += t; if (nav.NextMove(from, to, x, player.Body.Feet.X, data.MoveSpeed) is { Kind: NavGraph.Move.Jump } l && l.To.Floor >= from.Floor) leapt++; }
                        bool missed = way && !there, shakes = quick > 4;
                        if (missed) late++;
                        if (shakes) shaky++;
                        if (missed || shakes) text.AppendLine($"  {data.Id} from row {from.Floor} x {x:0} to hero row {to.Floor} x {player.Body.Feet.X:0}: {(missed ? "NEVER ARRIVED" : way ? "arrived" : "no way")}, now {e.Body.Feet.X:0},{e.Body.Feet.Y:0}, turns {turns}, quick {quick}, {e.NavDebug}");
                    }
                }
                if (chases && data.CanJump && !big) SpreadTest(text, data, sprites, nav);
                text.AppendLine($"{data.Id}: {cases} cases, {ways} with a way, never arrived {late}, shaking {shaky}; {took / Math.Max(1, ways):0.00} s on average, {leapt} begin with a leap across a gap");
            }
            if (map.Width > 44) { SpawnTest(text, "spawns"); FillPit(); SpawnTest(text, "spawns after the Seraph"); } // on one-screen maps walkers may start on a high ledge and come down
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, $"path_test_{runMap}.txt"), text.ToString());
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, $"path_times_{runMap}.txt"), each.ToString());
        }

        /// <summary>The floor as the Seraph leaves it: the hole in it closed.</summary>
        private void FillPit()
        {
            if (!SeraphRoom.OnMap.TryGetValue(runMap, out var room)) return;
            for (int x = room.Pit[0]; x <= room.Pit[2]; x++)
            for (int y = room.Pit[1]; y <= room.Pit[3]; y++) map.Set(x, y, TileKind.Solid);
            if (room.StatueRow > room.Room[2]) map.RaiseMarkers(room.Pit[0], room.Pit[2], room.StatueRow * 16f, room.Room[2] * 16f);
        }

        /// <summary>Plays the spawns of 25 waves with the hero in different places: nobody may appear where he can't go, except ghosts, which go through stone to him.</summary>
        private void SpawnTest(StringBuilder text, string title)
        {
            var file = GameData.Load<EnemyDataFile>("data/enemies.json").Enemies;
            bool Flies(string id) => file.First(e => e.Id == id).Flying;
            bool Ghost(string id) => file.First(e => e.Id == id).ThroughStone;
            var who = new SortedDictionary<string, int>();
            var start = map.Markers.First(m => m.Id == 'P').Feet;
            var places = map.Markers.Where(m => m.Id == 'S' && waves.HeroCanReach(start, m.Feet)).Select(m => m.Feet).Append(start).ToList();
            var director = new WaveDirector(GameData.Load<WaveFileData>("data/waves.json"), map, Flies, runMap) { HeroCanReach = waves.HeroCanReach, IsGhost = Ghost };
            int walkers = 0, lost = 0;
            for (int wave = 1; wave <= 25; wave++, director.SkipWave())
                for (int i = 0; i < 4000 && director.Current is WaveDirector.Phase.Banner or WaveDirector.Phase.Fighting && director.Wave == wave; i++)
                    foreach (var s in director.Update(0.05f, 0, places[i % places.Count]))
                    {
                        if (Ghost(s.EnemyId)) continue;
                        walkers++;
                        if (waves.HeroCanReach(start, s.Feet)) continue;
                        lost++; who[s.EnemyId] = who.GetValueOrDefault(s.EnemyId) + 1;
                    }
            var closed = map.Markers.Where(m => m.Id == 'S' && !waves.HeroCanReach(start, m.Feet)).Select(m => $"{m.Feet.X / 16f:0},{m.Feet.Y / 16f:0}");
            text.AppendLine($"{title}: {walkers} enemies, {lost} where the hero can't go{(lost == 0 ? " ok" : " WRONG " + string.Join(", ", who.Select(w => $"{w.Key} {w.Value}")))}; spots left out: {string.Join(" ", closed)}");
        }

        /// <summary>
        /// Sends 60 of them, one after another, from places on the ground to the hero on each higher platform, and lists
        /// where they jumped from and to. They must not all climb at the same spot.
        /// </summary>
        private void SpreadTest(StringBuilder text, EnemyData data, Presentation.SpriteSet sprites, NavGraph nav)
        {
            const float dt = 1f / 60f;
            var ground = nav.Segments.OrderByDescending(s => s.Floor).ThenByDescending(s => s.X1 - s.X0).First();
            foreach (var to in nav.Segments.Where(s => s.Floor < ground.Floor))
            {
                player.Body.Feet = new Vector2((to.Left + to.Right) / 2f, to.FeetY);
                if (nav.NextMove(ground, to) == null) continue;
                var takeOffs = new Dictionary<int, int>();
                var last = new Dictionary<int, int>();
                float total = 0f; int arrived = 0;
                for (int n = 0; n < 60; n++)
                {
                    var e = new EnemyActor(data, sprites, new Vector2(MathUtil.Lerp(ground.Left + 20f, ground.Right - 20f, n / 59f), ground.FeetY));
                    bool up = false, first = true; float landX = 0f, t = 0f;
                    for (; t < 30f; t += dt)
                    {
                        float x = e.Body.Feet.X;
                        e.Alert();
                        e.Update(enemyContext, dt);
                        if (!up && e.Body.Velocity.Y < -200f && first) { int k = (int)(x / 16f); takeOffs[k] = takeOffs.GetValueOrDefault(k) + 1; first = false; }
                        up = e.Body.Velocity.Y < 0f;
                        if (e.Body.Grounded && MathF.Abs(e.Body.Feet.Y - to.FeetY) < 2f && landX == 0f) landX = e.Body.Feet.X;
                        if (e.Current == EnemyActor.State.Attack) { arrived++; total += t; break; }
                    }
                    if (landX > 0f) { int k = (int)(landX / 16f); last[k] = last.GetValueOrDefault(k) + 1; }
                }
                string List(Dictionary<int, int> d) => string.Join(" ", d.OrderBy(p => p.Key).Select(p => $"{p.Key}:{p.Value}"));
                text.AppendLine($"  climb to row {to.Floor} x {to.X0}-{to.X1}: {arrived}/60 arrived, avg {total / Math.Max(1, arrived):0.0}s; first jump at column {List(takeOffs)}; got onto it at column {List(last)}");
            }
        }

        private bool InStone(Vector2 feet, float w, float h)
        {
            for (float y = feet.Y - h + 1f; y < feet.Y + 7f; y += 8f)
            for (float x = feet.X - w / 2f + 1f; x < feet.X + w / 2f + 7f; x += 8f)
                if (map.Get(TileMap.ToTile(MathF.Min(x, feet.X + w / 2f - 1f)), TileMap.ToTile(MathF.Min(y, feet.Y - 1f))) == TileKind.Solid) return true;
            return false;
        }
    }
}
