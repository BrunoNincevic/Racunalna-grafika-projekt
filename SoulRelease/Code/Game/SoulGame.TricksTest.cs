using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SoulRelease.Combat;
using SoulRelease.Enemies;
using SoulRelease.Physics2D;
using SoulRelease.Player;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public sealed partial class SoulGame
    {
        /// <summary>
        /// --moves --tricks-test --map abbey: without drawing, the Grave Crawler's grab, the Wraith's vanishing, the Ravager's
        /// dash (over the hole in the abbey's floor too) and how fast the Bone Priest calls. Writes tricks_test_[map].txt.
        /// </summary>
        private void TricksTest()
        {
            const float dt = 1f / 60f;
            var log = new StringBuilder();
            int wrong = 0;
            StartRun();
            bool abbey = runMap == "abbey", castle = runMap == "castle";
            float floor = abbey ? 33 * 16f : castle ? 36 * 16f : player.Body.Feet.Y, mid = abbey ? 43 * 16f : castle ? 32 * 16f : map.PixelWidth / 2f;
            void Say(bool ok, string what) { if (!ok) wrong++; log.AppendLine($"{(ok ? "ok   " : "WRONG")} {what}"); }
            EnemyActor Put(string id, float x, float y = -1f) { SpawnEnemy(enemyFile.Enemies.First(e => e.Id == id), new Vector2(x, y < 0f ? floor : y)); return enemies[^1]; }
            void Fresh(float x) { StartRun(); enemies.Clear(); player.Body.Feet = new Vector2(x, floor); player.Body.Velocity = Vector2.Zero; }
            int hurt = 0; string by = "";
            void Step(float move = 0f, bool jump = false, bool dash = false, bool light = false, bool hold = false)
            {
                player.Heal(99);
                input.Override(move, jump, jump || hold, false, light, false, dash, false);
                GameClock.Tick(dt);
                float d = GameClock.Delta;
                int before = player.Health;
                player.Update(input, map, enemies.Cast<IHittable>(), d);
                foreach (var e in enemies) e.Update(enemyContext, d);
                SpawnSummoned();
                EnemyActor.Separate(enemies, map, d);
                enemies.RemoveAll(e => e.Remove);
                ContactDamage();
            }
            void Listen() { hurt = 0; GameEvents.Hit += h => { if (h.Target == player) { hurt++; by += h.AttackId + " "; } }; }

            // ---- the crawler
            Fresh(mid); Listen(); by = "";
            var c = Put("grave_crawler", mid); c.Alert();
            for (int i = 0; i < 30; i++) { Step(); player.Body.Feet = c.Body.Feet; if (c.Current == EnemyActor.State.Attack) break; }
            Say(hurt == 0, "lying in the hero it does nothing to him");
            foreach (int side in new[] { -1, 1 })
            {
                Fresh(mid); Listen(); by = "";
                c = Put("grave_crawler", mid + side * 90f);
                float t = 0f, held = 0f, caughtAt = 0f, dragged = 0f, far = 0f, nearest = 999f, second = -1f, freed = 0f; int grabs = 0; bool was = false;
                for (; t < 14f; t += dt)
                {
                    Step();
                    bool now = player.Current == PlayerController.State.Grabbed;
                    if (now && !was) { grabs++; if (grabs == 1) { caughtAt = player.Body.Feet.X; far = MathF.Abs(player.Body.Feet.X - c.Body.Feet.X); } else if (second < 0f) second = t; }
                    if (now && grabs == 1) { held += dt; nearest = MathF.Min(nearest, MathF.Abs(player.Body.Feet.X - c.Body.Feet.X)); }
                    if (now && grabs == 1) dragged = MathF.Abs(player.Body.Feet.X - caughtAt);
                    if (was && !now && grabs == 1) freed = t;
                    was = now;
                }
                Say(grabs >= 2 && held is > 0.4f and < 0.9f && dragged > 30f, $"side {side}: grabs him from {far:0} px, drags him {dragged:0} px, to {nearest:0} px from it, in {held:0.00} s");
                Say(hurt == grabs || hurt == grabs - 1, $"one heart each time and only then: {grabs} grabs, {hurt} hits ({string.Join(" ", by.Split(' ').Distinct())})");
                Say(second - freed > 3.5f, $"free for {second - freed:0.0} s before it grabs again");
            }
            Fresh(mid); Listen(); for (int k = 0; k < 4; k++) Put("grave_crawler", mid + (k % 2 == 0 ? -1 : 1) * (60f + k * 20f));
            float last = -9f, least = 99f; bool gripped = false;
            for (float t = 0f; t < 25f; t += dt) { Step(); bool now = player.Current == PlayerController.State.Grabbed; if (now && !gripped) least = MathF.Min(least, t - last); if (!now && gripped) last = t; gripped = now; }
            Say(least > 2.3f, $"four of them: never less than {least:0.0} s between two grabs, {hurt} hits in 25 s");
            // out of its reach by jumping when it rears up
            Fresh(mid); Listen(); c = Put("grave_crawler", mid + 60f); int tried = 0; bool up = false;
            for (float t = 0f; t < 14f; t += dt)
            {
                bool rears = c.Current == EnemyActor.State.Attack && c.Animator.Frame >= 2;
                Step(jump: rears && !up && player.Body.Grounded, hold: rears); if (rears && !up) tried++; up = rears;
            }
            Say(tried >= 3 && hurt == 0, $"a hero who jumps when it rears up is never caught ({tried} tries)");
            Fresh(mid); c = Put("grave_crawler", mid + 60f);
            for (int i = 0; i < 600 && !c.Holding; i++) Step();
            c.TakeHit(new HitInfo(player, c, "test", 99, c.Body.Feet), Vector2.Zero); for (int i = 0; i < 12; i++) Step();
            Say(player.Current == PlayerController.State.Normal, "with it dead he is free at once");

            // ---- the wraith
            {
                Fresh(mid); Listen(); by = "";
                var w = Put("wraith", mid + 60f, floor - 40f);
                float closest = 999f, unseen = 0f, t = 0f, blind = 0f; int times = 0, moved = 0, sides = 0; bool gone = false; Vector2 from = default; float swoop = 99f, seenFor = 0f;
                for (; t < 60f; t += dt)
                {
                    int h0 = hurt; Step();
                    bool now = w.Seen < 0.02f;
                    if (now && !gone) { times++; from = w.Body.Box.Center - player.Body.Box.Center; }
                    if (now) { unseen += dt; if (hurt > h0) blind++; closest = MathF.Min(closest, Vector2.Distance(w.Body.Box.Center, player.Body.Box.Center)); }
                    if (!now && gone) { var to = w.Body.Box.Center - player.Body.Box.Center; if (Vector2.Distance(from, to) > 40f) moved++; if (from.X * to.X < 0f) sides++; seenFor = 0f; }
                    if (w.Seen > 0.6f) { seenFor += dt; if (w.Attack != null && w.Attack.IsActiveOnFrame(w.Animator.Frame) && seenFor > 0f) { swoop = MathF.Min(swoop, seenFor); seenFor = -99f; } }
                    gone = now;
                }
                Say(times >= 6 && unseen / times is > 0.9f and < 1.9f, $"wraith: vanished {times} times in a minute, {unseen / times:0.0} s each");
                Say(blind == 0 && hurt > 0, $"never hurts him unseen, {hurt} hits in all");
                Say(closest > 25f, $"unseen it stays {closest:0} px or more away from him");
                Say(moved >= times * 0.7f && sides < times, $"came back somewhere else {moved} times, {sides} of them on the other side");
                Say(swoop > 0.6f, $"in sight for {swoop:0.0} s or more before it strikes");
                for (int i = 0; i < 900 && w.Seen > 0.02f; i++) Step();
                w.TakeHit(new HitInfo(player, w, "test", 1, w.Body.Feet), Vector2.Zero); int hp = w.Health; for (int i = 0; i < 30; i++) Step();
                Say(hp == w.MaxHealth - 1 && w.Seen > 0.95f, "a blow finds it unseen and it shows itself");
            }

            // ---- the ravager
            void Dashes(string where, float heroX, float himX, float least, bool gap)
            {
                Fresh(heroX); Listen();
                var r = Put("ravager", himX); r.Alert(); r.Facing = heroX < himX ? -1 : 1;
                int n = 0, inAir = 0; float first = -1f, prev = -9f, wait = 99f, start = 0f, length = 0f, end = 0f; bool was = false, fell = false;
                for (float t = 0f; t < 25f; t += dt)
                {
                    float keep = heroX; Step(); player.Body.Feet = new Vector2(keep, floor); player.Body.Velocity = Vector2.Zero;
                    r.Alert();
                    if (r.Dashing && !was) { n++; if (first < 0f) first = t; else wait = MathF.Min(wait, t - prev); prev = t; start = r.Body.Feet.X; }
                    if (r.Dashing && !r.Body.Grounded) inAir++;
                    if (was && !r.Dashing) { length = MathF.Max(length, MathF.Abs(r.Body.Feet.X - start)); end = MathF.Abs(r.Body.Feet.X - heroX); }
                    if (r.Body.Feet.Y > floor + 20f) fell = true;
                    was = r.Dashing;
                    if (n > 0 && !r.Dashing && !gap && t - prev > 1.5f) { r.Body.Feet = new Vector2(himX, floor); r.Body.Velocity = Vector2.Zero; } // back to the start for the next one
                }
                Say(n > 0 && !fell && length > least && end < 70f, $"ravager {where}: first dash after {first:0.0} s, {length:0} px long, ends {end:0} px from him, {n} in 25 s, hits {hurt}{(fell ? ", FELL" : "")}");
                if (n > 1) Say(wait > 3.5f, $"never less than {wait:0.0} s between two dashes");
            }
            Dashes("on open floor", mid - 90f, mid + 90f, 80f, false);
            Dashes("the other way", mid + 90f, mid - 90f, 80f, false);
            if (abbey) { Dashes("over the hole in the floor", 67 * 16f + 40f, 59 * 16f, 110f, true); Dashes("over the hole, back", 59 * 16f - 24f, 68 * 16f, 110f, true); }
            {
                Fresh(mid - 90f); var r = Put("ravager", mid + 90f); r.Alert(); bool stopped = false;
                for (int i = 0; i < 1500 && !stopped; i++) { Step(); if (r.Dashing) { r.TakeHit(new HitInfo(player, r, "test", 1, r.Body.Feet), Vector2.Zero); Step(); stopped = !r.Dashing; break; } }
                Say(stopped, "a blow stops it in its dash");
            }

            // the dash itself: hits a hero who stands there, not one who jumps or dashes through it
            foreach (var how in new[] { "stands", "jumps", "dashes" })
            {
                Fresh(mid - 90f); Listen(); var r = Put("ravager", mid + 90f); r.Alert(); r.Facing = -1; int rushes = 0, struck = 0; bool was = false, acted = false;
                Action<HitInfo> count = h => { if (h.Target == player && h.AttackId == "ravager_dash") struck++; }; GameEvents.Hit += count;
                for (float t = 0f; t < 60f && rushes < 5; t += dt)
                {
                    float gap = MathF.Abs(r.Body.Feet.X - player.Body.Feet.X); r.Alert();
                    if (!r.Dashing && was) { rushes++; acted = false; }
                    if (r.Current == EnemyActor.State.Chase) { r.Body.Feet = new Vector2(mid + 90f, floor); r.Body.Velocity = Vector2.Zero; } // waits there for the next one
                    was = r.Dashing;
                    bool now = r.Dashing && !acted && gap < (how == "jumps" ? 165f : 110f); if (now) acted = true;
                    Step(how == "dashes" && now ? 1f : 0f, jump: how == "jumps" && now, dash: how == "dashes" && now, hold: true);
                    if (!r.Dashing) { player.Body.Feet = new Vector2(mid - 90f, floor); player.Body.Velocity = Vector2.Zero; }
                }
                GameEvents.Hit -= count;
                Say(rushes == 5 && (how == "stands" ? struck >= 4 : struck == 0), $"ravager's dash at a hero who {how}: {struck} of {rushes} hit him");
            }

            // ---- killed in the air while something big pushes him against a wall: his body falls to the floor
            {
                int hung = 0, tries = 0; string where = "";
                foreach (int side in new[] { -1, 1 })
                for (int k = 0; k < 24; k++)
                {
                    Fresh(mid);
                    // the nearest wall on that side, a few tiles over the floor
                    float x = mid, half = player.Body.Width * 0.5f, y = floor - 70f - k * 0.7f;
                    while (map.Get(TileMap.ToTile(x), TileMap.ToTile(y)) != TileKind.Solid && x > 0f && x < map.PixelWidth) x += side;
                    player.Body.Feet = new Vector2(x - side * (half + 3f + k * 0.37f), y); player.Body.Velocity = Vector2.Zero;
                    if (Physics.InStone(player.Body, map)) continue;
                    tries++;
                    input.Override(0f, false, false, false, false, false, false, false);
                    for (int i = 0; i < 6; i++) { player.Shove(side * 260f); player.Update(input, map, enemies, dt); }
                    player.TakeHit(new HitInfo(this, player, "test", 99, player.Body.Feet), new Vector2(side * 170f, -80f));
                    for (int i = 0; i < 240; i++) player.Update(input, map, enemies, dt);
                    int row = TileMap.ToTile(player.Body.Feet.Y + 2f); bool stands = false;
                    for (float dx = -half + 1f; dx <= half - 1f; dx += 1f) stands |= map.Get(TileMap.ToTile(player.Body.Feet.X + dx), row) != TileKind.Empty;
                    if (!stands) { hung++; where = $", last at {player.Body.Feet.X:0.00},{player.Body.Feet.Y:0.0}"; }
                }
                Say(tries > 10 && hung == 0, $"killed against a wall in the air: {hung} of {tries} bodies stay up there{where}");
            }

            // ---- touching them: who hurts, who does nothing
            foreach (var data in enemyFile.Enemies.Where(e => e.Id != "hollow_seraph" && !(castle && e.Boss))) // (in the castle he waits for the hero in the hall)
            {
                Fresh(mid); Listen();
                var brain = data.Brain; data.Brain = "dummy";
                var e = Put(data.Id, mid + 8f); while (e.Current == EnemyActor.State.Spawning) { player.Body.Feet = new Vector2(mid - 200f, floor); Step(); }
                e.Body.Feet = new Vector2(mid + 8f, floor); player.Body.Feet = new Vector2(mid, floor); player.Body.Velocity = Vector2.Zero; hurt = 0; by = "";
                for (int i = 0; i < 20; i++) Step(); // before any real blow of theirs can land
                data.Brain = brain; bool touched = by.Contains("contact");
                bool hurts = data.Id is "tomb_mite" or "censer_nun" or "bone_priest" or "bone_caster" or "spitting_skull" or "husk_brute" || data.Boss;
                float went = MathF.Abs(player.Body.Feet.X - mid);
                // the harmless ones only let him out of where they were put on top of each other
                Say(touched == hurts && (hurts || went < 22f), $"touching {data.Name}: {(touched ? "hurts, " : "nothing, ")}he ends up {went:0} px away");
            }

            // ---- nobody lets him through, unless he dashes
            foreach (var data in enemyFile.Enemies.Where(e => e.Id != "hollow_seraph" && !(castle && e.Boss))) // (in the castle he waits for the hero in the hall)
            foreach (bool dashes in new[] { false, true })
            {
                var brain = data.Brain; data.Brain = "dummy";
                Fresh(mid - 200f); var e = Put(data.Id, mid); while (e.Current == EnemyActor.State.Spawning) Step();
                player.Body.Feet = new Vector2(mid - 50f, floor); player.Body.Velocity = Vector2.Zero;
                for (int i = 0; i < 6; i++) Step(0.5f);
                float most = -999f;
                for (int i = 0; i < (dashes ? 26 : 90); i++)
                {
                    if (e.Current != EnemyActor.State.Dead) e.Body.Feet = new Vector2(mid, floor);
                    e.Body.Velocity = Vector2.Zero;
                    Step(1f, dash: dashes && i == 0); most = MathF.Max(most, player.Body.Feet.X - mid);
                }
                data.Brain = brain;
                Say(dashes ? most > data.Body.W * 0.5f : most < 0f, $"{data.Name}: he {(dashes ? "dashes through" : "runs into it and stays outside")} ({most:0} px from its middle)");
            }

            // ---- without his soul he is a ghost: through everyone, unhurt and not pushed
            foreach (var data in enemyFile.Enemies.Where(e => e.Id != "hollow_seraph" && !(castle && e.Boss)))
            {
                var brain = data.Brain; data.Brain = "dummy";
                Fresh(mid - 200f); var e = Put(data.Id, mid); while (e.Current == EnemyActor.State.Spawning) Step();
                player.Body.Feet = new Vector2(mid - 60f, floor); player.Body.Velocity = Vector2.Zero;
                input.Override(0f, false, false, false, false, false, false, true); player.Update(input, map, enemies, dt);
                for (int i = 0; i < 40; i++) Step();
                Listen(); int frames = 0; float from = player.Body.Feet.X;
                for (; frames < 120 && player.Body.Feet.X < mid + 40f; frames++) { e.Body.Feet = new Vector2(mid, floor); e.Body.Velocity = Vector2.Zero; Step(1f); }
                data.Brain = brain;
                Say(player.SoulAway && hurt == 0 && player.Body.Feet.X >= mid + 40f && frames < 60, $"{data.Name}: without his soul he walks through it, {player.Body.Feet.X - from:0} px in {frames / 60f:0.0} s, hurt {hurt} times");
            }

            // ---- the ghoul after a hero who runs away
            {
                int hops = 0, tries = 0, bad = 0; float fastest = 0f; var g = enemyFile.Enemies.First(e => e.Id == "ghoul");
                for (int n = 0; n < 12; n++)
                {
                    Fresh(mid - 80f); var e = Put("ghoul", mid + 80f); while (e.Current == EnemyActor.State.Spawning) Step();
                    bool was = false; float x0 = 0f, floorAt = 0f;
                    for (float t = 0f; t < 6f; t += dt)
                    {
                        e.Alert(); if (MathF.Abs(e.Body.Feet.X - player.Body.Feet.X) < 100f) { tries++; e.Body.Feet = new Vector2(mid + 80f, floor); player.Body.Feet = new Vector2(mid - 80f, floor); }
                        Step();
                        if (e.Hopping && !was) { hops++; x0 = e.Body.Feet.X; floorAt = floor; fastest = MathF.Max(fastest, MathF.Abs(e.Body.Velocity.X)); }
                        if (!e.Hopping && was && MathF.Abs(e.Body.Feet.Y - floorAt) > 2f) bad++;
                        was = e.Hopping;
                    }
                }
                for (int k = 0; k < 6 && hops == 0; k++) { int cx = TileMap.ToTile(mid) - 6 + k * 2, r = TileMap.ToTile(floor + 1f); string col = ""; for (int y = r; y > r - 9; y--) col += map.Get(cx, y) + " "; log.AppendLine($"     column {cx}: {col}"); }
                Say(hops > 0 && hops < 40 && bad == 0 && fastest > g.MoveSpeed * 1.2f, $"ghoul: {hops} leaps in 72 s of running at him, up to {fastest:0} px/s (runs {g.MoveSpeed:0}), {bad} landed elsewhere");
                Fresh(mid - 60f); var angry = Put("ghoul", mid + 60f); while (angry.Current == EnemyActor.State.Spawning) Step(); angry.Alert(); Step();
                angry.Body.Feet = new Vector2(mid, floor); player.Body.Feet = new Vector2(mid, floor - 4000f); float mad = 0f;
                for (; mad < 15f && angry.Aggro; mad += dt) { player.Body.Feet = new Vector2(mid, -4000f); player.Body.Velocity = Vector2.Zero; Step(); }
                Say(mad > 5.5f && mad < 8f, $"ghoul: stays angry {mad:0.0} s after he is out of sight");
            }

            // ---- the ravager against a hero who moves: it may step back, but not keep doing it
            foreach (var (what, plan) in new (string, Func<float, float, (float, bool)>)[] {
                ("walks at it", (t, gap) => (gap > 14f ? 1f : 0f, false)),
                ("walks away from it", (t, gap) => (-1f, false)),
                ("comes and goes", (t, gap) => (t % 1.6f < 0.8f ? 1f : -1f, false)),
                ("walks at it, a slash every 0.6 s", (t, gap) => (gap > 14f ? 1f : 0f, t % 0.6f < dt)),
                ("walks at it, a slash whenever it is near", (t, gap) => (gap > 14f ? 1f : 0f, gap < 60f && t % 0.1f < dt)),
                ("stands, a slash every 0.6 s", (t, gap) => (0f, t % 0.6f < dt)) })
            {
                Fresh(mid - 60f); Listen();
                var r = Put("ravager", mid + 60f); while (r.Current == EnemyActor.State.Spawning) Step(); r.Alert();
                float back = 0f, longest = 0f, calmest = 0f, since = 0f, most = 0f; int blows = 0, dashes = 0; bool busy = false, was = false;
                for (float t = 0f; t < 25f; t += dt)
                {
                    r.Health = r.MaxHealth;
                    float dx = r.Body.Feet.X - player.Body.Feet.X; int to = dx < 0f ? -1 : 1;
                    var (move, slash) = plan(t, MathF.Abs(dx));
                    Step(move * to, light: slash);
                    if (abbey || castle) { } else if (player.Body.Feet.X < 60f || player.Body.Feet.X > map.PixelWidth - 60f) { float shift = mid - player.Body.Feet.X; player.Body.Feet.X += shift; r.Body.Feet.X = Math.Clamp(r.Body.Feet.X + shift, 40f, map.PixelWidth - 40f); }
                    // only while they face each other on the same floor: he may run away from it, or one of them falls into a hole
                    bool facing = MathF.Abs(dx) < 170f && MathF.Abs(r.Body.Feet.Y - player.Body.Feet.Y) < 6f && r.Body.Grounded;
                    bool away = facing && r.Current == EnemyActor.State.Chase && r.Body.Velocity.X * to > 20f;
                    back = away ? back + dt : MathF.Max(0f, back - dt * 4f); longest = MathF.Max(longest, back); if (away) calmest += dt;
                    bool now = r.Current == EnemyActor.State.Attack; if (now && !busy) blows++; busy = now;
                    if (r.Dashing && !was) dashes++; was = r.Dashing;
                    since = now ? 0f : facing && r.Current == EnemyActor.State.Chase ? since + dt : since; most = MathF.Max(most, since);
                }
                Say(longest < 1.2f && most < 5f, $"ravager, hero {what}: {blows} blows and dashes ({dashes}), steps back {calmest:0.0} of 25 s, {longest:0.0} s at a time; at most {most:0.0} s without a blow; hits him {hurt} times");
            }

            // ---- the priest
            foreach (int off in new[] { 100, 180, 280 })
            {
                if (off == 280 && runMap == "crypt") continue; // a wall stands between them there
                Fresh(mid - off / 2f); var p = Put("bone_priest", mid + off / 2f); p.Facing = -1;
                while (p.Current == EnemyActor.State.Spawning) Step();
                p.Facing = -1; float t = 0f; for (; t < 20f && !p.Aggro; t += dt) Step();
                float at = t; for (; t < 20f && enemies.Count == 1; t += dt) Step();
                Say(enemies.Count > 1 && t - at < 0.5f, $"priest {off} px away: {enemies.Count - 1} rise {t - at:0.00} s after he sees him");
            }
            foreach (var (kind, hits, each) in new[] { ("a blow every 0.3 s of 1", 9, 1), ("a blow every 0.3 s of 3", 9, 3), ("one of 5", 1, 5) })
            {
                Fresh(mid - 24f); var p = Put("bone_priest", mid); while (p.Current == EnemyActor.State.Spawning) Step();
                enemies.RemoveAll(e => e != p); enemyContext.Summoned.Clear(); int most = 0;
                for (int h = 0; h < hits; h++) { if (p.CanBeHit) p.TakeHit(new HitInfo(player, p, "test", each, p.Body.Feet), Vector2.Zero); for (int i = 0; i < 18; i++) { Step(); most = Math.Max(most, enemies.Count - 1); } }
                Say(each == 5 ? most == 0 : most > 0, $"caught from behind, {kind}: {most} rise");
            }

            {
                // whom he raises, over many callings
                var count = new Dictionary<string, int>(); int most = 0, stuck = 0, callings = 0;
                Fresh(mid - 90f); var p = Put("bone_priest", mid + 60f); while (p.Current == EnemyActor.State.Spawning) Step();
                bool was = false;
                for (int i = 0; i < 60 * 240; i++)
                {
                    p.Alert(); if (i % 600 == 0) { p.Body.Feet = new Vector2(mid + 60f, floor); }
                    player.Body.Feet = new Vector2(mid - 90f, floor);
                    Step(); bool now = p.Current == EnemyActor.State.Attack; if (now && !was) callings++; was = now;
                    most = Math.Max(most, enemies.Count(e => e.Master == p && e.Data.RiseSelf));
                    foreach (var e in enemies.Where(e => e.Master == p && e.Current != EnemyActor.State.Spawning).ToList())
                    {
                        count[e.Data.Id] = count.GetValueOrDefault(e.Data.Id) + 1;
                        if (Physics.InStone(e.Body, map)) stuck++;
                        enemies.Remove(e);
                    }
                }
                int all = count.Values.Sum(), rare = count.GetValueOrDefault("shieldbearer") + count.GetValueOrDefault("ravager");
                // at most one in a calling, by chance: not more often than three standard deviations over it
                float chance = p.Data.Summon.RareChance, often = callings * chance + 3f * MathF.Sqrt(callings * chance * (1f - chance));
                Say(all > 50 && rare > 0 && rare <= often && most <= 1 && stuck == 0, $"priest raises in {callings} callings: {string.Join(", ", count.Select(c => $"{c.Value} {c.Key}"))}; at most {most} big one at once, {stuck} in stone");
            }

            log.AppendLine(wrong == 0 ? "ALL OK" : $"{wrong} WRONG");
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, $"tricks_test_{runMap}.txt"), log.ToString());
        }
    }
}
