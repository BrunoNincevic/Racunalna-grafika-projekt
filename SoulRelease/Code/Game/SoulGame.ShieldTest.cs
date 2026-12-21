using System;
using System.Collections.Generic;
using System.Linq;
using SoulRelease.Combat;
using SoulRelease.Data;
using SoulRelease.Enemies;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public partial class SoulGame
    {
        /// <summary>
        /// --moves --shield-test: tries every way to hurt a Shieldbearer and checks which ones the shield stops, then
        /// lets it fight a hero who stands still for a while and writes down how it moves (shield_test.txt).
        /// </summary>
        private void ShieldTest()
        {
            const float dt = 1f / 60f;
            var log = new System.Text.StringBuilder();
            var data = GameData.Load<EnemyDataFile>("data/enemies.json").Enemies.First(e => e.Id == "shieldbearer");
            data.SpawnTime = 0.05f;
            data.MaxHealth = 50;
            var sprites = library.LoadSet(data.Sprites);
            float floor = player.Body.Feet.Y, mid = 320f;
            var cut = new AttackData { Id = "dash", Damage = 2, Hitbox = player.Data.Attacks["dash"].Hitbox };
            int wrong = 0;

            EnemyActor Fresh(float heroGap, int steps)
            {
                var e = new EnemyActor(data, sprites, new Vector2(mid, floor)) { Facing = -1 };
                player.Body.Feet = new Vector2(mid - heroGap, floor);
                for (int i = 0; i < steps; i++) Step(e);
                return e;
            }
            void Step(EnemyActor e) { player.Heal(99); e.Update(enemyContext, dt); }
            void Try(string what, EnemyActor e, Vector2 heroFeet, AttackData attack, bool hurts)
            {
                player.Body.Feet = heroFeet;
                int before = e.Health, facing = heroFeet.X <= e.Body.Feet.X ? 1 : -1;
                new AttackInstance(attack, player).Resolve(heroFeet, facing, new IHittable[] { e });
                bool hurt = e.Health < before;
                if (hurt != hurts) wrong++;
                log.AppendLine($"{(hurt == hurts ? "ok   " : "WRONG")} {what}: {(hurt ? "hurt" : "blocked")}");
            }
            Vector2 Beside(EnemyActor e, float dx, float dy = 0f) => e.Body.Feet + new Vector2(dx, dy);
            var a = player.Data.Attacks;

            foreach (var id in new[] { "light", "light2", "light3", "up", "air", "heavy" })
            {
                var e = Fresh(70, 40); Try($"{id} from the front, guard up", e, Beside(e, -30), a[id], false);
                e = Fresh(70, 40); Try($"{id} from behind, guard up", e, Beside(e, 30), a[id], false);
            }
            { var e = Fresh(300, 40); Try($"light while it hasn't seen him (guard {e.PlanDebug})", e, Beside(e, -30), a["light"], false); }
            { var e = Fresh(70, 40); Try("downAir beside it", e, Beside(e, -24), a["downAir"], false); }
            { var e = Fresh(70, 40); Try("pogo from above", e, Beside(e, 0, -52), a["downAir"], true); }
            { var e = Fresh(70, 40); Try("up slash from below", e, Beside(e, 0, 40), a["up"], true); }
            { var e = Fresh(70, 40); Try("up slash from a step 2 tiles lower", e, Beside(e, -26, 32), a["up"], false); }
            { var e = Fresh(70, 40); Try("dash that cuts", e, Beside(e, -8), cut, true); }

            // its own swing: open from openFrame to a while after the end
            EnemyActor Swinging(int frame)
            {
                var e = Fresh(40, 0);
                for (int i = 0; i < 900 && !(e.Current == EnemyActor.State.Attack && e.Animator.Frame >= frame); i++) { player.Body.Feet = Beside(e, -40); Step(e); }
                return e;
            }
            foreach (int frame in new[] { 3, 6, 9 })
            {
                var e = Swinging(frame); Try($"light in its swing, frame {e.Animator.Frame} of {e.Animator.Current.Frames.Length} ({e.Current})", e, Beside(e, -30), a["light"], e.Animator.Frame >= data.Shield.OpenFrame);
            }
            foreach (float after in new[] { 0.05f, data.Shield.Recover - 0.05f, data.Shield.Recover + 0.05f })
            {
                var e = Swinging(data.Shield.OpenFrame);
                while (e.Current == EnemyActor.State.Attack) Step(e);
                for (float t = 0; t < after; t += dt) Step(e);
                Try($"light {after:0.00} s after its swing", e, Beside(e, -30), a["light"], after < data.Shield.Recover);
            }
            {
                // hit in the swing: how many quick slashes get through before the shield is back?
                var e = Swinging(data.Shield.OpenFrame); int through = 0;
                for (int i = 0; i < 8; i++)
                {
                    int before = e.Health; player.Body.Feet = Beside(e, -30);
                    new AttackInstance(a["light"], player).Resolve(player.Body.Feet, 1, new IHittable[] { e });
                    if (e.Health == before) break;
                    through++;
                    for (int k = 0; k < 17; k++) Step(e);
                }
                log.AppendLine($"slashes that get through in one opening, one every 0.28 s: {through}");
            }

            // 40 seconds against a hero who stands still: distance and what it does
            {
                var e = Fresh(260, 0); player.Body.Feet = new Vector2(mid - 60f, floor);
                int swings = 0; var was = e.Current; float near = 0, open = 0, total = 0; string last = "";
                for (int i = 0; i < 2400; i++)
                {
                    player.Body.Feet = new Vector2(mid - 60f, floor); Step(e); total += dt;
                    float gap = MathF.Abs(e.Body.Feet.X - player.Body.Feet.X);
                    if (gap < 40) near += dt;
                    if (!e.Guarded) open += dt;
                    if (e.Current == EnemyActor.State.Attack && was != EnemyActor.State.Attack) swings++;
                    was = e.Current;
                    string now = $"{e.Current} {e.PlanDebug}";
                    if (now != last && total < 14f) log.AppendLine($"  {total:0.0}s gap {gap:0} {now}");
                    last = now;
                }
                log.AppendLine($"40 s against a hero who stands still: {swings} swings, {near:0.0} s closer than 40 px, guard down {open:0.0} s");
            }
            // sight: he walks away, then comes back
            {
                var e = Fresh(80, 60); bool saw = e.Aggro; player.Body.Feet = Beside(e, -240); float lost = 0;
                while (e.Aggro && lost < 9f) { player.Body.Feet = Beside(e, -240); Step(e); lost += dt; }
                float back = 0; while (!e.Aggro && back < 9f) { player.Body.Feet = Beside(e, e.Facing * 150); Step(e); back += dt; }
                log.AppendLine($"sees him at 80 px: {saw}; loses him after {lost:0.0} s; notices him again after {back:0.00} s");
            }
            log.AppendLine($"wrong: {wrong}");
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "shield_test.txt"), log.ToString());
        }
    }
}
