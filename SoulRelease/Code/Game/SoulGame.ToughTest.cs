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
        /// --moves --tough-test --map graveyard, without drawing (tough_test.txt): the Wraith's smoke, the Bone Caster's bolts, the
        /// Bone Priest walking away, the Censer Nun never alone, the Ravager pulling itself up (graveyard), and a crawler that doesn't drag the others along.
        /// </summary>
        private void ToughTest()
        {
            const float dt = 1f / 60f;
            var log = new StringBuilder(); int wrong = 0;
            StartRun();
            float floor = player.Body.Feet.Y, mid = map.PixelWidth / 2f;
            void Say(bool ok, string what) { if (!ok) wrong++; log.AppendLine($"{(ok ? "ok   " : "WRONG")} {what}"); }
            EnemyActor Put(string id, float x, float up = 0f) { SpawnEnemy(enemyFile.Enemies.First(e => e.Id == id), new Vector2(x, floor - up)); return enemies[^1]; }
            string by = ""; int hurt = 0;
            void Fresh(float heroX) { StartRun(); enemies.Clear(); projectiles.Clear(); player.Body.Feet = new Vector2(heroX, floor); by = ""; hurt = 0; GameEvents.Hit += h => { if (h.Target == player) { hurt++; by += h.AttackId + " "; } }; }
            void Step(float move = 0f, bool still = false, bool jump = false, bool hold = false)
            {
                if (player.Alive) player.Heal(99);
                GameClock.Tick(dt); float d = GameClock.Delta, x = player.Body.Feet.X;
                input.Override(move, jump, hold, false, false, false, false, false);
                player.Update(input, map, enemies.Cast<IHittable>(), d);
                if (still) player.Body.Feet = new Vector2(x, floor);
                foreach (var e in enemies) { if (e.Data.NeedsSight) e.Alert(); e.Update(enemyContext, d); }
                projectiles.Update(map, player, player.Body.Box.Center, d);
                SpawnSummoned(); EnemyActor.Separate(enemies, map, d); enemies.RemoveAll(e => e.Remove);
            }

            // ---- the Wraith: smoke behind it, that hurts where it has just been, and none once it is unseen
            {
                int swoops = 0, stays = 0, burnt = 0, most = 0; bool unseenHurt = false;
                for (int n = 0; n < 10; n++)
                {
                    Fresh(mid); var w = Put("wraith", mid + 150f, 60f); bool swooped = false; float gone = 0f; int seen = 0;
                    for (int i = 0; i < 60 * 9; i++)
                    {
                        int before = hurt; Step(0f, true); most = Math.Max(most, projectiles.Smoke.Count);
                        swooped |= w.Current == EnemyActor.State.Attack;
                        gone = w.Seen < 0.5f ? gone + dt : 0f;
                        if (gone > 0.3f) { seen = Math.Max(seen, projectiles.Smoke.Count); unseenHurt |= hurt > before; }
                    }
                    if (swooped) swoops++; if (seen > 0) stays++; if (by.Contains("wraith_smoke")) burnt++;
                }
                Say(swoops == 10 && most > 5 && stays == 0 && !unseenHurt, $"wraith: up to {most} puffs behind it, none while it is unseen; a hero who just stands there got into it in {burnt} of 10 fights");
                Fresh(mid); var o = Put("wraith", 60f, 60f);
                projectiles.Smoke.Add(player.Body.Box.Center, o.Data.Trail, o); projectiles.Smoke.Update(player, 0.2f);
                bool hits = hurt == 1; Fresh(mid); projectiles.Smoke.Add(player.Body.Box.Center, o.Data.Trail, o); projectiles.Smoke.Vanish(o); projectiles.Smoke.Update(player, 0.2f);
                Say(hits && hurt == 0, "standing in the smoke costs a heart, but not once its Wraith is gone");
            }

            float bent = 0f; var first = new Dictionary<object, float>(); // how far a bolt has turned since it left his hand
            void Turned()
            {
                foreach (var p in projectiles.Active)
                {
                    float a = MathF.Atan2(p.Velocity.Y, p.Velocity.X);
                    if (!first.TryAdd(p, a)) bent = MathF.Max(bent, MathF.Abs(MathF.IEEERemainder(a - first[p], MathF.PI * 2f)) * 57.3f);
                }
            }

            // ---- the Bone Caster's bolts at a hero who runs back and forth
            {
                int fired = 0, hit = 0;
                for (int n = 0; n < 8; n++)
                {
                    Fresh(mid - 120f); Put("bone_caster", mid + 60f); int start = projectiles.TotalFired;
                    for (int i = 0; i < 60 * 10; i++)
                    {
                        Step(i / 50 % 2 == 0 ? 1f : -1f);
                        Turned();
                    }
                    fired += projectiles.TotalFired - start; hit += by.Split(' ').Count(b => b == "bone_bolt");
                }
                Say(fired > 0 && hit > fired / 2, $"bone caster: {hit} of {fired} bolts hit a hero who runs back and forth");
            }

            // ---- ...and at one who jumps over them in time: that has to stay possible
            {
                int fired = 0, hit = 0;
                for (int n = 0; n < 8; n++)
                {
                    Fresh(mid - 120f); Put("bone_caster", mid + 60f); int start = projectiles.TotalFired; float up = 0f;
                    for (int i = 0; i < 60 * 10; i++)
                    {
                        bool close = projectiles.Active.Any(p => Vector2.Distance(p.Position, player.Body.Box.Center) < 75f);
                        bool jump = close && player.Body.Grounded && up <= 0f; if (jump) up = 0.4f; up -= dt;
                        Step(up > 0f ? 1f : player.Body.Feet.X > mid - 120f && player.Body.Grounded ? -1f : 0f, false, jump, up > 0f);
                        Turned();
                    }
                    fired += projectiles.TotalFired - start; hit += by.Split(' ').Count(b => b == "bone_bolt");
                }
                Say(hit < fired * 0.6f && bent < 60f, $"bone caster: {hit} of {fired} bolts hit a hero who jumps over them, forward; none turned more than {bent:0} degrees");
            }

            // ---- a bolt whose hero has slipped away over it flies on: no big curve back to him
            {
                Fresh(mid); bent = 0f; first.Clear();
                projectiles.Fire("bone_bolt", new Vector2(mid - 200f, floor - 24f), new Vector2(1f, 0f), null);
                for (int i = 0; i < 60 * 4; i++)
                {
                    player.Body.Feet = new Vector2(mid - 90f, floor - (i < 15 ? 0f : 90f)); player.Body.Velocity = Vector2.Zero;
                    projectiles.Update(map, player, player.Body.Box.Center, dt); Turned();
                }
                Say(bent < 35f && hurt == 0, $"bone caster: a bolt that has missed him turns {bent:0} degrees in all");
            }

            // ---- the Bone Priest: walks away once he has called
            foreach (int side in new[] { -1, 1 })
            {
                Fresh(mid - side * 60f); var p = Put("bone_priest", mid + side * 60f);
                bool called = false; float at = 0f, best = 0f;
                for (int i = 0; i < 60 * 14 && best == 0f; i++)
                {
                    Step(0f, true);
                    foreach (var e in enemies.Where(e => e != p).ToList()) e.TakeHit(new HitInfo(player, e, "test", 99, e.Body.Feet), Vector2.Zero);
                    float gap = MathF.Abs(p.Body.Feet.X - player.Body.Feet.X);
                    if (p.Current == EnemyActor.State.Attack) { called = true; at = gap; }
                    else if (called) { float left = 0f; for (int k = 0; k < 60 * 3; k++) Step(0f, true); left = MathF.Abs(p.Body.Feet.X - player.Body.Feet.X); best = left; }
                }
                Say(called && best > at + 60f, $"bone priest: calls {at:0} px from the hero, three seconds later he is {best:0} px away");
            }

            // ---- the Ravager: a ledge it can't jump onto, it hangs from and pulls itself up
            if (runMap == "graveyard")
            {
                int climbs = 0, up = 0; float least = 999f, most = 0f, top = 0f; const int tries = 12;
                for (int n = 0; n < tries; n++)
                {
                    Fresh(mid); float y = floor - 80f; player.Body.Feet = new Vector2(130f, y);
                    var r = Put("ravager", 60f + n * 24f); bool was = false, did = false;
                    for (int i = 0; i < 60 * 6 && r.Current != EnemyActor.State.Attack; i++)
                    {
                        Step(); player.Body.Feet = new Vector2(130f, y); player.Body.Velocity = Vector2.Zero;
                        if (r.Climbing && !was) { did = true; least = MathF.Min(least, r.Body.Feet.Y - y); most = MathF.Max(most, r.Body.Feet.Y - y); }
                        if (r.Current != EnemyActor.State.Spawning) top = MathF.Max(top, y - r.Body.Feet.Y);
                        was = r.Climbing;
                    }
                    if (did) climbs++; if (r.Current == EnemyActor.State.Attack) up++;
                }
                Say(up == tries && climbs >= tries * 3 / 4 && most > 30f, $"ravager: up to a hero 80 px higher in {up} of {tries} tries, {climbs} times by its hands, hanging {least:0} to {most:0} px under the ledge; {top:0} px over it at most");
            }

            // ---- the Censer Nun never comes alone, also when the hero kills everyone as soon as they appear
            {
                var file = GameData.Load<WaveFileData>("data/waves.json"); int nuns = 0, alone = 0, extra = 0, planned = 0, came = 0;
                foreach (bool slow in new[] { false, true })
                {
                    var director = new WaveDirector(file, map, id => enemyFile.Enemies.First(e => e.Id == id).Flying, runMap) { IsHealer = waves.IsHealer, CanEscort = waves.CanEscort, IsBoss = waves.IsBoss };
                    for (int wave = 1; wave <= 30; wave++, director.SkipWave())
                    {
                        planned += director.RemainingToSpawn;
                        for (int i = 0; i < 2000 && director.Current is WaveDirector.Phase.Banner or WaveDirector.Phase.Fighting && director.Wave == wave; i++)
                        {
                            var now = director.Update(0.05f, slow && i % 40 != 0 ? 99 : 0, player.Body.Feet); came += now.Count;
                            for (int k = 0; k < now.Count; k++)
                                if (waves.IsHealer(now[k].EnemyId))
                                {
                                    nuns++;
                                    if (k + 1 >= now.Count || !waves.CanEscort(now[k + 1].EnemyId) || Vector2.Distance(now[k + 1].Feet, now[k].Feet) > 45f) alone++;
                                }
                        }
                    }
                }
                extra = came - planned;
                Say(nuns > 0 && alone == 0 && extra >= 0 && extra <= nuns, $"censer nun: {nuns} came, {alone} of them alone, {extra} times an extra one had to be sent along");
            }

            // ---- he is dead, a crawler crawls through those who stand there: it doesn't take them along
            {
                Fresh(mid); var stand = new[] { -44f, -22f, 0f, 22f, 44f }.Select((o, i) => Put(i == 2 ? "shieldbearer" : "ghoul", mid + o)).ToList();
                var crawler = Put("grave_crawler", mid + 110f); crawler.Facing = -1;
                player.TakeHit(new HitInfo(this, player, "test", 99, player.Body.Feet), Vector2.Zero);
                for (int i = 0; i < 60 * 3; i++) { Step(); }
                for (int i = 0; i < stand.Count; i++) stand[i].Body.Feet = new Vector2(mid + (i - 2) * 22f, floor);
                crawler.Body.Feet = new Vector2(mid + 110f, floor);
                float moved = 0f, crossed = 0f; var from = stand.Select(e => e.Body.Feet.X).ToList();
                for (int i = 0; i < 60 * 12; i++) { Step(); crossed = MathF.Max(crossed, MathF.Abs(crawler.Body.Feet.X - (mid + 110f))); for (int k = 0; k < stand.Count; k++) moved = MathF.Max(moved, MathF.Abs(stand[k].Body.Feet.X - from[k])); }
                Say(moved < 6f && crossed > 100f, $"he is dead: the crawler crawls {crossed:0} px through the others, who move at most {moved:0.0} px");
            }
            log.AppendLine($"wrong: {wrong}");
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "tough_test.txt"), log.ToString());
        }
    }
}
