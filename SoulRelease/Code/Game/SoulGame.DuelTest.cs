using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using System.Text;
using SoulRelease.Combat;
using SoulRelease.Enemies;
using SoulRelease.Player;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public sealed partial class SoulGame
    {
        /// <summary>
        /// --moves --duel-test --map graveyard, without drawing (duel_test.txt): the Ravager against heroes who fight in different
        /// ways, and impatient Bone Casters all over the map, who have to shoot as soon as nothing is between them and him.
        /// </summary>
        private void DuelTest()
        {
            const float dt = 1f / 60f;
            var log = new StringBuilder(); int wrong = 0;
            void Say(bool ok, string what) { if (!ok) wrong++; log.AppendLine($"{(ok ? "ok   " : "WRONG")} {what}"); }
            StartRun();
            float floor = player.Body.Feet.Y, mid = map.PixelWidth / 2f;
            int onHero = 0, onHim = 0; EnemyActor foe = null; string mind = ""; var tally = new System.Collections.Generic.Dictionary<string,int>();
            var reach = new System.Collections.Generic.Dictionary<string,string>();
            void Fresh(float heroX) { StartRun(); enemies.Clear(); projectiles.Clear(); enemyContext.Summoned.Clear(); player.Body.Feet = new Vector2(heroX, floor); GameEvents.Hit += h => { if (h.Target == player) onHero++; else if (h.Target == foe) { onHim++; var k = h.AttackId + " | " + mind + " gap " + ((int)(MathF.Abs(foe.Body.Feet.X - player.Body.Feet.X) / 20) * 20); tally[k] = tally.GetValueOrDefault(k) + 1; } }; }
            EnemyActor Put(string id, Vector2 at) { SpawnEnemy(enemyFile.Enemies.First(e => e.Id == id), at); return enemies[^1]; }
            void Step(float move, bool light)
            {
                player.Heal(99); mind = foe?.Mind; if (player.Attack is { } pa && player.Current == PlayerController.State.Attack) reach[pa.Data.Id] = $"x{pa.Data.Hitbox.X} w{pa.Data.Hitbox.W} act {pa.Data.ActiveFrames[0]}-{pa.Data.ActiveFrames[1]} anim {player.Animator.Current.Frames.Length}@{player.Animator.Current.Fps}";
                input.Override(move, false, false, false, light, false, false, false);
                player.Update(input, map, enemies.Cast<IHittable>(), dt);
                foreach (var e in enemies) e.Update(enemyContext, dt);
                projectiles.Update(map, player, player.Body.Box.Center, dt);
                EnemyActor.Separate(enemies, map, dt);
            }

            // ---- the duels: where there is the most even floor round his height
            float space(float x) { float w = 0f; foreach (int d in new[] { -1, 1 }) for (float k = 0f; k < 260f; k += 8f) { int c = Physics2D.TileMap.ToTile(x + d * k), row = Physics2D.TileMap.ToTile(floor + 1f); if (map.Get(c, row) is not (Physics2D.TileKind.Solid or Physics2D.TileKind.OneWay) || map.Get(c, row - 1) == Physics2D.TileKind.Solid || map.Get(c, row - 3) == Physics2D.TileKind.Solid) break; w += 8f; if (k > 150f) w -= 4f; } return w; }
            for (float x = 40f; x < map.PixelWidth - 40f; x += 16f) if (space(x) > space(mid) + 1f) mid = x;
            log.AppendLine($"     the duels are at x {mid:0}, {space(mid):0} px of floor");
            (string Name, float HitsHim, float HitsHero) Duel(string name, Func<int, float, (float, bool)> plays, bool other = false, bool wall = false)
            {
                tally.Clear(); const int seconds = 60; onHero = onHim = 0; int hero = 0, him = 0;
                for (int n = 0; n < 4; n++)
                {
                    Fresh(mid - 60f); onHero = onHim = 0;
                    foe = Put("ravager", new Vector2(mid + 90f, floor));
                    EnemyActor dummy = null; string brain = null;
                    if (other) { dummy = Put("husk_brute", new Vector2(mid - 95f, floor)); brain = dummy.Data.Brain; dummy.Data.Brain = "dummy"; dummy.Data.ContactDamage = 0; }
                    for (int i = 0; i < 60 * seconds; i++)
                    {
                        if (foe.Alive) foe.Health = 6; if (wall && i % 240 == 0) { player.Body.Feet = new Vector2(140f, floor); foe.Body.Feet = new Vector2(80f, floor); } if (dummy != null) dummy.Health = 9;
                        float dx = (other ? dummy : foe).Body.Feet.X - player.Body.Feet.X;
                        var (move, light) = plays(i, dx);
                        Step(move, light);
                        // back to the middle from time to time, or everything happens in a corner
                        if (!wall && i % 900 == 899) { player.Body.Feet = new Vector2(mid - 60f, floor); foe.Body.Feet = new Vector2(mid + 60f, floor); }
                    }
                    if (dummy != null) dummy.Data.Brain = brain;
                    hero += onHero; him += onHim;
                }
                log.AppendLine("-- " + name); foreach (var k in tally.OrderByDescending(k => k.Value).Take(14)) log.AppendLine($"   {k.Value} {k.Key}");
                return (name, him / 4f, hero / 4f);
            }
            float turn(float dx) => MathF.Sign(dx) == player.Facing ? 0f : MathF.Sign(dx) * 0.3f;
            var duels = new[]
            {
                Duel("swings all the time, on the spot", (i, dx) => (turn(dx), i % 6 == 0)),
                Duel("runs at it, three swings, waits a second", (i, dx) => { int t = i % 130; return t < 70 ? (MathF.Abs(dx) > 40f ? MathF.Sign(dx) : turn(dx), MathF.Abs(dx) < 60f && t % 6 == 0) : (0f, false); }),
                Duel("one swing now and then", (i, dx) => (turn(dx), i % 80 == 0)),
                Duel("fights somebody else, his back to it", (i, dx) => (turn(dx), i % 90 < 45 && i % 6 == 0), other: true),
            }.ToList();
            if (runMap == "graveyard") duels.Add(Duel("swings all the time and has it with its back to the wall", (i, dx) => (turn(dx), i % 6 == 0), wall: true));
            foreach (var d in duels) Say(d.HitsHero >= d.HitsHim * (d.Name.Contains("wall") ? 0.15f : 0.28f), $"ravager, a minute with a hero who {d.Name}: struck {d.HitsHim:0.0} times, strikes him {d.HitsHero:0.0} times");

            foreach (var k in reach) log.AppendLine(k.ToString());
            // ---- impatient casters
            var caster = enemyFile.Enemies.First(e => e.Id == "bone_caster");
            var spots = new NavGraph(map, 0f, 1100f, 50f, caster.Body.H, caster.Body.W).Segments.Where(s => s.Right - s.Left > 40f).ToList();
            int cases = 0, open = 0, shot = 0, blind = 0; float slowest = 0f, farthest = 0f; var quiet = new StringBuilder();
            foreach (var a in spots) foreach (var b in spots) foreach (float side in new[] { 0.1f, 0.9f })
            {
                Fresh(mid); player.Body.Feet = new Vector2(MathUtil.Lerp(b.Left, b.Right, side), b.FeetY);
                var hero = player.Body.Feet; var c = Put("bone_caster", new Vector2(MathUtil.Lerp(a.Left, a.Right, 1f - side), a.FeetY));
                if (Vector2.Distance(c.Body.Feet, hero) < 40f || MathF.Abs(c.Body.Feet.X - hero.X) > 900f) continue;
                float sees = 0f; bool cast = false, sent = false; cases++;
                camera.Start(map, player);
                for (int i = 0; i < 60 * 12 && !cast; i++)
                {
                    if (!c.Aggro && c.Current == EnemyActor.State.Chase) { c.SetOut(); sent = true; }
                    Step(0f, false); player.Body.Feet = hero; player.Body.Velocity = Vector2.Zero;
                    var at = c.Body.Box.Center - camera.View;
                    bool clear = !map.StoneBetween(c.Body.Box.Center, player.Body.Box.Center);
                    bool seen = clear && at.X > 16f && at.X < 624f && at.Y > 16f && at.Y < 344f;
                    if (c.Current == EnemyActor.State.Attack) { cast = true; farthest = MathF.Max(farthest, Vector2.Distance(c.Body.Feet, hero)); if (!clear) blind++; }
                    else if (sent && seen) sees += dt;
                }
                if (sees <= 1.5f && !cast) continue; // stone between them all the time, or too far away
                open++; if (cast) shot++; slowest = MathF.Max(slowest, sees);
                if (!cast || sees > 2f) quiet.AppendLine($"       {(cast ? "late" : "never")}: {c.Body.Feet.X:0},{c.Body.Feet.Y:0}, hero {hero.X:0},{hero.Y:0}, in view for {sees:0.0} s");
            }
            Say(open > 0 && shot == open && slowest < 4f && blind == 0, $"impatient bone casters: {cases} places, in {open} there is a clear view of him: {shot} shoot, after {slowest:0.0} s in view at most, from {farthest:0} px at most, {blind} through stone\n{quiet}");
            log.AppendLine($"wrong: {wrong}");
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, $"duel_test_{runMap}.txt"), log.ToString());
        }
    }
}
