using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SoulRelease.Combat;
using SoulRelease.Data;
using SoulRelease.Enemies;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public sealed partial class SoulGame
    {
        /// <summary>
        /// --moves --husk-test --map X (husk_test_X.txt): the Husks' moves against a hero who stands still, on their level and out of
        /// reach; that no blow moves a Husk Brute and that he has to see the hero first; and that Ravager, Shieldbearer and
        /// Husk Brute come down from every platform to a hero below.
        /// </summary>
        private void HuskTest()
        {
            const float dt = 1f / 60f;
            var log = new StringBuilder();
            int wrong = 0;
            void Say(bool ok, string what) { if (!ok) wrong++; log.AppendLine($"{(ok ? "ok   " : "WRONG")} {what}"); }
            StartRun();
            var nobody = Array.Empty<IHittable>();
            var hits = new Dictionary<string, int>();
            void Note(HitInfo h) { if (h.Target == player) hits[h.AttackId] = hits.GetValueOrDefault(h.AttackId) + 1; }
            GameEvents.Hit += Note;
            EnemyData Of(string id) { var d = enemyFile.Enemies.First(e => e.Id == id); d.SpawnTime = 0.02f; return d; }
            EnemyActor Put(string id, Vector2 at) { var d = Of(id); var e = new EnemyActor(d, library.LoadSet(d.Sprites), at); enemies.Clear(); projectiles.Clear(); enemies.Add(e); return e; }
            void Step(EnemyActor e, Vector2? heroStays)
            {
                player.Heal(99);
                input.Override(0f, false, false, false, false, false, false, false);
                player.Update(input, map, nobody, dt);
                if (heroStays is { } at) { player.Body.Feet = at; player.Body.Velocity = Vector2.Zero; }
                e.Update(enemyContext, dt);
                projectiles.Update(map, player, player.Body.Box.Center, dt);
            }
            var nav = enemyContext.NavFor(0f, 1100f, 100f, 76f, 52f);
            // the longest floor of this map with room for the big one
            var arena = projectiles.Tremors.Arena; // where stones may fall: on the maps with a boss room it all happens in there
            var ground = nav.Segments.Where(s => !s.OneWay && projectiles.Tremors.InArena(new Vector2((s.Left + s.Right) / 2f, s.FeetY))).OrderByDescending(s => s.Right - s.Left).First();
            float floor = ground.FeetY, mid = (ground.Left + ground.Right) / 2f, reach = MathF.Min(200f, (ground.Right - ground.Left) / 2f - 40f);

            // ---- the brute: nothing moves him, and he has to see the hero
            var hero = new Vector2(mid - 26f, floor);
            foreach (var id in player.Data.Attacks.Keys.Where(k => player.Data.Attacks[k].Hitbox != null))
            {
                var b = Put("husk_brute", new Vector2(mid, floor));
                player.Body.Feet = new Vector2(mid - 600f, floor - 300f);
                for (int i = 0; i < 5; i++) b.Update(enemyContext, dt);
                var was = b.Body.Velocity;
                b.TakeHit(new HitInfo(player, b, id, 1, b.Body.Feet), new Vector2(player.Data.Attacks[id].Knockback, -60f));
                Say((b.Body.Velocity - was).Length() < 0.01f, $"brute hit by {id}: not moved");
            }
            {
                var b = Put("husk_brute", new Vector2(mid, floor)); b.Facing = -1;
                bool noticed = false; hero = new Vector2(MathF.Max(ground.Left + 12f, mid - 300f), floor); float gap = mid - hero.X;
                if (gap > 230f)
                {
                    for (int i = 0; i < 60; i++) { Step(b, hero); noticed |= b.Aggro; }
                    Say(!noticed, $"brute, hero {gap:0} px away: doesn't know about him");
                }
                b = Put("husk_brute", new Vector2(mid, floor)); b.Facing = -1;
                for (int i = 0; i < 60; i++) Step(b, new Vector2(mid - 120f, floor));
                Say(b.Aggro, "brute, hero 120 px in front of him: sees him");
            }

            // ---- their moves; the first Gormaul is the weaker one
            Say(Of("husk_elder").MaxHealth < Of("husk_elder_chained").MaxHealth, "the first Gormaul has less health than the Unchained");
            foreach (var id in new[] { "husk_brute", "husk_elder", "husk_elder_chained" })
            foreach (bool above in new[] { false, true })
            {
                if (above && id == "husk_brute") continue;
                hits.Clear();
                var used = new SortedDictionary<string, int>(); string last = null;
                var e = Put(id, new Vector2(mid + reach * 0.5f, floor));
                bool stone = false, fell = false; float t = 0f; int none = 0;
                for (int i = 0; i < 60 * 90; i++, t += dt)
                {
                    // he moves to another place every 6 s, or hangs out of reach
                    float side = (i / 360) % 2 == 0 ? -1f : 1f;
                    var at = above ? new Vector2(mid, floor - 130f) : new Vector2(mid + side * reach * ((i / 720) % 2 == 0 ? 1f : 0.45f), floor);
                    if (above && map.Get((int)(at.X / 16f), (int)(at.Y / 16f) - 1) == TileKind.Solid) at.Y = floor - 60f;
                    e.Alert();
                    Step(e, at);
                    string now = e.HuskMoveName;
                    if (now != null && now != last) used[now] = used.GetValueOrDefault(now) + 1;
                    last = now;
                    if (now == null) none++;
                    stone |= Physics.InStone(e.Body, map);
                    fell |= !e.Alive || e.Body.Feet.Y > floor + 2f;
                }
                string did = string.Join(" ", used.Select(u => $"{u.Key} {u.Value}")), hurt = string.Join(" ", hits.OrderBy(h => h.Key).Select(h => $"{h.Key} {h.Value}"));
                int moves = id == "husk_brute" || above ? 1 : id == "husk_elder" || reach < 150f ? 2 : 4;
                if (id == "husk_elder") Say(!used.ContainsKey("charge") && !used.ContainsKey("leap") && !hits.ContainsKey("elder_charge"), $"{id}: no charge and no leap");
                Say(used.Count >= moves && !stone && !fell, $"{id}, hero {(above ? "out of reach" : "on his floor")}, 90 s: {did}; hits: {hurt}{(stone ? "; IN STONE" : "")}{(fell ? "; FELL OR DIED" : "")}");
                if (above) Say(hits.ContainsKey("husk_stone"), $"{id}: stones hit a hero who hangs there");
            }

            // ---- stones only in the arena: hero on his way there, all around it, within reach of the roar sideways
            if (arena is { } room)
            {
                foreach (var (what, at) in new[] { ("above its ceiling", new Vector2(mid, room.Top - 20f)), ("left of it", new Vector2(room.Left - 60f, floor)), ("right of it", new Vector2(room.Right + 60f, floor)) })
                {
                    var e = Put("husk_elder_chained", new Vector2(Math.Clamp(at.X, room.Left + 60f, room.Right - 60f), floor)); e.Alert();
                    int roars = 0, astray = 0, loose = 0; // two come loose inside when he charges into the wall: those are fine
                    for (int i = 0; i < 60 * 25; i++)
                    {
                        Step(e, at);
                        if (e.HuskMoveName == "roar") roars++;
                        loose = Math.Max(loose, projectiles.Tremors.Stones);
                        foreach (var s in projectiles.Tremors.StoneSpots) if (s.X < room.Left || s.X > room.Right || s.Y > room.Bottom + 1f) astray++;
                    }
                    Say(roars == 0 && astray == 0 && loose <= 2, $"hero {what}: no roar in 25 s, no stone outside{(loose > 0 ? $", {loose} from a charge into the wall" : "")}");
                }
                var inside = Put("husk_elder_chained", new Vector2(mid, floor)); int seen = 0, outside = 0; float highest = 999f;
                for (int i = 0; i < 60 * 40; i++)
                {
                    Step(inside, new Vector2(i / 600 % 2 == 0 ? room.Left + 14f : room.Right - 14f, floor));
                    foreach (var s in projectiles.Tremors.StoneSpots) { seen++; if (s.X < room.Left || s.X > room.Right || s.Y > room.Bottom + 1f) outside++; }
                    highest = MathF.Min(highest, projectiles.Tremors.HighestStone - room.Top);
                }
                Say(seen > 0 && outside == 0 && highest >= 0f, $"hero at its walls: stones fall, none outside, the highest starts {highest:0} px under its ceiling");
            }

            // ---- down from every platform
            foreach (var id in new[] { "ravager", "shieldbearer", "husk_brute" })
            {
                var d = Of(id);
                var way = enemyContext.NavFor(0f, d.Gravity, d.MoveSpeed * 1.7f, d.Body.H, d.Body.W, stepUp: d.StepUp);
                int cases = 0, late = 0, wood = 0, lost = 0; float took = 0f;
                foreach (var from in way.Segments)
                {
                    var to = way.Segments.Where(s => s.FeetY > from.FeetY + 30f && s.FeetY < from.FeetY + 230f && way.NextMove(from, s) != null && s.Right > from.Left - 60f && s.Left < from.Right + 60f)
                        .OrderBy(s => MathF.Abs((s.Left + s.Right - from.Left - from.Right) / 2f)).FirstOrDefault();
                    if (to == null) continue;
                    var start = new Vector2((from.Left + from.Right) / 2f, from.FeetY);
                    var stands = new Vector2(Math.Clamp(start.X + 30f, to.Left + 10f, MathF.Max(to.Left + 10f, to.Right - 10f)), to.FeetY);
                    var e = Put(id, start);
                    if (Physics.InStone(e.Body, map)) continue;
                    e.Alert(); // it has seen him; whether it keeps after him is its own business
                    float t = 0f; bool there = false;
                    for (; t < 15f && !there; t += dt) { Step(e, stands); there = e.Body.Grounded && MathF.Abs(e.Body.Feet.Y - stands.Y) < 24f || e.Current == EnemyActor.State.Attack; }
                    cases++; took += t; if (from.OneWay) wood++;
                    if (there) continue;
                    if (!e.Aggro) { lost++; continue; } // too far away: it gave up, as it may
                    late++;
                    log.AppendLine($"   {id} from {start.X:0},{start.Y:0} to {stands.X:0},{stands.Y:0}: still at {e.Body.Feet.X:0},{e.Body.Feet.Y:0} aggro {e.Aggro} {e.NavDebug}");
                }
                Say(late == 0 && lost <= cases / 10 && cases > 0, $"{id}: comes down from {cases - late - lost} of {cases} platforms ({wood} of wood), {took / Math.Max(1, cases):0.0} s on average");
            }
            GameEvents.Hit -= Note;
            log.AppendLine(wrong == 0 ? "ALL OK" : $"{wrong} WRONG");
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, $"husk_test_{runMap}.txt"), log.ToString());
        }
    }
}
