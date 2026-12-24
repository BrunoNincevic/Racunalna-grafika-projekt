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
        /// --moves --lure-test --map graveyard: who goes after the released soul and strikes at it, and for how long, without
        /// drawing (lure_test.txt). Only those near it who see it; bosses 1.5 s, and 1 s more for each Binding Light.
        /// </summary>
        private void LureTest()
        {
            const float dt = 1f / 60f;
            var log = new StringBuilder();
            int wrong = 0;
            float floor = player.Body.Feet.Y;

            // the soul is let go at x = 300, the enemy stands "off" pixels from it
            (float Time, int Blows, int Dashes, float Near, int Hurt, bool AtOnce, bool Struck) Try(string id, float off, bool knows, int stacks = 0, bool walled = false)
            {
                StartRun();
                enemies.Clear();
                for (int n = 0; n < stacks; n++) upgrades.Apply(upgrades.Find("binding_light"), player);
                player.Body.Feet = new Vector2(off > 0f ? 250f : 350f, floor);
                SpawnEnemy(enemyFile.Enemies.First(e => e.Id == id), new Vector2(300f + off, floor));
                var it = enemies[0];
                for (int i = 0; i < 60 * 4 && it.Current == EnemyActor.State.Spawning; i++) it.Update(enemyContext, dt);
                it.Body.Feet = new Vector2(300f + off, it.Body.Feet.Y); it.Body.Velocity = Vector2.Zero;
                it.Facing = -MathF.Sign(off);
                if (knows) it.Alert();
                int wall = TileMap.ToTile(300f + off / 2f), top = TileMap.ToTile(floor - 1f);
                var kept = new TileKind[top + 1];
                if (walled) for (int r = 0; r < kept.Length; r++) { kept[r] = map.Get(wall, top - r); map.Set(wall, top - r, TileKind.Solid); }
                player.Soul.Release(new Vector2(300f - 47f * (off > 0f ? 1 : -1), floor - 64f), off > 0f ? 1 : -1); GameEvents.RaiseSoulReleased();
                float time = 0f, near = 999f; int blows = 0, dashes = 0, hurt = player.Health; bool was = false, dashed = false, atOnce = false, reached = false;
                for (int i = 0; i < 60 * 5 && player.Soul.IsLuring; i++)
                {
                    player.Soul.Update(player.Body.Feet, dt);
                    it.Update(enemyContext, dt);
                    if (i < 6) atOnce |= it.Lured;
                    bool strikes = it.Current == EnemyActor.State.Attack;
                    if (it.Lured)
                    {
                        time += dt;
                        near = MathF.Min(near, MathF.Abs(it.Body.Feet.X - player.Soul.Position.X));
                        if (strikes && !was) blows++;
                        if (it.Dashing && !dashed) dashes++;
                    }
                    if (strikes && it.Attack is { } blow && blow.IsActiveOnFrame(it.Animator.Frame) && blow.Data.Hitbox != null)
                    {
                        var at = player.Soul.Position;
                        reached |= blow.HitboxAt(it.Body.Feet, it.Facing).Intersects(new Aabb(at.X - 8f, at.Y - 8f, 16f, 16f));
                    }
                    was = strikes; dashed = it.Dashing;
                }
                if (walled) for (int r = 0; r < kept.Length; r++) map.Set(wall, top - r, kept[r]);
                projectiles.Clear();
                return (time, blows, dashes, near, hurt - player.Health, atOnce, reached);
            }
            void Check(bool ok, string what) { if (!ok) wrong++; log.AppendLine($"{(ok ? "ok   " : "WRONG")} {what}"); }

            foreach (var d in enemyFile.Enemies.Where(e => e.Seraph == null && e.Brain != "dummy"))
            {
                bool never = d.Brain == "wallcrawler", unarmed = d.Brain is "healer" or "summoner";
                float full = never ? 0f : d.LureTime ?? (d.Boss ? 1.5f : 4f);
                foreach (float off in new[] { -140f, -50f, 50f, 140f })
                {
                    const int tries = 5; int struck = 0, through = 0, blows = 0, dashes = 0; bool all = true, safe = true; float near = 0f;
                    for (int n = 0; n < tries; n++)
                    {
                        var t = Try(d.Id, off, true);
                        all &= MathF.Abs(t.Time - full) < (off is < -100f or > 100f ? 0.6f : 0.1f); safe &= t.Hurt == 0;
                        blows += t.Blows; dashes += t.Dashes; near += t.Near / tries; if (t.Blows > 0) struck++; if (t.Struck) through++;
                    }
                    bool strikes = never || unarmed ? blows == 0 : struck == tries;
                    Check(all && safe && strikes && (d.Id is not ("ghoul" or "wraith") || through == tries) && (d.Ravager == null || MathF.Abs(off) < 95f || dashes == tries),
                        $"{d.Id} {off:0} px from the soul: after it {(all ? full : -1f):0.0} s, {blows / (float)tries:0.0} blows{(through > 0 ? $" (through it in {through} of {tries})" : "")}{(d.Ravager != null ? $", {dashes / (float)tries:0.0} dashes" : "")}, as near as {near:0} px{(safe ? "" : ", HURT HIM")}");
                }
                if (never) continue;
                Check(Try(d.Id, 60f, false).Time > full - 0.1f, $"{d.Id}: hasn't noticed him, but sees the soul in front of it");
                if (!d.Boss) Check(!Try(d.Id, 315f, true).AtOnce, $"{d.Id}: too far away, takes no notice");
                Check(!Try(d.Id, 140f, true, walled: true).AtOnce, $"{d.Id}: a wall in between, takes no notice");
                if (d.Boss) foreach (int n in new[] { 1, 2 }) { float t = Try(d.Id, 140f, true, stacks: n).Time; Check(MathF.Abs(t - 1.5f - n) < 0.1f, $"{d.Id}: with Binding Light x{n} {t:0.0} s"); }
            }
            log.AppendLine(wrong == 0 ? "ALL OK" : $"{wrong} WRONG");
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "lure_test.txt"), log.ToString());
        }
    }
}
