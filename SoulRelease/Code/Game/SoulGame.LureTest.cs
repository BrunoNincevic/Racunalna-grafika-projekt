using System;
using System.IO;
using System.Linq;
using System.Text;
using SoulRelease.Enemies;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public sealed partial class SoulGame
    {
        /// <summary>
        /// --moves --lure-test --map graveyard: who follows the released soul, and for how long, without drawing (lure_test.txt).
        /// Only those who see the hero or always know where he is; bosses 1.5 s, and 1 s more for each Binding Light.
        /// </summary>
        private void LureTest()
        {
            const float dt = 1f / 60f;
            var log = new StringBuilder();
            int wrong = 0;
            float floor = player.Body.Feet.Y;
            var hunters = new[] { "wraith", "husk_brute", "husk_elder", "husk_elder_chained" };

            float Lured(string id, bool knows, int stacks, out bool sawHim)
            {
                StartRun();
                enemies.Clear();
                for (int n = 0; n < stacks; n++) upgrades.Apply(upgrades.Find("binding_light"), player);
                player.Body.Feet = new Vector2(30f, floor);
                SpawnEnemy(enemyFile.Enemies.First(e => e.Id == id), new Vector2(map.PixelWidth - 40f, floor));
                var it = enemies[0];
                for (int i = 0; i < 60 * 4 && it.Current == EnemyActor.State.Spawning; i++) it.Update(enemyContext, dt);
                it.Body.Feet = new Vector2(map.PixelWidth - 40f, it.Body.Feet.Y); it.Facing = 1;
                if (knows) it.Alert();
                player.Soul.Release(player.Body.Feet + new Vector2(20f, -60f), 1); GameEvents.RaiseSoulReleased();
                float time = 0f; sawHim = false;
                for (int i = 0; i < 60 * 6; i++)
                {
                    if (knows && it.Alive) it.Alert();
                    player.Soul.Update(player.Body.Feet, dt);
                    it.Update(enemyContext, dt);
                    sawHim |= !knows && it.Aggro;
                    if (it.Lured) time += dt;
                }
                return time;
            }
            void Check(bool ok, string what) { if (!ok) wrong++; log.AppendLine($"{(ok ? "ok   " : "WRONG")} {what}"); }

            foreach (var d in enemyFile.Enemies.Where(e => e.Seraph == null && e.Brain != "dummy"))
            {
                float unseen = Lured(d.Id, false, 0, out bool saw), seen = Lured(d.Id, true, 0, out _);
                bool always = hunters.Contains(d.Id), never = d.Brain == "wallcrawler";
                float full = d.LureTime ?? (d.Boss ? 1.5f : 4f);
                Check(MathF.Abs(seen - (never ? 0f : full)) < 0.1f, $"{d.Id}: after him, follows the soul {seen:0.0} s");
                if (always) Check(unseen > full - 0.1f, $"{d.Id}: always knows where he is, follows it {unseen:0.0} s");
                else Check(saw || unseen == 0f, $"{d.Id}: hasn't seen him, follows it {unseen:0.0} s{(saw ? " (saw him meanwhile)" : "")}");
                if (d.Boss) foreach (int n in new[] { 1, 2 }) { float t = Lured(d.Id, true, n, out _); Check(MathF.Abs(t - 1.5f - n) < 0.1f, $"{d.Id}: with Binding Light x{n} {t:0.0} s"); }
            }
            log.AppendLine(wrong == 0 ? "ALL OK" : $"{wrong} WRONG");
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "lure_test.txt"), log.ToString());
        }
    }
}
