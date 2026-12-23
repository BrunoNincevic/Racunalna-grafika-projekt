using System;
using System.Linq;
using SoulRelease.Combat;
using SoulRelease.Enemies;
using SoulRelease.Physics2D;
using SoulRelease.Player;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public partial class SoulGame
    {
        /// <summary>
        /// --moves --hall-test --map castle: Gormaul's entrance and what the bosses leave of the great hall, without drawing.
        /// He waits until the hero is inside, nobody is hurt or walled in while he breaks the door, he gets everywhere the
        /// hero can stand, one door stays open after him and none after the Hollow Seraph, and a run that starts later finds
        /// exactly the hall a run from the start would. Writes hall_test.txt.
        /// </summary>
        private void HallTest()
        {
            const float dt = 1f / 60f;
            var log = new System.Text.StringBuilder();
            int wrong = 0; float zoom = 1f;
            void Say(bool ok, string text) { if (!ok) wrong++; log.AppendLine($"{(ok ? "ok   " : "WRONG")} {text}"); }
            void Step(float move = 0f, bool jump = false, bool light = false)
            {
                input.Override(move, jump, true, false, light, false, false, false);
                GameClock.Tick(dt);
                float d = GameClock.Delta;
                player.Update(input, map, enemies.Cast<IHittable>(), d);
                camera.Update(player, d);
                foreach (var e in enemies) e.Update(enemyContext, d);
                gormaul?.Update(d); seraph?.Update(d); hall.Update(d); bossHud.Update(enemies, d);
                zoom = MathF.Max(zoom, gormaul?.Zoom ?? 1f);
                EnemyActor.Separate(enemies, map, d);
                enemies.RemoveAll(e => e.Remove);
                ContactDamage();
            }
            string Hall() => string.Concat(Enumerable.Range(18, 24).SelectMany(y => Enumerable.Range(78, 44).Select(x => map.Get(x, y) == TileKind.Empty ? '.' : '#')));
            bool Door(int side) => map.Get(side == 0 ? 81 : 118, 33) == TileKind.Empty && map.Get(side == 0 ? 81 : 118, 35) == TileKind.Empty;
            EnemyActor Fresh(int wave, string boss, float tileX, float row)
            {
                startWave = wave; StartRun(); enemies.Clear(); zoom = 1f;
                player.Body.Feet = new Vector2(tileX * 16f, row * 16f);
                if (boss == null) return null;
                SpawnEnemy(enemyFile.Enemies.First(e => e.Id == boss), new Vector2(1600f, 640f));
                return enemies[^1];
            }
            void Kill(EnemyActor e) => e.TakeHit(new HitInfo(player, e, "test", 999, e.Body.Feet), Vector2.Zero);
            bool Walled() => map.Get((int)(player.Body.Feet.X / 16f), (int)((player.Body.Feet.Y - 20f) / 16f)) == TileKind.Solid;

            // ---- his entrance, with the hero in different places
            var him = Fresh(5, "husk_elder", 76, 36);
            for (int i = 0; i < 150; i++) Step();
            Say(gormaul.Current == GormaulFight.Stage.Waiting && Door(0) && Door(1) && !him.CanBeHit && !bossHud.Any, "he waits while the hero is outside, no name or bar yet");
            string after = null;
            foreach (var (x, row, where) in new[] { (100f, 40f, "in the middle"), (85.2f, 36f, "right behind the left door"), (115f, 36f, "at the right door"), (93.5f, 34f, "on a low ledge") })
            {
                him = Fresh(5, "husk_elder", x, row);
                SpawnEnemy(enemyFile.Enemies.First(e => e.Id == "ghoul"), new Vector2(118.5f * 16f, 576f)); // under the right gate
                var ghoul = enemies[^1];
                Step(); Step(); int hearts = player.Health; bool shut = false, silent = false;
                for (int i = 0; i < 60 * 7 && gormaul.Current != GormaulFight.Stage.Fighting; i++)
                {
                    player.Heal(99);
                    Step();
                    if (i == 30) { shut = !Door(0) && !Door(1); silent = gormaul.Music == ""; var g = ghoul.Body.Feet.X; shut &= g < 117 * 16f || g > 120 * 16f; }
                    if (i == 60) enemies.Remove(ghoul);
                }
                Say(gormaul.Current == GormaulFight.Stage.Fighting && shut && silent, $"hero {where}: both doors shut, nobody left in the wall, then he comes");
                Say(him.CanBeHit && him.Body.Feet.X > hall.Left && hall.Ruined(0) && !Door(0) && !Door(1) && bossHud.Any && zoom > 1.7f && gormaul.Zoom == 1f, $"hero {where}: he stands inside, the left door is ruined, the picture went in ({zoom:0.0}x) and out");
                Say(player.Alive && !Walled(), $"hero {where}: not hurt, not in the wall");
            }

            // ---- he gets to the hero wherever the hero can stand
            foreach (var (x, row, where) in new[] { (100f, 40f, "the sunken floor"), (85f, 36f, "the left side"), (115f, 36f, "the right side"), (93.5f, 34f, "the left ledge"), (106.5f, 34f, "the right ledge") })
            {
                float worst = 0f; bool all = true;
                for (int go = 0; go < 4; go++)
                {
                    him = Fresh(5, "husk_elder", 100f, 40f);
                    for (int i = 0; i < 60 * 7 && gormaul.Current != GormaulFight.Stage.Fighting; i++) Step();
                    player.Body.Feet = new Vector2(x * 16f, row * 16f);
                    int i2 = 0; bool struck = false;
                    void Note(HitInfo h) => struck |= h.Target == player && h.Attacker == him;
                    GameEvents.Hit += Note;
                    for (; i2 < 60 * 25 && !struck; i2++) { if (i2 % 60 == 0 && go == 0 && args.Contains("--trace")) log.AppendLine($"   {i2 / 60}: him {him.Body.Feet.X / 16f:0.0},{him.Body.Feet.Y / 16f:0.0} v {him.Body.Velocity.X:0},{him.Body.Velocity.Y:0} {him.Current} act {him.Animator.Current?.Name}{him.Animator.Frame} box {him.Data.Attack.Hitbox.Y},{him.Data.Attack.Hitbox.H} above {him.Data.AttackAbove}"); player.Heal(99); Step(); if (!struck) { player.Body.Feet = new Vector2(x * 16f, row * 16f); player.Body.Velocity = Vector2.Zero; } }
                    all &= struck; worst = MathF.Max(worst, i2 / 60f);
                }
                Say(all, $"his blow lands on a hero who stays on {where} (after {worst:0} s at most)");
            }

            // ---- after him
            Kill(him);
            for (int i = 0; i < 60 * 5; i++) Step();
            Say(!Door(0) && Door(1) && gormaul.Current == GormaulFight.Stage.Over, "after him: the left door stays blocked, the right one is open");
            after = Hall();
            Fresh(6, null, 100, 40);
            Say(Hall() == after && !player.DoubleJump, "a run from wave 6 finds the same hall, no double jump");
            him = Fresh(15, "husk_elder", 100, 36);
            Say(gormaul == null && !him.Staged, "later he rises from the ground: his door is gone");

            // ---- after her
            Fresh(10, "hollow_seraph", 92, 36); player.Body.Feet = new Vector2(100 * 16f - 70f, 640f);
            Say(!Door(0) && Door(1), "she finds the left door blocked, the right one open");
            for (int i = 0; i < 60 * 9 && seraph.Current != SeraphFight.Stage.Fighting; i++) { player.Heal(99); Step(); }
            Say(!Door(0) && !Door(1) && map.Get(104, 27) == TileKind.Solid && map.Get(93, 34) == TileKind.Empty && map.Get(106, 34) == TileKind.Empty, "her scream: both doors blocked, low ledges gone, high ledge still there");
            Say(!hall.WallsLoose, "during the fight the walls hold: he can kick off them");
            Say(!player.DoubleJump, "no double jump while she lives");
            Kill(seraph.Boss);
            for (int i = 0; i < 60 * 6; i++) Step();
            Say(player.DoubleJump && map.Get(100, 20) == TileKind.Empty && !Door(0) && !Door(1), "she is dead: double jump, the roof is open, both doors blocked");
            after = Hall();
            // clinging to a wall: both sides, high up
            foreach (int side in new[] { -1, 1 })
            {
                bool slid = false;
                player.Body.Feet = new Vector2(side < 0 ? hall.Left + 8f : hall.Right - 8f, hall.Floor - 150f); player.Body.Velocity = Vector2.Zero;
                for (int i = 0; i < 90; i++) { Step(side); slid |= player.Current == PlayerController.State.WallSlide; }
                Say(!slid, $"he can't cling to the {(side < 0 ? "left" : "right")} wall any more");
            }
            Fresh(11, null, 100, 36);
            Say(Hall() == after && player.DoubleJump && hall.WallsLoose, "a run from wave 11 finds the same hall, with the double jump");
            for (int i = 0; i < 30; i++) Step();
            Say(player.Body.Grounded && player.Body.Feet.Y == hall.Floor && !Walled(), "and he stands on its floor");
            foreach (int side in new[] { -1, 1 })
            {
                startWave = 1; StartRun(); enemies.Clear(); bool slid = false;
                player.Body.Feet = new Vector2(side < 0 ? hall.Left + 8f : hall.Right - 8f, hall.Floor - 150f);
                for (int i = 0; i < 90; i++) { Step(side); slid |= player.Current == PlayerController.State.WallSlide; }
                Say(slid, $"before her he can cling to the {(side < 0 ? "left" : "right")} wall");
            }
            log.AppendLine(wrong == 0 ? "ALL OK" : $"{wrong} WRONG");
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "hall_test.txt"), log.ToString());
        }
    }
}
