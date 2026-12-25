using System;
using System.Collections.Generic;
using SoulRelease.Physics2D;
using SoulRelease.Presentation;
using Stride.Core.Mathematics;

namespace SoulRelease.Enemies
{
    /// <summary>What the Censer Nun does for the others (enemies.json "heal").</summary>
    public sealed class HealData
    {
        /// <summary>Everyone this near her (pixels, in every direction) heals, for as long as she lives.</summary>
        public float Radius { get; set; } = 150f;
        /// <summary>Part of its full health an enemy gets back each second...</summary>
        public float PerSecond { get; set; } = 0.1f;
        /// <summary>...but never less or more than this many health points a second (small ones would hardly heal, bosses far too much).</summary>
        public float Least { get; set; } = 0.5f;
        public float Most { get; set; } = 1.2f;
    }

    /// <summary>Whom the Bone Priest calls up, and how many at most (enemies.json "summon").</summary>
    public sealed class SummonData
    {
        /// <summary>One of these at random for each grave.</summary>
        public string[] Enemies { get; set; } = { "ghoul", "grave_crawler" };
        /// <summary>How often a calling brings one of these too (0-1), if none of them that he raised is alive.</summary>
        public string[] Rare { get; set; } = Array.Empty<string>();
        public float RareChance { get; set; }
        /// <summary>How many rise at once.</summary>
        public int Count { get; set; } = 2;
        /// <summary>He waits while this many of his are alive...</summary>
        public int MaxAlive { get; set; } = 3;
        /// <summary>...or this many enemies of any kind. There is no limit in all: he goes on until he is dead.</summary>
        public int MaxInFight { get; set; } = 9;
        /// <summary>Seconds his arms stay up while they climb out.</summary>
        public float Hold { get; set; } = 1.8f;
        /// <summary>Graves open this far from him [nearest, farthest], never this close to the hero.</summary>
        public float[] Distance { get; set; } = { 34f, 130f };
        public float ClearOfHero { get; set; } = 56f;
        /// <summary>After a calling he walks away from the hero for so many seconds, until he is this many pixels off.</summary>
        public float[] Retreat { get; set; } = { 4f, 210f };
    }

    /// <summary>The two who stay back and help the others: the Censer Nun ("healer") and the Bone Priest ("summoner").</summary>
    public sealed partial class EnemyActor
    {
        // ------------------------------------------------------------------ being healed

        private float healPerSecond;  // from the nun beside it, this frame (0 = none)
        private float healPart;       // healed so far of the next health point
        private float healGlow, healTime;
        private float healsTimer;     // nun: > 0 while somebody is in her reach
        /// <summary>Is a Censer Nun healing it right now?</summary>
        public bool Healing => healPerSecond > 0f;
        /// <summary>Health with the part of a point it has healed so far.</summary>
        public float HealthNow => MathF.Min(MaxHealth, MathF.Max(0, Health) + healPart);

        /// <summary>Drawings shared by all enemies: light on the healed, graves opening (enemies.json "effects"). Null in some tests.</summary>
        public Dictionary<string, SpriteSet> Effects { get; set; }

        /// <summary>
        /// Everyone near a living nun gets health back at a steady rate, hit or not. Two nuns don't heal faster than one,
        /// and they don't heal themselves or each other. Call once a frame.
        /// </summary>
        public static void HealNearby(List<EnemyActor> list, float dt)
        {
            if (dt <= 0f) return;
            foreach (var e in list) { e.healPerSecond = 0f; e.healsTimer -= dt; }
            foreach (var nun in list)
            {
                if (nun.Data.Heal is not { } h || !nun.Alive || nun.Current == State.Spawning) continue;
                foreach (var e in list)
                {
                    if (!CanHeal(e) || Vector2.Distance(e.Body.Box.Center, nun.Body.Box.Center) > h.Radius) continue;
                    e.healPerSecond = MathF.Max(e.healPerSecond, Math.Clamp(e.MaxHealth * h.PerSecond, h.Least, h.Most));
                    nun.healsTimer = 0.4f;
                }
            }
            foreach (var e in list)
            {
                e.healGlow = Math.Clamp(e.healGlow + (e.Healing ? dt : -dt) / 0.25f, 0f, 1f);
                e.healTime = e.healGlow > 0f ? e.healTime + dt : 0f;
                if (!e.Alive) continue;
                if (e.Health >= e.MaxHealth) { e.healPart = 0f; continue; }
                e.healPart += e.healPerSecond * dt;
                if (e.healPart >= 1f) { e.healPart -= 1f; e.Health++; }
            }
        }

        private static bool CanHeal(EnemyActor e) => e.Alive && e.Current != State.Spawning && e.Data.Heal == null && e.Data.Seraph == null && e.Data.Brain != "wallcrawler";

        /// <summary>The blue light on a healed enemy, half of it behind the body and half in front.</summary>
        private void DrawHealing(PixelRenderer r, string layer)
        {
            if (healGlow <= 0f || Effects == null) return;
            string size = Data.HealFx ?? (Body.Height < 28f ? "heal_low_wide" : Body.Width > 25f ? "heal_large" : "heal_medium");
            if (!Effects.TryGetValue(size, out var set) || !set.Has(layer)) return;
            var anim = set.Get(layer);
            byte a = (byte)(255 * healGlow);
            r.DrawSprite(anim, (int)(healTime * anim.Fps) % anim.Frames.Length, Body.Feet, anim.Facing, new Color(a, a, a, a));
        }

        // ------------------------------------------------------------------ the Censer Nun

        private bool fleeing, following;

        private float UpdateHealer(EnemyContext ctx, Target target, float dt)
        {
            var map = ctx.Map;
            if (!Body.Grounded) { Animator.Play(sprites.Get("idle")); return 0f; }
            bool knows = target.Valid && Notices(map, target, dt);
            float move = 0f;
            if (knows) move = KeepAway(map, target, float.MaxValue);
            if (move == 0f && !Lured)
            {
                // stays with the others: goes after the nearest one on her floor before it is out of her reach
                EnemyActor nearest = null; float best = float.MaxValue;
                if (ctx.Enemies != null)
                    foreach (var e in ctx.Enemies)
                    {
                        float d = Vector2.Distance(e.Body.Feet, Body.Feet);
                        if (e != this && CanHeal(e) && MathF.Abs(e.Body.Feet.Y - Body.Feet.Y) < 40f && d < best) { best = d; nearest = e; }
                    }
                following = nearest != null && best > Data.Heal.Radius * (following ? 0.5f : 0.8f);
                if (following)
                {
                    int dir = MathF.Sign(nearest.Body.Feet.X - Body.Feet.X);
                    // not past him: no nearer to the hero than she likes
                    bool intoHim = knows && MathF.Abs(target.Feet.X - Body.Feet.X) < Data.KeepDistance[0] + 40f && MathF.Sign(target.Feet.X - Body.Feet.X) == dir;
                    if (dir != 0 && !intoHim && Footing(map, dir)) { move = dir; Facing = dir; }
                }
                else if (healsTimer <= 0f && !knows) return Wander(map, dt);
            }

            string now = Animator.Current?.Name;
            if (move != 0f) Animator.Play(sprites.Get("walk"));
            else if (healsTimer > 0f)
            {
                // censer up, and it stays up while anyone is in reach
                if (now is not ("heal_start" or "heal_loop")) { Animator.Play(sprites.Get("heal_start"), restart: true); Game.GameEvents.RaiseBossSound("nun_heal", Body.Feet); }
                else if (now == "heal_start" && Animator.Finished) Animator.Play(sprites.Get("heal_loop"));
            }
            else if (now is "heal_start" or "heal_loop") Animator.Play(sprites.Get("heal_end"), restart: true);
            else if (now != "heal_end" || Animator.Finished) Animator.Play(sprites.Get("idle"));
            return move;
        }

        /// <summary>
        /// Walks away when the hero comes near and closer when he is farther than "far"; never over an edge. The soul draws them in.
        /// </summary>
        private float KeepAway(TileMap map, Target target, float far)
        {
            float dx = target.Feet.X - Body.Feet.X, gap = MathF.Abs(dx);
            int toward = dx < 0f ? -1 : 1;
            float move = 0f;
            if (target.IsSoul) move = gap > 24f ? toward : 0f;
            else
            {
                float near = retreatTimer > 0f ? Data.Summon.Retreat[1] : Data.KeepDistance[0] + (fleeing ? 40f : 0f);
                fleeing = gap < near && MathF.Abs(target.Feet.Y - Body.Feet.Y) < 90f;
                if (fleeing) move = -toward;
                else if (gap > far) move = toward;
            }
            if (move != 0f && !Footing(map, (int)move)) move = 0f; // cornered
            Facing = move != 0f ? (int)move : toward;
            return move;
        }

        // ------------------------------------------------------------------ the Bone Priest

        private int called;          // how many he has raised so far
        private float holdTimer;
        private float retreatTimer; // leaves the fight to those he has just raised

        /// <summary>The priest who raised it (null = came with the wave).</summary>
        public EnemyActor Master { get; private set; }

        private float UpdateSummoner(EnemyContext ctx, Target target, float dt)
        {
            retreatTimer -= dt;
            if (!Body.Grounded || !target.Valid) { Animator.Play(sprites.Get("idle")); return 0f; }
            if (!Notices(ctx.Map, target, dt)) return Wander(ctx.Map, dt);
            if (called == 0) attackCooldown = 0f; // the first time at once: he sees him, his hands go down

            if (attackCooldown <= 0f && !target.IsSoul && lostTimer <= 0f && MayCall(ctx) > 0 && Graves(ctx.Map, target.Feet, 1).Count > 0)
            {
                Facing = target.Feet.X < Body.Feet.X ? -1 : 1;
                StartAttack();
                return 0f;
            }
            float move = KeepAway(ctx.Map, target, Data.KeepDistance[1]);
            Animator.Play(sprites.Get(move != 0f ? "walk" : "idle"));
            return move;
        }

        /// <summary>How many he may call right now.</summary>
        private int MayCall(EnemyContext ctx)
        {
            var s = Data.Summon;
            int his = 0, all = 0;
            if (ctx.Enemies != null) foreach (var e in ctx.Enemies) if (e.Alive) { all++; if (e.Master == this) his++; }
            return Math.Min(s.Count, Math.Min(s.MaxAlive - his, s.MaxInFight - all));
        }

        /// <summary>Hands to the ground, arms up while the dead climb out, arms down. Hits don't stop him: only his death does.</summary>
        private void UpdateSummon(EnemyContext ctx, Target target, float dt)
        {
            string now = Animator.Current?.Name;
            if (now == "summon_loop")
            {
                holdTimer -= dt;
                if (holdTimer <= 0f) Animator.Play(sprites.Get("summon_end"), restart: true);
            }
            else if (now == "summon_end")
            {
                if (!Animator.Finished) return;
                Attack = null;
                attackCooldown = Data.AttackCooldown;
                retreatTimer = Data.Summon.Retreat[0];
                Current = State.Chase;
            }
            else
            {
                if (!fired && Animator.Frame >= Attack.Data.FireFrame)
                {
                    fired = true;
                    var s = Data.Summon;
                    bool rare = s.Rare.Length > 0 && Random.Shared.NextDouble() < s.RareChance;
                    if (rare && ctx.Enemies != null) foreach (var e in ctx.Enemies) if (e.Alive && e.Master == this && Array.IndexOf(s.Rare, e.Data.Id) >= 0) rare = false;
                    foreach (var at in Graves(ctx.Map, target.Feet, MayCall(ctx)))
                    {
                        called++;
                        var from = rare && BigGrave(ctx.Map, at) ? s.Rare : s.Enemies;
                        if (from == s.Rare) rare = false;
                        ctx.Summoned.Add((from[Random.Shared.Next(from.Length)], at, this));
                    }
                    Game.GameEvents.RaiseBossSound("grave_rise", Body.Feet);
                }
                if (Animator.Finished) { holdTimer = Data.Summon.Hold; Animator.Play(sprites.Get("summon_loop"), restart: true); }
            }
        }

        /// <summary>Solid stone with more room over it: for the tall ones, who also need some floor to walk on.</summary>
        private static bool BigGrave(TileMap map, Vector2 at)
        {
            int x = TileMap.ToTile(at.X), row = TileMap.ToTile(at.Y + 1f);
            for (int c = x - 2; c <= x + 2; c++)
            {
                if (map.Get(c, row) != TileKind.Solid) return false;
                for (int up = 1; up <= 4; up++) if (map.Get(c, row - up) is TileKind.Solid or TileKind.Acid) return false;
            }
            return true;
        }

        /// <summary>Places on his own floor where a grave can open: solid ground, headroom, not under the hero, apart from each other.</summary>
        private List<Vector2> Graves(TileMap map, Vector2 hero, int count)
        {
            var s = Data.Summon;
            var free = new List<Vector2>();
            int row = TileMap.ToTile(Body.Feet.Y + 1f);
            foreach (int dir in new[] { -1, 1 })
                for (int x = TileMap.ToTile(Body.Feet.X); Floor(x); x += dir)
                {
                    float at = x * TileMap.TileSize + TileMap.TileSize / 2f, off = MathF.Abs(at - Body.Feet.X);
                    if (off > s.Distance[1]) break;
                    if (off < s.Distance[0] || !Floor(x - 1) || !Floor(x + 1)) continue;
                    if (MathF.Abs(at - hero.X) < s.ClearOfHero && MathF.Abs(hero.Y - Body.Feet.Y) < 80f) continue;
                    free.Add(new Vector2(at, row * TileMap.TileSize));
                }
            var picked = new List<Vector2>();
            while (picked.Count < count && free.Count > 0)
            {
                var p = free[Random.Shared.Next(free.Count)];
                picked.Add(p);
                free.RemoveAll(f => MathF.Abs(f.X - p.X) < 44f);
            }
            return picked;

            bool Floor(int x)
            {
                if (map.Get(x, row) is not (TileKind.Solid or TileKind.OneWay)) return false;
                for (int up = 1; up <= 3; up++) if (map.Get(x, row - up) is TileKind.Solid or TileKind.Acid) return false;
                return true;
            }
        }

        // ------------------------------------------------------------------ climbing out of the ground

        private const int RiseLead = 5; // the ground glows for this many frames before anything shows
        private SpriteSet rise;         // while its grave is open: "back" and "front" light, "body" climbing out
        private float riseTime;
        private Vector2 riseAt;
        /// <summary>Climbing out of its grave: can't be hit, can't hurt.</summary>
        public bool Rising => rise != null && Current == State.Spawning;

        /// <summary>Raised by a priest: climbs out of the ground here instead of fading in, and knows where the hero is.</summary>
        public void RiseFromGrave(EnemyActor master, SpriteSet art, int facing)
        {
            Master = master;
            Facing = facing;
            if (art == null || !art.Has("body") || !art.Has("back") || !art.Has("front")) return;
            rise = art;
            riseTime = 0f;
            riseAt = Body.Feet;
            var body = art.Get("body");
            timer = (RiseLead + body.Frames.Length) / body.Fps;
        }

        private void DrawRise(PixelRenderer r, string layer)
        {
            if (rise == null) return;
            var anim = rise.Get(layer);
            int frame = (int)(riseTime * anim.Fps);
            if (layer == "body" && Data.RiseSelf)
            {
                // its own body, straight up through the floor
                float up = Math.Clamp((riseTime * anim.Fps - RiseLead) / (anim.Frames.Length - 4f), 0f, 1f);
                if (up > 0f) r.DrawSpriteRising(sprites.Get("idle"), 0, Body.Feet, Facing, Color.White, (1f - up * (2f - up)) * (Body.Height + 14f));
            }
            else if (layer == "body") { frame -= RiseLead; if (frame < 0) return; r.DrawSprite(anim, Math.Min(frame, anim.Frames.Length - 1), Body.Feet, Facing, Color.White); }
            else if (frame < anim.Frames.Length) r.DrawSprite(anim, frame, riseAt, anim.Facing, Color.White);
        }
    }
}
