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
        /// --moves --wits-test --map graveyard, without drawing (wits_test_graveyard.txt): the Husk Brute never just stands there while the hero
        /// strikes at it, from the floor, from a step or out of the air; the Wraith keeps its smoke when struck and darts out of the way; and
        /// impatient Grave Crawlers find their way to the hero.
        /// </summary>
        private void WitsTest()
        {
            const float dt = 1f / 60f;
            var log = new StringBuilder(); int wrong = 0;
            void Say(bool ok, string what) { if (!ok) wrong++; log.AppendLine($"{(ok ? "ok   " : "WRONG")} {what}"); }
            StartRun();
            EnemyActor Put(string id, Vector2 at) { SpawnEnemy(enemyFile.Enemies.First(e => e.Id == id), at); return enemies[^1]; }
            void Fresh(Vector2 hero) { StartRun(); enemies.Clear(); projectiles.Clear(); enemyContext.Summoned.Clear(); player.Body.Feet = hero; }

            // ---- the brute
            var brute = enemyFile.Enemies.First(e => e.Id == "husk_brute");
            var spots = new NavGraph(map, 0f, 1100f, 50f, brute.Body.H, brute.Body.W).Segments.Where(s => s.Right - s.Left > 20f).ToList();
            var idle = new SortedDictionary<string, (int Cases, float Sum, float Worst, string Where)>();
            foreach (var s in spots)
                foreach (float at in new[] { 0.05f, 0.5f, 0.95f })
                    foreach (float gap in new[] { -45f, -30f, -12f, 12f, 30f, 45f })
                        foreach (float up in new[] { 0f, 16f, 32f, 48f })
                        {
                            var feet = new Vector2(MathUtil.Lerp(s.Left, s.Right, at), s.FeetY); var hero = feet + new Vector2(gap, -up);
                            var box = new Physics2D.Aabb(hero.X - 7f, hero.Y - 40f, 14f, 39f);
                            bool stone = false; for (int i = 0; i <= 2; i++) for (int j = 0; j <= 3; j++) if (map.Get(Physics2D.TileMap.ToTile(box.Left + i * 7f), Physics2D.TileMap.ToTile(box.Top + j * 12.9f)) == Physics2D.TileKind.Solid) stone = true;
                            if (stone) continue;
                            Fresh(hero); var e = Put("husk_brute", feet);
                            float still = 0f, worst = 0f;
                            for (int i = 0; i < 60 * 8; i++)
                            {
                                player.Heal(99); player.Body.Feet = hero; player.Body.Velocity = Vector2.Zero;
                                if (i > 60 && i % 25 == 0) e.TakeHit(new HitInfo(player, e, "test", 0, e.Body.Feet), Vector2.Zero);
                                e.Update(enemyContext, dt); projectiles.Update(map, player, hero, dt);
                                bool near = MathF.Abs(e.Body.Feet.X - hero.X) < 46f && e.Body.Feet.Y - hero.Y is > -20f and < 50f; // it may have walked off and down below him
                                still = i > 60 && near && e.Current == EnemyActor.State.Chase && MathF.Abs(e.Body.Velocity.X) < 5f ? still + dt : 0f;
                                worst = MathF.Max(worst, still);
                            }
                            bool ground = map.Get(Physics2D.TileMap.ToTile(hero.X), Physics2D.TileMap.ToTile(hero.Y + 1f)) != Physics2D.TileKind.Empty;
                            string kind = $"hero {up:00} px higher, {(up == 0 || ground ? "standing" : "in the air")}, {(map.StoneBetween(e.Body.Box.Center, box.Center) ? "stone between" : "clear")}, {MathF.Abs(gap):0} px away";
                            idle.TryGetValue(kind, out var k);
                            idle[kind] = (k.Cases + 1, k.Sum + worst, MathF.Max(k.Worst, worst), worst > k.Worst ? $"{feet.X:0},{feet.Y:0} hero {hero.X:0},{hero.Y:0}" : k.Where);
                        }
            foreach (var (k, v) in idle.Where(k => k.Key.Contains("clear"))) Say(v.Worst < 2.1f, $"husk brute, {k}: {v.Cases} cases, stands idle {v.Sum / v.Cases:0.0} s on average, {v.Worst:0.0} at most ({v.Where})");

            // ---- the wraith: its smoke stays when it is struck, and it darts out of the way
            float floor, mid = map.PixelWidth / 2f; StartRun(); floor = player.Body.Feet.Y; mid = player.Body.Feet.X;
            void Step(bool light, bool dash, float move = 0f)
            {
                player.Heal(99);
                input.Override(move, false, false, false, light, false, dash, false);
                player.Update(input, map, enemies.Cast<IHittable>(), dt);
                foreach (var e in enemies) e.Update(enemyContext, dt);
                projectiles.Update(map, player, player.Body.Box.Center, dt);
            }
            int kept = 0, struck = 0, gone = 0, killed = 0;
            for (int n = 0; n < 20; n++)
            {
                Fresh(new Vector2(mid, floor)); var w = Put("wraith", new Vector2(mid + 190f, floor - 40f)); w.Health = 50;
                for (int i = 0; i < 400 && projectiles.Smoke.Count < 6; i++) Step(false, false);
                int before = projectiles.Smoke.Count; if (before < 6) continue;
                struck++;
                w.TakeHit(new HitInfo(player, w, "test", 1, w.Body.Feet), new Vector2(60f, 0f));
                for (int i = 0; i < 20; i++) Step(false, false); // longer than smoke takes to go
                if (projectiles.Smoke.Count >= before / 2) kept++;
                w.TakeHit(new HitInfo(player, w, "test", 99, w.Body.Feet), Vector2.Zero); killed++;
                for (int i = 0; i < 20; i++) Step(false, false);
                if (projectiles.Smoke.Count == 0) gone++;
            }
            Say(struck > 15 && kept == struck && gone == killed, $"wraith struck {struck} times: its smoke stayed {kept} times, and went {gone} of {killed} times when it died");
            (int Tries, int Hit, int Dodged, int Swoops, float Far) Fight(bool dash, bool dodge)
            {
                int tries = 0, hit = 0, dodged = 0, swoops = 0, leaps = 0; float far = 0f, since = 9f; Vector2 start = default; EnemyActor w = null; void Count(HitInfo h) { if (h.Target == w) hit++; }
                GameEvents.Hit += Count;
                for (int n = 0; n < 6; n++)
                {
                    Fresh(new Vector2(mid, floor)); GameEvents.Hit += Count; w = Put("wraith", new Vector2(mid + 150f, floor - 60f)); float rest = 0f; bool was = false;
                    if (player.Data.Attacks.TryGetValue("dash", out var cut)) cut.Damage = dash ? 1 : 0;
                    var way = w.Data.Dodge; if (!dodge) w.Data.Dodge = null;
                    for (int i = 0; i < 60 * 60; i++)
                    {
                        w.Health = 50; rest -= dt; var off = w.Body.Box.Center - player.Body.Box.Center;
                        bool now = rest <= 0f && w.Seen > 0.99f && off.Length() > 45f && w.Body.Velocity.Length() < 130f && MathF.Abs(off.X) < (dash ? 85f : 72f) && MathF.Abs(off.Y) < 50f && w.Current == EnemyActor.State.Chase;
                        now &= MathF.Sign(off.X) == player.Facing; if (now) { tries++; rest = dash ? 2.6f : 0.7f; }
                        Step(now && !dash, now && dash, MathF.Sign(off.X) == player.Facing ? 0f : MathF.Sign(off.X) * 0.3f);
                        if (dash && rest < 1.6f) player.Body.Feet = new Vector2(mid, floor);
                        if (w.Dodged != leaps) { leaps = w.Dodged; since = 0f; start = w.Body.Feet; }
                        if ((since += dt) < 1f && w.Seen > 0.99f && w.Current == EnemyActor.State.Chase) far = MathF.Max(far, Vector2.Distance(start, w.Body.Feet)); else since = 9f;
                        bool swoop = w.Current == EnemyActor.State.Attack; if (swoop && !was) swoops++; was = swoop;
                    }
                    w.Data.Dodge = way; dodged += w.Dodged; leaps = 0; since = 9f;
                }
                if (player.Data.Attacks.TryGetValue("dash", out var c)) c.Damage = 0;
                return (tries, hit, dodged, swoops, far);
            }
            foreach (bool dash in new[] { false, true })
            {
                var a = Fight(dash, false); var b = Fight(dash, true);
                float then = a.Hit / (float)Math.Max(1, a.Tries), now = b.Hit / (float)Math.Max(1, b.Tries);
                Say(now < then * 0.75f && now > 0.05f && b.Swoops > a.Swoops * 0.4f && b.Far < 85f, $"wraith and a hero who {(dash ? "cuts at it with a dash" : "swings at it")}: {b.Tries} tries, leapt aside {b.Dodged} times and {b.Far:0} px at most, hit {now * 100:0}% (without leaping {then * 100:0}% of {a.Tries}); swooped {b.Swoops} times (without {a.Swoops})");
            }

            // ---- the crawlers: come for him when they lose their patience, as far as crawling gets them
            var crawler = enemyFile.Enemies.First(e => e.Id == "grave_crawler");
            var nav = enemyContext.NavFor(0f, crawler.Gravity, crawler.MoveSpeed * 1.7f, crawler.Body.H, crawler.Body.W);
            var floors = nav.Segments.Where(s => s.Right - s.Left > 40f).ToList();
            int cases = 0, ways = 0, came = 0; var lost = new StringBuilder(); int skip = Math.Max(1, floors.Count * floors.Count / 500);
            for (int n = 0; n < floors.Count * floors.Count; n += skip)
            {
                var from = floors[n / floors.Count]; var to = floors[n % floors.Count];
                var hero = new Vector2((to.Left + to.Right) / 2f, to.FeetY); var at = new Vector2(MathUtil.Lerp(from.Left, from.Right, 0.3f), from.FeetY);
                if (MathF.Abs(at.X - hero.X) > 500f) continue;
                cases++;
                if (from != to && nav.NextMove(nav.SegmentAt(at, true, 17f), nav.SegmentAt(hero, true, 9f), at.X, hero.X, crawler.MoveSpeed) == null) continue;
                ways++; Fresh(hero); var c = Put("grave_crawler", at); bool sent = false, there = false;
                for (int i = 0; i < 60 * 40 && !there; i++)
                {
                    if (!sent && c.Current == EnemyActor.State.Chase) { c.SetOut(); sent = true; }
                    player.Heal(99); player.Body.Feet = hero; player.Body.Velocity = Vector2.Zero;
                    c.Update(enemyContext, dt); there = sent && !c.Hunting && c.Alive;
                }
                if (there) came++; else if (lost.Length < 600) lost.AppendLine($"       from {at.X:0},{at.Y:0} to {hero.X:0},{hero.Y:0}: got to {c.Body.Feet.X:0},{c.Body.Feet.Y:0} {c.NavDebug}");
            }
            Say(ways > 3 && came == ways, $"impatient crawlers: {cases} places, in {ways} they can crawl to him: {came} find him\n{lost}");
            // on a stretch of even floor
            var wide = floors.OrderByDescending(s => s.Right - s.Left).First();
            Fresh(new Vector2(wide.Left + 20f, wide.FeetY)); mid = wide.Left + 20f; floor = wide.FeetY; var first = Put("grave_crawler", new Vector2(mid + 100f, floor)); var second = Put("grave_crawler", new Vector2(mid + 230f, floor));
            float hears = -1f;
            for (int i = 0; i < 60 * 5 && hears < 0f; i++) { Step(false, false); hunt.Update(enemies, map, 9, dt); if (second.Heard || second.After) hears = i * dt; }
            Say(hears >= 0f && hears < 3f, $"a crawler sees him: the one behind it hears of it after {hears:0.0} s");
            log.AppendLine($"wrong: {wrong}");
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, $"wits_test_{runMap}.txt"), log.ToString());
        }
    }
}
