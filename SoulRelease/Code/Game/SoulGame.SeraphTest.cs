using System;
using System.Collections.Generic;
using System.Linq;
using SoulRelease.Combat;
using SoulRelease.Data;
using SoulRelease.Enemies;
using SoulRelease.Physics2D;
using SoulRelease.Player;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public partial class SoulGame
    {
        /// <summary>
        /// --moves --seraph-test --map abbey: the Hollow Seraph against a scripted hero, without drawing. Every move must hit
        /// him when he stands still, miss him when he dodges the way it is meant to be dodged, and leave her open long
        /// enough to be struck. Then the whole fight from the statue to the open doors. Writes seraph_test.txt.
        /// </summary>
        private void SeraphTest()
        {
            const float dt = 1f / 60f;
            var log = new System.Text.StringBuilder();
            int wrong = 0;
            float t = 0f; bool press = false;
            EnemyActor her = null;
            var room = SeraphRoom.OnMap[maps.Maps[mapIndex].Id];
            float left = room.Room[0] * 16f; // everything below is counted from the left end of her room
            // one tile of each thing she closes or breaks
            TileKind Tile(int[] at) => map.Get(at[0], at[1]);
            int[] pit = { room.Pit[0] + 3, room.Pit[1] }, doorL = { room.Walls[0][0], room.Room[2] - 3 }, doorR = { room.Walls[1][1], room.Room[2] - 3 };
            int[] chandelier = room.ChandelierLedges.Length > 0 ? new[] { room.ChandelierLedges[0][0] + 2, room.ChandelierLedges[0][2] } : null; // null: nobody can stand on it
            var ledges = room.ScaffoldLedges.Select(l => new[] { l[0] + 2, l[2] }).Concat(room.StoneLedges.Select(b => new[] { b[0] + 2, b[1] })).ToArray();
            var holes = room.Holes.Select(b => new[] { b[0], b[1] }).ToArray();

            void Say(bool ok, string text) { if (!ok) wrong++; log.AppendLine($"{(ok ? "ok   " : "WRONG")} {text}"); }
            void Step(float move = 0f, bool jump = false, bool hold = false, bool down = false, bool light = false, bool dash = false)
            {
                input.Override(move, jump, hold, down, light, false, dash, false);
                GameClock.Tick(dt);
                float d = GameClock.Delta;
                player.Update(input, map, enemies.Cast<IHittable>(), d);
                camera.Update(player, d);
                foreach (var e in enemies) e.Update(enemyContext, d);
                seraph.Update(d);
                enemies.RemoveAll(e => e.Remove);
                ContactDamage();
                t += d; press = !press;
            }
            void Meet(float heroX)
            {
                startWave = room.Keeps ? 10 : 1; // the hall as she finds it: the left door is gone already
                StartRun();
                enemies.Clear();
                player.Body.Feet = new Vector2(left + heroX, room.Room[2] * 16);
                SpawnEnemy(enemyFile.Enemies.First(e => e.Id == "hollow_seraph"), Vector2.Zero);
                her = enemies[0];
                her.Forced = EnemyActor.SeraphMove.None;
            }
            void Awake() { for (int i = 0; i < 60 * 8 && seraph.Current != SeraphFight.Stage.Fighting; i++) Step(); }

            // ---- every move three times over: standing still, dodging, dodging and striking back
            void Try(EnemyActor.SeraphMove move, float gap, string how, Action<float> dodge)
            {
                foreach (string kind in new[] { "stands still", how, "strikes back" })
                {
                    Meet(148f); Awake();
                    her.Body.Feet = new Vector2(left + 248f, seraph.Floor);
                    player.Body.Feet = new Vector2(left + 248f - gap, seraph.Floor);
                    int full = player.Health, before = her.Health;
                    her.Forced = move;
                    bool began = false; float start = t, open = 0f;
                    string by = "";
                    Action<HitInfo> note = h => { if (h.Target == player) by += $" {h.AttackId} at {t - start:0.00} s"; };
                    GameEvents.Hit += note;
                    for (int i = 0; i < 60 * 12; i++)
                    {
                        if (her.Act == move) { if (!began) { began = true; start = t; } her.Forced = EnemyActor.SeraphMove.None; }
                        else if (began && t - start > 0.2f) break;
                        if (began && her.Open) open += dt;
                        float gapNow = her.Body.Feet.X - player.Body.Feet.X;
                        if (!began || kind == "stands still") Step();
                        else if (kind == "strikes back" && her.Open && Safe())
                        {
                            float to = MathF.Sign(gapNow);
                            Step(MathF.Abs(gapNow) > 48f || player.Facing != to ? to : 0f, light: press && MathF.Abs(gapNow) < 62f);
                        }
                        else dodge(t - start);
                    }
                    for (int i = 0; i < 40; i++) Step(); // what is still in the air
                    int lost = full - player.Health, dealt = before - her.Health;
                    if (kind == "stands still") Say(lost > 0, $"{move}: he {kind}: {lost} hearts lost{by}");
                    else if (kind == how) Say(lost == 0, $"{move}: {kind}: {lost} hearts lost{by}");
                    else Say(dealt >= 2, $"{move}: {kind}: {dealt} damage dealt, {lost} hearts lost{by}; open for {open:0.0} s");
                }
            }
            bool Safe() => !seraph.Threat(player.Body.Feet.X);

            float gapTo() => her.Body.Feet.X - player.Body.Feet.X;
            void JumpWaves(float move = 0f) { bool j = seraph.WaveNear(player.Body.Feet.X, 46f) && player.Body.Grounded; Step(move, jump: j, hold: true); }

            var d = enemyFile.Enemies.First(e => e.Id == "hollow_seraph").Seraph;
            Try(EnemyActor.SeraphMove.Rake, 70f, "jumps it", s => Step(jump: s > d.RakeTell - 0.12f && player.Body.Grounded && s < d.RakeTell + 0.1f, hold: true));
            Try(EnemyActor.SeraphMove.Rake, 70f, "dashes through", s => Step(s < d.RakeTell + 0.3f ? 1f : 0f * MathF.Sign(gapTo()), dash: s > d.RakeTell - 0.05f && s < d.RakeTell + 0.05f));
            Try(EnemyActor.SeraphMove.Slam, 60f, "dashes away, jumps the wave", s => { if (s < d.SlamTell) Step(-1f, dash: s > 0.3f && s < 0.35f); else JumpWaves(); });
            Try(EnemyActor.SeraphMove.Rain, 120f, "stands in the gaps", s => { float to = seraph.Gap(player.Body.Feet.X) - player.Body.Feet.X; Step(MathF.Abs(to) > 3f ? MathF.Sign(to) : 0f); });
            Try(EnemyActor.SeraphMove.Devour, 220f, "dashes through", s => Step(s > d.DevourTell && gapTo() > 0f && gapTo() < 120f ? 1f : 0f, dash: s > d.DevourTell && gapTo() < 120f && gapTo() > 0f));
            Try(EnemyActor.SeraphMove.Devour, 220f, "jumps and pogoes", s =>
            {
                bool go = s > d.DevourTell && gapTo() < 175f && gapTo() > 0f;
                bool air = !player.Body.Grounded;
                Step(0f, jump: go && !air, hold: true, down: air, light: air && gapTo() < 95f && gapTo() > -60f && press);
            });
            float heading = 1f; // she stands in his way: he turns round in front of her
            Try(EnemyActor.SeraphMove.Hands, 150f, "keeps moving, jumps the last", s =>
            {
                if (s < 0.05f) heading = 1f;
                if (gapTo() < 60f) heading = -1f; else if (player.Body.Feet.X < left + 30f) heading = 1f;
                float last = d.HandsTell + 3f * d.HandsEvery;
                bool jump = s > last - 0.14f && s < last && player.Body.Grounded;
                Step(s > last - 0.2f ? 0f : heading, jump: jump, hold: true);
            });
            Try(EnemyActor.SeraphMove.Lights, 150f, "moves when the eyes open", s =>
            {
                float eyes = 0.95f + d.LightsScrape;
                if (s > eyes + 0.15f && s < eyes + d.LightsEyes + 0.2f) Step(-1f, dash: s > eyes + 0.3f && s < eyes + 0.36f);
                else JumpWaves();
            });

            // ---- her arm while she rakes: a blow that reaches only the arm counts, before the swing and while it is stuck
            foreach (bool stuck in new[] { false, true })
            {
                Meet(148f); Awake();
                her.Body.Feet = new Vector2(left + 248f, seraph.Floor); player.Body.Feet = new Vector2(left + 178f, seraph.Floor);
                her.Forced = EnemyActor.SeraphMove.Rake; int before = her.Health; bool only = true;
                for (int i = 0; i < 60 * 6 && (her.Act != EnemyActor.SeraphMove.Rake || stuck && !her.Open); i++) { player.Heal(99); Step(); }
                her.Forced = EnemyActor.SeraphMove.None;
                for (int i = 0; i < 28; i++)
                {
                    int way = her.Facing; // beyond the rest of her, within reach of the arm; before the swing it is high: in a jump
                    player.Body.Feet = her.Body.Feet + new Vector2(way * (stuck ? 160f : 130f), stuck ? 0f : -30f); player.Body.Velocity = Vector2.Zero; player.Heal(99);
                    if (player.Attack is { } a && a.HitboxAt(player.Body.Feet, player.Facing).Intersects(her.Hurtbox)) only = false;
                    Step(player.Facing == way ? -way : 0f, light: i == 4);
                }
                Say(before > her.Health && only, $"a blow on her arm {(stuck ? "stuck in the floor" : "before the swing")}: {before - her.Health} damage{(only ? "" : ", but it reached her body too")}");
            }

            // ---- the released soul draws her, longer with Binding Light, and her hands go for it too
            foreach (int stacks in new[] { 0, 1, 2 })
            {
                Meet(148f); Awake();
                for (int n = 0; n < stacks; n++) upgrades.Apply(upgrades.Find("binding_light"), player);
                her.Body.Feet = new Vector2(left + 200f, seraph.Floor);
                player.Body.Feet = new Vector2(left + 60f, seraph.Floor);
                her.Forced = EnemyActor.SeraphMove.Hands; for (int i = 0; i < 60 * 12 && her.Act != EnemyActor.SeraphMove.Hands; i++) Step();
                player.Soul.Release(new Vector2(left + 280f, seraph.Floor - 60f), 1); GameEvents.RaiseSoulReleased();
                float drawn = 0f, off = 0f; int aimed = 0;
                for (int i = 0; i < 60 * 5; i++)
                {
                    Step(); if (!her.Lured) continue;
                    drawn += dt;
                    foreach (float x in seraph.Aimed) { aimed++; off = MathF.Max(off, MathF.Abs(x - player.Soul.Position.X)); }
                }
                float want = player.Soul.Data.BossLureTime;
                Say(MathF.Abs(drawn - want) < 0.1f && want == 1.5f + stacks, $"Binding Light x{stacks}: the soul draws her for {drawn:0.0} s");
                Say(aimed > 0 && off < 30f, $"her hands go for the soul meanwhile ({aimed} looks, at most {off:0} px off)");
            }

            // ---- the whole fight: asleep until he comes, the room closes, breaks, opens again
            Meet(-152f);
            for (int i = 0; i < 120; i++) Step();
            Say(seraph.Sleeping && !her.CanBeHit, "she sleeps while he is outside");
            Say(ledges.All(l => Tile(l) != TileKind.Empty) && Tile(pit) == TileKind.Empty && Tile(doorL) == TileKind.Empty == !room.Keeps && Tile(doorR) == TileKind.Empty, "ledges, pit and doors as built");
            // next to her if she kneels on a sunken floor: it has to bring him up too
            bool sunken = room.StatueRow > room.Room[2];
            player.Body.Feet = sunken ? new Vector2(room.StatueX - 80f, room.StatueRow * 16f) : new Vector2(left + 148f, seraph.Floor);
            Step(); Step();
            Say(seraph.Current == SeraphFight.Stage.Waking && !her.CanBeHit, "she wakes when he comes in");
            for (int i = 0; i < 70; i++) Step();
            Say(Tile(pit) == TileKind.Solid && Tile(doorL) == TileKind.Solid && Tile(doorR) == TileKind.Solid && (room.Keeps || map.Get(doorL[0], 5) == TileKind.Solid) && holes.All(o => Tile(o) == TileKind.Solid), "pit filled, doors shut, no other way out");
            Say(player.Body.Grounded && player.Body.Feet.Y == seraph.Floor && her.Body.Feet.Y == seraph.Floor, "he and she stand on the level floor");
            Awake();
            Say(her.CanBeHit && ledges.All(l => Tile(l) == TileKind.Empty), "awake: the ledges are gone");
            if (chandelier != null) Say(Tile(chandelier) != TileKind.Empty, "the chandelier still hangs");
            // the walls of the broken room: jump beside one and press jump again at any moment before he is down
            foreach (int side in new[] { -1, 1 })
            foreach (var (how, push) in new[] { ("pushing into it", 1f), ("no direction", 0f), ("moving away", -1f) })
            {
                int tries = 0, kicks = 0; string missed = "";
                for (int again = 5; again <= 44; again++)
                {
                    player.Heal(99);
                    player.Body.Feet = new Vector2(side < 0 ? seraph.Left + 9f : seraph.Right - 9f, seraph.Floor); player.Body.Velocity = Vector2.Zero;
                    for (int i = 0; i < 25; i++) Step();
                    for (int i = 0; i < again; i++) Step(push < 0f && i < again - 3 ? side : side * push, jump: i == 0, hold: true);
                    if (player.Body.Grounded || seraph.Floor - player.Body.Feet.Y < 22f) continue; // that near the floor he jumps from the floor
                    tries++;
                    bool kicked = false;
                    for (int i = 0; i < 3; i++) { Step(side * push, jump: i == 0, hold: true); kicked |= player.KickedOff == side; }
                    if (kicked) kicks++; else missed += $" {again}";
                }
                Say(tries > 25 && kicks == tries, $"broken {(side < 0 ? "left" : "right")} wall, {how}: kicks off it {kicks} of {tries} times{(missed == "" ? "" : ", not at frames" + missed)}");
            }
            player.Body.Feet = sunken ? new Vector2(room.StatueX - 80f, seraph.Floor) : new Vector2(left + 148f, seraph.Floor); player.Body.Velocity = Vector2.Zero;
            for (int i = 0; i < 30; i++) Step();
            her.Forced = null;
            var seen = new System.Collections.Generic.Dictionary<string, int>();
            var was = EnemyActor.SeraphMove.None; float began2 = t, fellAt = 0f, darkest = 0f; bool twice = false; string before2 = "";
            for (int i = 0; i < 60 * 240 && seraph.Current != SeraphFight.Stage.Over; i++)
            {
                player.Heal(99);
                if (her.Act != was) { was = her.Act; if (was != EnemyActor.SeraphMove.None) { twice |= was.ToString() == before2; before2 = was.ToString(); seen[before2] = seen.GetValueOrDefault(before2) + 1; } }
                if (fellAt == 0f && (chandelier != null ? Tile(chandelier) == TileKind.Empty : her.Act == EnemyActor.SeraphMove.Scream)) fellAt = her.Health / (float)her.MaxHealth;
                darkest = MathF.Max(darkest, seraph.Dark);
                float to = MathF.Sign(gapTo());
                Step(her.Alive && (MathF.Abs(gapTo()) > 50f || player.Facing != to) ? to : 0f, light: press && her.Alive && MathF.Abs(gapTo()) < 62f);
            }
            Say(seraph.Current == SeraphFight.Stage.Over, $"a hero who can't die beats her in {t - began2:0} s: {string.Join(", ", seen.Select(s => $"{s.Key} {s.Value}"))}");
            Say(fellAt is > 0.3f and <= 0.5f, $"the chandelier fell at {fellAt:0%} of her health");
            Say(darkest > 0.99f, "the lights went out");
            Say(!twice, "never the same move twice in a row");
            Say(Tile(doorL) == TileKind.Empty == !room.Keeps && Tile(doorR) == TileKind.Empty == !room.Keeps && map.Get(doorL[0], 5) == TileKind.Empty && holes.All(o => Tile(o) == TileKind.Empty) && Tile(pit) == TileKind.Solid, room.Keeps ? "both doors stay blocked, the roof is open, the floor stays closed" : "doors open again, floor stays closed");
            Say(player.DoubleJump == room.Keeps, room.Keeps ? "he has the double jump" : "no double jump from her here");
            var buried = map.Markers.Where(m => m.Id is 'S' or 'E' && map.Get((int)(m.Feet.X / 16f), (int)((m.Feet.Y - 8f) / 16f)) == TileKind.Solid).Select(m => $"{m.Id} at {m.Feet.X / 16f:0},{m.Feet.Y / 16f:0}").ToList();
            Say(buried.Count == 0, $"nobody of the next waves would rise inside the new floor {string.Join("; ", buried)}");
            startWave = 1;
            StartRun();
            Say(ledges.All(l => Tile(l) != TileKind.Empty) && (chandelier == null || Tile(chandelier) != TileKind.Empty) && !player.DoubleJump && Tile(doorL) == TileKind.Empty && Tile(pit) == TileKind.Empty && seraph == null && soundDirector.BossMusic == null && lighting.Blackout == 0f, "a new run: everything stands again");
            log.AppendLine(wrong == 0 ? "ALL OK" : $"{wrong} WRONG");
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "seraph_test.txt"), log.ToString());
        }
    }
}
