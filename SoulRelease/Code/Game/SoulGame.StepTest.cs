using System;
using System.IO;
using System.Linq;
using System.Text;
using SoulRelease.Combat;
using SoulRelease.Enemies;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public sealed partial class SoulGame
    {
        /// <summary>
        /// --moves --step-test --map graveyard: finds every step of stone of the map and sends the Ravager up and down it: low ones ("stepUp")
        /// he walks, never leaving the floor, higher ones he can't get up. Writes step_test_[map].txt.
        /// </summary>
        private void StepTest()
        {
            const float dt = 1f / 60f, T = TileMap.TileSize;
            var log = new StringBuilder(); int wrong = 0, low = 0, high = 0;
            StartRun();
            var data = enemyFile.Enemies.First(e => e.Id == "ravager");
            data.AttackRange = 4f; data.Ravager.Engage = 0f; data.Ravager.Dash = null; data.SpawnTime = 0.02f; // only walks up to him
            bool Solid(int x, int y) => map.Get(x, y) == TileKind.Solid;
            bool Room(int x, int floor) { for (int r = 1; r <= 3; r++) if (Solid(x, floor - r)) return false; return map.Get(x, floor - 1) != TileKind.Acid; }
            for (int y = 4; y < map.Height; y++)
            for (int x = 1; x < map.Width - 1; x++)
            foreach (int dir in new[] { -1, 1 })
            for (int h = 1; h <= 3; h++)
            {
                // floor at (x, y), and beside it stone that is h tiles higher
                if (!Solid(x, y) || !Room(x, y) || !Solid(x + dir, y - h) || !Room(x + dir, y - h) || x + dir < 1 || x + dir >= map.Width - 1) continue;
                bool wall = true; for (int k = 0; k < h; k++) wall &= Solid(x + dir, y - k); if (!wall) continue;
                float edge = (dir > 0 ? x + 1 : x) * T;
                // where he has room: a narrow step may only hold him by its edge
                var body = new Body2D(data.Body.W, data.Body.H);
                Vector2 Spot(float first, float last, float floorY)
                {
                    for (float d = first; MathF.Abs(d - last) > 0.5f; d += MathF.Sign(last - first))
                    {
                        body.Feet = new Vector2(edge + dir * d, floorY);
                        if (!Physics.InStone(body, map) && Physics.InStone(body, map, new Vector2(0f, 1f))) return body.Feet;
                    }
                    return new Vector2(edge + dir * first, floorY);
                }
                Vector2 below = Spot(-28f, -12f, y * T), above = Spot(13f, -11f, (y - h) * T);
                bool walks = h * T <= data.StepUp;
                string at = $"step of {h * T:0} px at tile {x},{y} {(dir > 0 ? "right" : "left")}";
                foreach (bool up in walks ? new[] { true, false } : new[] { true })
                {
                    Vector2 from = up ? below : above, to = up ? above : below;
                    enemies.Clear(); SpawnEnemy(data, from); var r = enemies[0];
                    if (Physics.InStone(r.Body, map)) { log.AppendLine($"      {at}: no room to stand"); continue; }
                    while (r.Current == EnemyActor.State.Spawning) r.Update(enemyContext, dt);
                    r.Body.Feet = from; float t = 0f, jerk = 0f; int air = 0; bool there = false; float highest = r.Body.Feet.Y;
                    player.Body.Feet = from; for (int i = 0; i < 6; i++) r.Update(enemyContext, dt);
                    float art = r.ArtFeet.Y;
                    for (; t < 6f && !there; t += dt)
                    {
                        player.Heal(99); player.Body.Feet = to; player.Body.Velocity = Vector2.Zero; r.Alert(); r.Update(enemyContext, dt);
                        if (!r.Body.Grounded) air++;
                        jerk = MathF.Max(jerk, MathF.Abs(r.ArtFeet.Y - art)); art = r.ArtFeet.Y; highest = MathF.Min(highest, r.Body.Feet.Y);
                        there = MathF.Abs(r.Body.Feet.Y - to.Y) < 1f && MathF.Abs(r.Body.Feet.X - to.X) < 9f;
                    }
                    bool ok = walks ? there && air == 0 && jerk < 3.5f : highest > to.Y + 1f;
                    if (walks) low++; else high++;
                    if (!ok) wrong++;
                    if (walks || !ok) log.AppendLine($"{(ok ? "ok   " : "WRONG")} {at}, {(up ? "up" : "down")}: {(there ? $"there after {t:0.0} s" : $"at {r.Body.Feet.X:0},{r.Body.Feet.Y:0} {r.NavDebug}")}, {air} frames in the air, drawn at most {jerk:0.0} px higher or lower from frame to frame");
                }
            }
            log.AppendLine($"{low} walks over low steps, {high} high ones he can't get up; wrong: {wrong}");
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, $"step_test_{runMap}.txt"), log.ToString());
        }
    }
}
