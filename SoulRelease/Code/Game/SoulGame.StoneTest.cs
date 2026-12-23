using System;
using System.IO;
using System.Linq;
using System.Text;
using SoulRelease.Data;
using SoulRelease.Enemies;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    /// <summary>
    /// `--moves --stone-test --map crypt`: the hero's sword must not reach through stone (but does through wooden
    /// ledges), the Bone Caster only fires at a hero he can see, while his bolts and the Wraith go through stone.
    /// Writes stone_test.txt and quits.
    /// </summary>
    public sealed partial class SoulGame
    {
        private sealed class StoneTest
        {
            /// <param name="Bolt">The test fires one bone bolt itself, from beside the (still) enemy towards the hero.</param>
            private sealed record Case(string Name, Vector2 Hero, string Enemy, Vector2 At, bool Dummy, char Button, bool Expect, bool Bolt = false);

            // The crypt's left pillar is x 160-192, its left shelf y 96-112 (x 16-112), a wooden ledge at y 272 (x 48-112)
            private static readonly Case[] Cases =
            {
                new("sword in the open", new(300, 336), "ghoul", new(326, 336), true, 'j', true),
                new("sword through a pillar", new(150, 336), "ghoul", new(203, 336), true, 'j', false),
                new("heavy through a pillar", new(158, 336), "ghoul", new(203, 336), true, 'i', false),
                new("up slash through a stone shelf", new(70, 158), "ghoul", new(70, 96), true, 'w', false),
                new("up slash through a wooden ledge", new(80, 330), "ghoul", new(80, 272), true, 'w', true),
                new("up slash at a pillar's edge", new(149, 336), "ghoul", new(166, 272), true, 'w', true),
                new("Bone Caster doesn't fire behind a pillar", new(125, 336), "bone_caster", new(300, 336), false, ' ', false),
                new("bone bolt through a pillar", new(125, 336), "bone_caster", new(300, 336), true, ' ', true, Bolt: true),
                new("Wraith through a pillar", new(125, 336), "wraith", new(260, 300), false, ' ', true),
                new("Wraith from above a stone shelf", new(70, 160), "wraith", new(80, 60), false, ' ', true),
            };

            private readonly SoulGame game;
            private readonly StringBuilder log = new();
            private int index = -1, hits, fired, inStone, outside, failed;
            private float t;
            private bool press, done;

            public StoneTest(SoulGame game)
            {
                this.game = game;
                GameEvents.Hit += h => { if (h.Target is EnemyActor || h.Attacker is EnemyActor) hits++; };
            }

            public void Apply(GameInput input, float dt)
            {
                if (done) return;
                t += dt;
                if (index < 0 || t > (Cases[index].Dummy ? 3f : 9f) || hits > 0 && t > 1f && Cases[index].Expect && !Cases[index].Dummy) { Finish(); if (!Next()) return; }
                var c = Cases[index];
                press = !press;
                game.player.Heal(99);
                if (c.Bolt && t >= 0.3f && t - dt < 0.3f)
                {
                    var from = c.At + new Vector2(-18f, -30f); // where his muzzle would be, facing left
                    game.projectiles.Fire("bone_bolt", from, game.player.Body.Box.Center - from, game.enemies.FirstOrDefault());
                }
                else if (!c.Bolt && game.projectiles.Active.Count > 0) fired++;
                game.player.Body.Feet = c.Hero; game.player.Body.Velocity = Vector2.Zero;
                foreach (var e in game.enemies)
                {
                    if (c.Dummy) { e.Body.Feet = c.At; e.Body.Velocity = Vector2.Zero; }
                    if (Physics.InStone(e.Body, game.map)) inStone++;
                    var b = e.Body.Box;
                    if (b.Left < 15f || b.Right > 625f || b.Bottom > 337f) outside++;
                }
                input.Override(t < 0.2f ? 1f : 0f /* face right */, false, false, false, press && (c.Button is 'j' or 'w'), press && c.Button == 'i', false, false, c.Button == 'w');
            }

            private void Finish()
            {
                if (index < 0) return;
                var c = Cases[index];
                bool ok = hits > 0 == c.Expect && outside == 0 && (c.Expect || fired == 0);
                if (!ok) failed++;
                log.AppendLine($"{(ok ? "ok  " : "FAIL")} {c.Name}: {hits} hits ({(c.Expect ? "should hit" : "should not")}){(fired > 0 ? $", {fired} frames with a bolt flying" : "")}{(c.Dummy ? "" : $", {inStone} frames in stone, {outside} outside the walls")}");
            }

            private bool Next()
            {
                index++; t = 0f; hits = fired = inStone = outside = 0;
                game.enemies.Clear(); game.projectiles.Clear();
                if (index == Cases.Length)
                {
                    log.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
                    File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "stone_test.txt"), log.ToString());
                    game.Exit();
                    done = true;
                    return false;
                }
                var c = Cases[index];
                var data = GameData.Load<EnemyDataFile>("data/enemies.json").Enemies.First(e => e.Id == c.Enemy);
                data.SpawnTime = 0.05f; data.MaxHealth = 9999; data.ContactDamage = 0; data.HoverHeight = 0f;
                if (c.Dummy) data.Brain = "dummy";
                game.SpawnEnemy(data, c.At);
                return true;
            }
        }
    }
}
