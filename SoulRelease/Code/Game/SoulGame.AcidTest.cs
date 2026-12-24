using System;
using System.Linq;
using System.Text;
using SoulRelease.Data;
using SoulRelease.Enemies;
using SoulRelease.Physics2D;
using SoulRelease.Player;
using SoulRelease.Waves;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public sealed partial class SoulGame
    {
        /// <summary>
        /// --moves --acid-test --map castle: plays the acid pit through without drawing and writes acid_test.txt. The hero
        /// falls in at every bad moment (standing, dashing, blinking, soul away, last heart), crosses the pit both ways with
        /// many timings, enemies are knocked in, and every walker chases him round the pit.
        /// </summary>
        private void AcidTest()
        {
            const float dt = 1f / 60f;
            var log = new StringBuilder();
            int wrong = 0;
            void Say(bool good, string what) { if (!good) wrong++; log.AppendLine($"{(good ? "ok   " : "WRONG")} {what}"); }

            // the pool, the floor before and behind it, and the platform over it, read from the map itself
            int row = 0, x0 = 0, x1 = 0;
            for (int y = 0; y < map.Height && x1 == 0; y++)
            for (int x = 0; x < map.Width; x++)
                if (map.Get(x, y) == TileKind.Acid) { row = y; x0 = x; while (map.Get(x + 1, y) == TileKind.Acid) x++; x1 = x; break; }
            int floor = row; while (map.Get(x0 - 1, floor - 1) == TileKind.Solid) floor--;
            float left = x0 * 16f, right = (x1 + 1) * 16f, over = (left + right) / 2f, floorY = floor * 16f;
            int mid = (int)(over / 16f), top = floor; while (top > 0 && map.Get(mid, top) != TileKind.Solid) top--;
            log.AppendLine($"pool columns {x0}-{x1}, surface row {row}, floor row {floor}, platform row {top}");

            PlayerController Hero(Vector2 feet)
            {
                StartRun();
                player.Body.Feet = feet;
                for (int i = 0; i < 3; i++) Step(0f);
                return player;
            }
            void Step(float move, bool jump = false, bool held = false, bool dash = false, bool soul = false)
            {
                input.Override(move, jump, held, false, false, false, dash, soul);
                player.Update(input, map, enemies, dt);
            }
            bool Wet() => map.InAcid(player.Body.Box, player.Data.Acid.Depth);

            // ---- the hero falls in
            var start = new Vector2(left - 24f - 88f, floorY); // on the floor well before the edge block
            foreach (var how in new[] { "walking off", "in a dash", "while blinking" })
            {
                var h = Hero(start);
                var stood = h.Body.Feet;
                h.Body.Feet = new Vector2(left + 40f, how == "in a dash" ? row * 16f + 1f : floorY - 30f);
                if (how == "while blinking") h.TakeHit(new HitInfo(this, h, "test", 1, h.Body.Feet), Vector2.Zero);
                int before = h.Health, falls = 0, wet = 0;
                if (how == "in a dash") Step(1f, dash: true);
                for (int i = 0; i < 90; i++) { int hp = h.Health; Step(0f); if (h.Health < hp) falls++; if (Wet()) wet++; }
                float back = Vector2.Distance(h.Body.Feet, stood);
                Say(before - h.Health == 1 || how == "in a dash" && h.Health == h.Data.MaxHealth - 1, $"{how}: hearts {before} -> {h.Health}");
                Say(back < 2f && h.Body.Grounded && wet == 0, $"{how}: back at {h.Body.Feet.X:0},{h.Body.Feet.Y:0} (stood at {stood.X:0},{stood.Y:0}), frames left in the acid {wet}, blinking {h.Invulnerable}");
            }
            {
                // without his soul he wades through it, out on the other side; once it is back the acid burns again
                var h = Hero(start); Step(0f, soul: true); h.Body.Feet = new Vector2(left + 40f, floorY - 30f);
                int hp = h.Health, wet = 0; bool ghost = true, landed = false;
                for (int i = 0; i < 600 && h.Health == hp; i++) { Step(0f); if (Wet()) { wet++; ghost &= h.Ghostly || h.Invulnerable; } }
                Say(wet > 60 && ghost && h.Health == hp - 1 && !Wet(), $"soul away: {wet / 60f:0.0} s in the acid without harm, then hearts {hp} -> {h.Health}");
                h = Hero(start); Step(0f, soul: true); h.Body.Feet = new Vector2(right - 60f, floorY - 30f);
                for (int i = 0; i < 180 && !landed; i++) { Step(1f, jump: h.Body.Grounded || h.Body.WallContact != 0 && i % 8 == 0, held: true); landed = h.Body.Grounded && h.Body.Feet.X > right + 12f; }
                Say(landed && h.Health == h.Data.MaxHealth, $"soul away: climbs out on the other side with {h.Health} hearts");
            }
            {
                var h = Hero(start); int died = 0; GameEvents.PlayerDied += () => died++;
                for (int n = 0; n < h.Data.MaxHealth; n++) { h.Body.Feet = new Vector2(left + 40f, floorY - 8f); for (int i = 0; i < 90; i++) Step(0f); }
                Say(!h.Alive && died == 1 && h.Health == 0, $"last heart: dead {!h.Alive}, died {died} time, hearts {h.Health}");
                float fell = h.Body.Feet.Y; for (int i = 0; i < 60 * 6; i++) Step(0f);
                Say(Wet() && h.Body.Feet.Y >= fell && MathF.Abs(h.Body.Feet.X - left - 40f) < 40f, $"last heart: his body stays in the acid, sunk from {fell - row * 16f:0} to {h.Body.Feet.Y - row * 16f:0} px under its surface");
                h = Hero(start); int splashes = 0; Action<object, Vector2> hear = (who, _) => { if (who == h) splashes++; }; GameEvents.AcidTouched += hear;
                h.Body.Feet = new Vector2(left + 40f, floorY - 40f); h.TakeHit(new HitInfo(this, h, "test", 99, h.Body.Feet), Vector2.Zero);
                for (int i = 0; i < 180; i++) Step(0f);
                GameEvents.AcidTouched -= hear;
                Say(!h.Alive && splashes == 1 && Wet(), $"killed over the pool: falls in with {splashes} splash and stays there");
            }
            {
                // runs over the edge again and again: never thrown back somewhere he slides in again by himself
                var h = Hero(start); int hp = h.Health; float t = 0f;
                for (; t < 8f && h.Health == hp; t += dt) Step(1f, jump: h.Body.WallContact != 0, held: true);
                for (int i = 0; i < 60; i++) Step(0f);
                Say(h.Health == hp - 1 && FirmHere(), $"ran in at full speed: hearts {hp} -> {h.Health}, back at {h.Body.Feet.X:0},{h.Body.Feet.Y:0}");
            }
            bool FirmHere() => player.Body.Grounded && map.Get(TileMap.ToTile(player.Body.Feet.X - 18f), TileMap.ToTile(player.Body.Feet.Y + 1f)) == TileKind.Solid
                                                    && map.Get(TileMap.ToTile(player.Body.Feet.X + 18f), TileMap.ToTile(player.Body.Feet.Y + 1f)) == TileKind.Solid;

            // ---- the crossing: from the block before the pit onto the platform, and from there to the other side
            int px0 = mid, px1 = mid; while (map.Get(px0 - 1, top) == TileKind.Solid) px0--; while (map.Get(px1 + 1, top) == TileKind.Solid) px1++;
            int bl = x0 - 1; while (map.Get(bl, floor - 1) != TileKind.Solid) bl--; // blocks on both banks
            int br = x1 + 1; while (map.Get(br, floor - 1) != TileKind.Solid) br++;
            int tl = floor; while (map.Get(bl, tl - 1) == TileKind.Solid) tl--;
            int tr = floor; while (map.Get(br, tr - 1) == TileKind.Solid) tr--;
            foreach (var (name, from, end, target) in new[]
            {
                ("left block -> platform", new Vector2((bl - 1) * 16f, tl * 16f), (bl + 1) * 16f, top), ("platform -> right block", new Vector2((px0 + 1) * 16f, top * 16f), (px1 + 1) * 16f, tr),
                ("right block -> platform", new Vector2((br + 2) * 16f, tr * 16f), br * 16f, top), ("platform -> left block", new Vector2(px1 * 16f, top * 16f), px0 * 16f, tl),
            })
                foreach (bool dashes in new[] { false, true })
                {
                    int dir = end > from.X ? 1 : -1, made = 0, tried = 0; float first = 9f, last = 0f;
                    for (float early = 0f; early <= 12f; early += 4f)
                    for (float wait = 0.05f; wait <= (dashes ? 0.8f : 0.05f); wait += 0.05f)
                    {
                        var h = Hero(from); int hp = h.Health; tried++;
                        float air = -1f; bool landed = false;
                        for (float t = 0f; t < 4f && !landed && h.Health == hp; t += dt)
                        {
                            bool jump = air < 0f && (h.Body.Feet.X - (end - dir * early)) * dir >= 0f;
                            if (jump) air = 0f;
                            bool dash = dashes && air >= wait && air < wait + dt;
                            Step(dir, jump, true, dash);
                            if (air >= 0f) { air += dt; landed = air > 0.1f && h.Body.Grounded && MathF.Abs(h.Body.Feet.Y - target * 16f) < 1f && (h.Body.Feet.X - end) * dir > 40f; if (h.Body.Grounded && air > 0.2f && !landed) break; }
                        }
                        if (landed) { made++; first = MathF.Min(first, wait); last = MathF.Max(last, wait); }
                    }
                    Say(dashes ? made > 0 : made == 0, $"{name} {(dashes ? $"with a dash: {made} of {tried} timings land, dash {first:0.00}-{last:0.00} s after the jump" : $"without a dash: {made} of {tried} land (none should)")}");
                }

            // ---- enemies
            var kinds = GameData.Load<EnemyDataFile>("data/enemies.json").Enemies.Where(e => !e.Flying && e.Seraph == null && e.Brain != "dummy").ToList();
            foreach (var d in kinds) d.SpawnTime = 0.01f;
            {
                var g = kinds.First(k => k.Id == "ghoul");
                log.AppendLine($"ghoul jump {g.JumpVelocity} gravity {g.Gravity} leap {g.LeapSpeed} body {g.Body.W}x{g.Body.H}");
                foreach (var s in enemyContext.NavFor(g.JumpVelocity, g.Gravity, g.LeapSpeed, g.Body.H, g.Body.W).Segments.Where(s => s.Floor >= top && s.X1 > bl - 12 && s.X0 < br + 12))
                    log.AppendLine($"     floor {s.Floor} [{s.X0}-{s.X1}] -> " + string.Join(", ", s.Links.Select(l => $"{l.Kind} {l.To.Floor} [{l.To.X0}-{l.To.X1}] {l.Speed:0}").Distinct()));
            }
            foreach (var d in kinds.Where(d => d.Brain != "wallcrawler" && d.KnockbackScale > 0f))
            {
                Hero(start); int died = 0, sizzled = 0; GameEvents.EnemyDied += _ => died++; GameEvents.AcidTouched += (_, _) => sizzled++;
                var e = new EnemyActor(d, library.LoadSet(d.Sprites), new Vector2(left + 30f, floorY - 6f)); enemies.Add(e);
                for (int i = 0; i < 600 && !e.Remove; i++) e.Update(enemyContext, dt);
                Say(died == 1 && sizzled == 1 && kills == 1 && e.Remove, $"{d.Id} knocked in: died {died} time, counted {kills}, corpse gone {e.Remove}");
            }
            foreach (var d in kinds)
            {
                // 40 of them, one by one, chase a hero who stands on the platform, or on the other side
                int lost = 0, reached = 0, there = 0; string where = "";
                bool jumps = d.CanJump && d.Brain == "chaser";
                for (int n = 0; n < 40; n++)
                {
                    bool leftSide = n % 2 == 0; bool onPlatform = n % 4 < 2;
                    Hero(onPlatform ? new Vector2(over, top * 16f) : new Vector2(leftSide ? right + 28f : left - 28f, floorY));
                    var spot = player.Body.Feet;
                    var e = new EnemyActor(d, library.LoadSet(d.Sprites), new Vector2(leftSide ? left - 100f - n * 2f : right + 60f + n * 2f, floorY)); enemies.Add(e);
                    for (int i = 0; i < 60 * 20 && e.Alive && e.Current != EnemyActor.State.Attack; i++)
                    {
                        if (d.NeedsSight) e.Alert();
                        e.Update(enemyContext, dt); EnemyActor.Separate(enemies, map, dt);
                    }
                    if (jumps && n < 4) log.AppendLine($"     #{n} from {(leftSide ? "left" : "right")}: {e.Current} at {e.Body.Feet.X:0},{e.Body.Feet.Y:0}, hero {player.Body.Feet.X:0},{player.Body.Feet.Y:0}, {e.NavDebug}");
                    if (!e.Alive) { lost++; where += $" {e.Body.Feet.X:0}"; }
                    if (onPlatform) { there++; if (e.Current == EnemyActor.State.Attack && MathF.Abs(e.Body.Feet.Y - spot.Y) < 4f) reached++; }
                }
                Say(lost == 0, $"{d.Id} chasing round the pit: {lost} of 40 fell in{where}{(jumps ? $"; {reached} of {there} reached him on the platform" : "")}");
            }
            {
                // a crowd of Ghouls after a hero on the platform
                Hero(new Vector2(over, top * 16f)); int died = 0; GameEvents.EnemyDied += _ => died++;
                var g = kinds.First(k => k.Id == "ghoul");
                for (int i = 0; i < 8; i++) enemies.Add(new EnemyActor(g, library.LoadSet(g.Sprites), new Vector2(i < 4 ? left - 90f - i * 24f : right + 60f + i * 24f, floorY)));
                for (int i = 0; i < 60 * 30; i++) { player.Heal(99); foreach (var e in enemies) { e.Alert(); e.Update(enemyContext, dt); } EnemyActor.Separate(enemies, map, dt); player.Body.Feet = new Vector2(over, top * 16f); }
                Say(died <= 2, $"8 Ghouls at once for 30 s: {died} fell in, {enemies.Count(e => MathF.Abs(e.Body.Feet.Y - top * 16f) < 4f)} on the platform at the end");
            }
            {
                // Ghouls on the platform, the hero back on the floor: they come after him, none stays there
                Hero(new Vector2(left - 200f, floorY)); int died = 0; GameEvents.EnemyDied += _ => died++;
                var g = kinds.First(k => k.Id == "ghoul");
                for (int i = 0; i < 3; i++) enemies.Add(new EnemyActor(g, library.LoadSet(g.Sprites), new Vector2(over - 20f + i * 20f, top * 16f)));
                for (int i = 0; i < 60 * 15; i++) { player.Heal(99); player.Body.Feet = new Vector2(left - 200f, floorY); foreach (var e in enemies) { e.Alert(); e.Update(enemyContext, dt); } EnemyActor.Separate(enemies, map, dt); }
                Say(died == 0 && enemies.All(e => MathF.Abs(e.Body.Feet.X - player.Body.Feet.X) < 120f), $"3 Ghouls leave the platform after him: {died} fell in, at {string.Join(" ", enemies.Select(e => $"{e.Body.Feet.X:0},{e.Body.Feet.Y:0}"))}");
            }
            {
                // a whole wave thrown into the acid as it comes: the wave must end
                Hero(start); float t = 0f; var thrown = new System.Collections.Generic.HashSet<EnemyActor>();
                for (; t < 90f && waves.Current is WaveDirector.Phase.Banner or WaveDirector.Phase.Fighting && t < 90f; t += dt)
                {
                    foreach (var s in waves.Update(dt, enemies.Count(e => e.Alive), player.Body.Feet)) SpawnEnemy(enemyFile.Enemies.First(k => k.Id == s.EnemyId), s.Feet);
                    foreach (var e in enemies)
                    {
                        if (e.Alive && e.Current != EnemyActor.State.Spawning && e.Data.Brain == "wallcrawler") e.TakeHit(new HitInfo(player, e, "test", 99, e.Body.Feet), Vector2.Zero);
                        else if (e.Alive && e.Current != EnemyActor.State.Spawning && thrown.Add(e)) e.Body.Feet = new Vector2(left + 60f, floorY - 4f);
                        e.Update(enemyContext, dt);
                    }
                    enemies.RemoveAll(e => e.Remove);
                }
                foreach (var e in enemies) log.AppendLine($"     left: {e.Data.Id} {e.Current} alive {e.Alive} at {e.Body.Feet.X:0},{e.Body.Feet.Y:0}");
                log.AppendLine($"     to spawn {waves.RemainingToSpawn}");
                Say(waves.Current == WaveDirector.Phase.Cleared, $"wave 1 thrown into the acid: {waves.Current} after {t:0.0} s, {kills} killed");
            }
            log.AppendLine(wrong == 0 ? "ALL OK" : $"{wrong} WRONG");
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "acid_test.txt"), log.ToString());
        }
    }
}