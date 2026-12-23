using System;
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
        /// --moves --foes-test --map graveyard: checks the rules of the Spitting Skull, Ravager, Censer Nun and Bone Priest
        /// without drawing (foes_test.txt).
        /// </summary>
        private void FoesTest()
        {
            const float dt = 1f / 60f;
            var log = new StringBuilder();
            int wrong = 0;
            float floor = player.Body.Feet.Y, mid = map.PixelWidth / 2f;
            void Check(bool ok, string what) { if (!ok) wrong++; log.AppendLine($"{(ok ? "ok   " : "WRONG")} {what}"); }
            EnemyActor Put(string id, float x, float y = -1f) { SpawnEnemy(enemyFile.Enemies.First(e => e.Id == id), new Vector2(x, y < 0f ? floor : y)); return enemies[^1]; }
            void Fresh(float heroX) { enemies.Clear(); projectiles.Clear(); enemyContext.Summoned.Clear(); player.Body.Feet = new Vector2(heroX, floor); }
            void Step(bool heroStays = true)
            {
                var at = player.Body.Feet;
                player.Heal(99);
                if (heroStays) { input.Override(0f, false, false, false, false, false, false, false); player.Update(input, map, enemies, dt); player.Body.Feet = at; player.Body.Velocity = Vector2.Zero; }
                foreach (var e in enemies) e.Update(enemyContext, dt);
                SpawnSummoned();
                EnemyActor.HealNearby(enemies, dt);
                projectiles.Update(map, player, player.Body.Box.Center, dt);
                EnemyActor.Separate(enemies, map, dt);
                enemies.RemoveAll(e => e.Remove);
            }
            void Run(float seconds, Action each = null) { for (float t = 0f; t < seconds; t += dt) { Step(); each?.Invoke(); } }
            void Hit(EnemyActor e, string attack = "light") => new AttackInstance(player.Data.Attacks[attack], player).Resolve(e.Body.Feet + new Vector2(-24f, 0f), 1, new IHittable[] { e });
            int hurt = 0; string by = "";
            GameEvents.Hit += h => { if (h.Target == player) { hurt++; by = h.AttackId; } };

            // ---- the skull
            Fresh(mid - 60f); var skull = Put("spitting_skull", mid + 60f, floor - 60f);
            int shots = projectiles.TotalFired; hurt = 0; bool stone = false;
            Run(14f, () => stone |= Physics.InStone(skull.Body, map));
            Check(projectiles.TotalFired - shots is >= 4 and <= 9, $"skull near him: {projectiles.TotalFired - shots} shots in 14 s, {hurt} hit a hero who stands still");
            Check(!stone, "skull never inside stone");
            Fresh(40f); skull = Put("spitting_skull", map.PixelWidth - 60f, floor - 60f); shots = projectiles.TotalFired; Run(6f);
            Check(!skull.Aggro && projectiles.TotalFired == shots, "skull at the other end of the map does nothing");
            Fresh(mid); skull = Put("spitting_skull", mid + 40f, floor - 120f); Run(1f); Hit(skull, "heavy"); int waits = 0;
            Run(1.6f, () => { if (!skull.Alive && skull.Animator.Frame >= skull.Data.DeathLandFrame && !skull.Body.Grounded) waits++; });
            Check(!skull.Alive && skull.Body.Grounded && waits == 0, "a dead skull falls to the floor before it is a heap");

            // ---- the nun
            Fresh(40f); var nun = Put("censer_nun", mid + 120f); var brute = Put("husk_brute", mid + 160f); var far = Put("husk_brute", 60f);
            Run(1.2f); brute.Health = 3; far.Health = 3; float before = brute.HealthNow; Run(1f);
            Check(brute.HealthNow > before + 0.6f, $"near the nun: {before:0.0} to {brute.HealthNow:0.0} health in 1 s");
            Check(far.HealthNow == 3f, "out of her reach nothing heals");
            Check(!nun.Healing, "she doesn't heal herself");
            while (brute.Alive && enemies.Count < 9) { Hit(brute); for (int i = 0; i < 18; i++) Step(); if (brute.HealthNow > 8.9f) break; }
            Check(!brute.Alive, "hits every 0.3 s still kill a brute she heals");
            Fresh(40f); nun = Put("censer_nun", mid + 120f); brute = Put("husk_brute", mid + 160f); Run(1.2f); brute.Health = 3; for (int i = 0; i < 4; i++) Hit(nun, "heavy");
            Step(); before = brute.HealthNow; Run(2f); Check(!nun.Alive && brute.HealthNow == before, "with her dead it stops");

            // ---- the priest
            Fresh(mid - 120f); var priest = Put("bone_priest", mid + 60f);
            int most = 0, all = 0; bool near = false; float first = -1f, time = 0f;
            foreach (var e in enemyFile.Enemies.Where(e => e.Id is "ghoul" or "grave_crawler")) e.ContactDamage = 0;
            Run(60f, () =>
            {
                time += dt;
                int his = enemies.Count(e => e.Master == priest && e.Alive);
                if (his > 0 && first < 0f) first = time;
                most = Math.Max(most, his);
                foreach (var e in enemies.Where(e => e.Rising)) if (MathF.Abs(e.Body.Feet.X - player.Body.Feet.X) < 50f) near = true;
                if (his > 0 && time % 10f < dt) foreach (var e in enemies.Where(e => e.Master == priest && e.CanBeHit)) { all++; e.TakeHit(new HitInfo(player, e, "test", 99, e.Body.Feet), Vector2.Zero); }
            });
            all += enemies.Count(e => e.Master == priest && e.Alive);
            Check(first > 0f && first < 5f, $"the priest's first dead come after {first:0.0} s");
            Check(most <= priest.Data.Summon.MaxAlive && all <= priest.Data.Summon.Total && all >= 9, $"never more than {most} of his at once, {all} in a minute");
            Check(!near, "no grave opens under the hero");
            Fresh(mid - 120f); priest = Put("bone_priest", mid + 60f);
            for (int i = 0; i < 600 && priest.Current != EnemyActor.State.Attack; i++) Step();
            Run(0.3f); Hit(priest); Run(1.5f);
            Check(enemies.Count == 1, "a hit before his arms go up stops the calling");
            Fresh(mid - 120f); priest = Put("bone_priest", mid + 60f);
            for (int i = 0; i < 900 && enemies.Count == 1; i++) Step();
            var risen = enemies[^1]; bool safe = !risen.CanBeHit; float rises = 0f; while (risen.Rising && rises < 5f) { Step(); rises += dt; }
            Check(safe && rises is > 1.4f and < 2.2f && risen.Aggro, $"{risen.Data.Name} climbs out in {rises:0.0} s, safe until then, and knows where he is");

            // ---- the ravager
            Fresh(mid - 90f); var ravager = Put("ravager", mid + 60f); hurt = 0; int swings = 0; var was = ravager.Current; var kinds = new System.Collections.Generic.SortedDictionary<string, int>();
            Run(20f, () => { if (ravager.Current == EnemyActor.State.Attack && was != ravager.Current) swings++; was = ravager.Current; if (ravager.Attack != null && ravager.Animator.Time <= dt) kinds[ravager.Attack.Data.Id] = (kinds.TryGetValue(ravager.Attack.Data.Id, out int had) ? had : 0) + 1; });
            Check(swings is >= 6 and <= 16, $"20 s against a hero who stands still: {swings} attacks ({string.Join(", ", kinds.Select(k => $"{k.Key} {k.Value}"))}), {hurt} hits");
            // a hero who mashes the button on the spot
            Fresh(mid - 90f); ravager = Put("ravager", mid + 60f); ravager.Health = 6; float lived = 0f; hurt = 0;
            for (int i = 0; i < 60 * 25 && ravager.Alive; i++)
            {
                player.Heal(99);
                int to = MathF.Sign(ravager.Body.Feet.X - player.Body.Feet.X);
                input.Override(player.Facing != to ? to * 0.3f : 0f, false, false, false, i % 6 == 0, false, false, false);
                player.Update(input, map, enemies, dt); Step(false); lived += dt;
            }
            log.AppendLine($"     mashing on the spot: it lived {lived:0} s and hit him {hurt} times (last with {by}), health left {ravager.Health}");
            Fresh(40f); ravager = Put("ravager", map.PixelWidth - 60f); Run(3f); Check(!ravager.Aggro, "the ravager at the other end of the map hasn't noticed him");

            log.AppendLine($"wrong: {wrong}");
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "foes_test.txt"), log.ToString());
        }

        private bool foesPlaced;

        /// <summary>--foes ravager,censer_nun: puts these beside the hero instead of the waves (to look at them, with --autoplay --god or by hand).</summary>
        private bool PlaceFoes()
        {
            int i = Array.IndexOf(args, "--foes");
            if (i < 0 || i + 1 >= args.Length) return false;
            if (foesPlaced) return true;
            foesPlaced = true;
            float x = 150f;
            foreach (var id in args[i + 1].Split(','))
                if (enemyFile.Enemies.FirstOrDefault(e => e.Id == id) is { } data) { SpawnEnemy(data, player.Body.Feet + new Vector2(x, data.Flying ? -70f : 0f)); x = x > 0f ? -x + 40f : -x + 60f; }
            return true;
        }
    }
}
