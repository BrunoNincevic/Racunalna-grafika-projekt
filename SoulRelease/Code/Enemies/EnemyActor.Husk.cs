using System;
using System.Collections.Generic;
using SoulRelease.Combat;
using SoulRelease.Data;
using SoulRelease.Game;
using SoulRelease.Physics2D;
using SoulRelease.Presentation;
using Stride.Core.Mathematics;

namespace SoulRelease.Enemies
{
    /// <summary>One special move of a Husk (enemies.json "husk").</summary>
    public sealed class HuskMove
    {
        public AttackData Blow { get; set; }
        /// <summary>Used when the hero is this far away sideways [least, most].</summary>
        public float[] Range { get; set; } = { 60f, 220f };
        /// <summary>How often it is picked, against the others that would do (1 = as often).</summary>
        public float Weight { get; set; } = 1f;
        /// <summary>Seconds of warning before it comes (charge, leap).</summary>
        public float WindUp { get; set; } = 0.5f;
        /// <summary>Charge: how fast and for how long at most. Leap: the speed upwards.</summary>
        public float Speed { get; set; } = 250f;
        public float Time { get; set; } = 1.3f;
        /// <summary>Seconds it needs afterwards: the moment to hit it.</summary>
        public float Rest { get; set; } = 0.6f;
        /// <summary>Quake, leap: waves along the floor, 1 = forward only, 2 = both ways.</summary>
        public int Waves { get; set; }
        /// <summary>Roar: how many stones fall. One is always meant for him.</summary>
        public int Stones { get; set; }
    }

    /// <summary>The Husks' moves besides the plain slam. A move that is not in the file is not in the repertoire.</summary>
    public sealed class HuskData
    {
        /// <summary>Seconds between two moves [least, most].</summary>
        public float[] Every { get; set; } = { 3f, 4.5f };
        public HuskMove Quake { get; set; }
        public HuskMove Charge { get; set; }
        public HuskMove Leap { get; set; }
        public HuskMove Roar { get; set; }
        public float WaveSpeed { get; set; } = 170f;
        public float WaveHeight { get; set; } = 16f;
        public float WaveReach { get; set; } = 180f;
        /// <summary>Rage: from this part of its health on, moves come sooner (times RageEvery) and the plain slam sends waves too. 0 = never.</summary>
        public float RageAt { get; set; }
        public float RageEvery { get; set; } = 0.65f;
        /// <summary>Seconds between the trickle of dust and the stone.</summary>
        public float StoneWarning { get; set; } = 0.75f;
    }

    /// <summary>
    /// The Husks: Husk Brute (one long blow that breaks the floor open towards the hero) and Gormaul, who also roars
    /// stones down from above, on platforms as well. Only his second shape, the Unchained, charges, leaps and gets angry.
    /// </summary>
    public sealed partial class EnemyActor
    {
        private HuskMove huskMove, lastHuskMove;
        private float huskTimer = 1.5f, huskTime;
        private int huskPhase;
        private bool raging;

        /// <summary>For tests and the HUD: the move it is making, or null.</summary>
        public string HuskMoveName => huskMove == null || Current != State.Attack ? null
            : huskMove == Data.Husk.Quake ? "quake" : huskMove == Data.Husk.Charge ? "charge" : huskMove == Data.Husk.Leap ? "leap" : "roar";

        /// <summary>Would its plain blow land on the hero where he is now, on a step or in the air too, not only on its own floor?</summary>
        private bool BlowReaches(EnemyContext ctx, Target target)
        {
            if (target.IsSoul || Data.Attack?.Hitbox == null) return false;
            var hero = ctx.Player.Hurtbox;
            var blow = Aabb.FromFeet(Body.Feet, Data.Attack.Hitbox, target.Feet.X < Body.Feet.X ? -1 : 1);
            return blow.Intersects(hero) && AttackInstance.Reaches(ctx.Map, Body.Box, blow, hero);
        }

        /// <summary>Starts one of its moves if it is time and one fits where the hero is.</summary>
        private bool BeginHuskMove(EnemyContext ctx, Target target, float dt)
        {
            var h = Data.Husk;
            huskTimer -= dt;
            if (!raging && h.RageAt > 0f && Health <= MaxHealth * h.RageAt)
            {
                raging = true;
                if (h.Roar != null && RoarFits(ctx, target)) { StartHusk(h.Roar, target); return true; }
            }
            if (huskTimer > 0f) return false;

            float gap = MathF.Abs(target.Feet.X - Body.Feet.X);
            bool level = MathF.Abs(target.Feet.Y - Body.Feet.Y) < 24f && InView(ctx.Map, target.Center);
            var fits = new List<HuskMove>(4);
            float total = 0f;
            void Add(HuskMove m, bool ok) { if (m != null && ok && gap >= m.Range[0] && gap <= m.Range[1]) { fits.Add(m); total += Chance(m); } }
            // hardly ever the same one twice; out of his reach stones are all there is
            float Chance(HuskMove m) => m.Weight * (m == lastHuskMove ? 0.15f : 1f);
            Add(h.Quake, level);
            Add(h.Charge, level);
            Add(h.Leap, level && LeapSpot(ctx.Map, target.Feet.X) != null);
            Add(h.Roar, RoarFits(ctx, target));
            if (fits.Count == 0) return false;
            float pick = (float)Random.Shared.NextDouble() * total;
            var move = fits[^1];
            foreach (var m in fits) { if ((pick -= Chance(m)) <= 0f) { move = m; break; } }
            StartHusk(move, target);
            return true;
        }

        /// <summary>His roar shakes only his own arena: both of them have to be in it (someone on his way there gets no stone on the head).</summary>
        private bool RoarFits(EnemyContext ctx, Target target) => ctx.Projectiles == null || ctx.Projectiles.Tremors.InArena(Body.Feet) && ctx.Projectiles.Tremors.InArena(target.Feet);

        private void StartHusk(HuskMove move, Target target)
        {
            Facing = target.Feet.X < Body.Feet.X ? -1 : 1;
            navMove = null;
            StartAttack(move.Blow);
            huskMove = lastHuskMove = move;
            huskPhase = 0; huskTime = 0f;
            huskTimer = Between(Data.Husk.Every) * (raging ? Data.Husk.RageEvery : 1f);
        }

        /// <summary>Where he comes down to hit someone standing at x: there, or a little nearer when that is close to a wall or an edge.</summary>
        private float? LeapSpot(TileMap map, float x)
        {
            int back = x < Body.Feet.X ? 1 : -1;
            for (float off = 0f; off <= 48f && off < MathF.Abs(Body.Feet.X - x); off += 6f)
                if (LandsWell(map, x + back * off)) return x + back * off;
            return null;
        }

        /// <summary>Floor for all of him at that spot on this level, and nothing in the way.</summary>
        private bool LandsWell(TileMap map, float x)
        {
            if (map.StoneBetween(Body.Box.Center, new Vector2(x, Body.Box.Center.Y))) return false;
            int row = TileMap.ToTile(Body.Feet.Y + 1f);
            float half = Body.Width * 0.5f;
            for (int tx = TileMap.ToTile(x - half); tx <= TileMap.ToTile(x + half); tx++)
                if (map.Get(tx, row) is TileKind.Empty or TileKind.Acid || map.Get(tx, row - 1) == TileKind.Solid) return false;
            return true;
        }

        private void Quake(EnemyContext ctx, int waves, float ahead)
        {
            var h = Data.Husk;
            void Send(int dir) => ctx.Projectiles?.Tremors.Send(Body.Feet + new Vector2(dir * ahead, 0f), dir, h.WaveSpeed, h.WaveHeight, h.WaveReach, this);
            if (waves >= 1) Send(Facing);
            if (waves >= 2) Send(-Facing);
            if (waves > 0) GameEvents.RaiseBossSound("quake", Body.Feet);
        }

        /// <summary>The first live frame of any of its blows.</summary>
        private void HuskBlow(EnemyContext ctx, Target target)
        {
            var h = Data.Husk;
            if (huskMove == null) { if (raging && Body.Grounded) Quake(ctx, 2, 40f); }
            else if (huskMove == h.Quake) Quake(ctx, huskMove.Waves, Data.Attack.Hitbox.W * 0.7f);
            else if (huskMove == h.Roar)
            {
                ScreenShake.Add(5f);
                float height = target.Feet.Y - 4f;
                ctx.Projectiles?.Tremors.Drop(ctx.Map, target.Feet.X, height, h.StoneWarning, this);
                for (int i = 1, side = Random.Shared.Next(2) * 2 - 1; i < huskMove.Stones; i++, side = -side)
                    ctx.Projectiles?.Tremors.Drop(ctx.Map, target.Feet.X + side * ((i + 1) / 2 * 46f + Random.Shared.Next(-8, 9)), height, h.StoneWarning + i * 0.13f, this);
            }
        }

        /// <summary>Charge and leap: they are more than one animation. (Quake and roar run like any other blow.)</summary>
        private void UpdateHuskMove(EnemyContext ctx, Target target, float dt)
        {
            var m = huskMove;
            huskTime += dt;
            if (m == Data.Husk.Charge) UpdateCharge(ctx, m, target, dt);
            else UpdateLeap(ctx, m, target);
        }

        private void Phase(int next) { huskPhase = next; huskTime = 0f; }

        private void EndHusk()
        {
            Attack = null; huskMove = null;
            attackCooldown = Data.AttackCooldown * 0.5f;
            Current = State.Chase;
        }

        /// <summary>Holds one drawing of an animation.</summary>
        private void Hold(string anim, float frame)
        {
            var a = sprites.Get(anim);
            Animator.Hold(a, Math.Clamp((int)frame, 0, a.Frames.Length - 1));
        }

        private void UpdateCharge(EnemyContext ctx, HuskMove m, Target target, float dt)
        {
            var hero = ctx.Player;
            switch (huskPhase)
            {
                case 0: // head down, scraping the floor
                    Hold("roar", huskTime / m.WindUp * 2f);
                    Body.Velocity.X = 0f;
                    if (huskTime < m.WindUp) return;
                    Phase(1);
                    GameEvents.RaiseBossSound("quake", Body.Feet);
                    return;
                case 1:
                    Animator.Play(sprites.Get("walk"));
                    Animator.Update(dt * 1.4f); // the same steps, much quicker
                    float past = (Body.Feet.X - target.Feet.X) * Facing;
                    if (WallAhead(ctx.Map, Facing, 3f))
                    {
                        // into the wall: stones come loose, and he has to shake it off
                        Body.Velocity.X = 0f;
                        SlamAt = Body.Feet + new Vector2(Facing * Body.Width * 0.5f, 0f);
                        ScreenShake.Add(7f);
                        GameEvents.RaiseBossSound("gormaul_knock", Body.Feet);
                        for (int i = 0; i < 2; i++) ctx.Projectiles?.Tremors.Drop(ctx.Map, Body.Feet.X - Facing * (44f + i * 46f), Body.Feet.Y - 4f, 0.35f + i * 0.2f, this);
                        Phase(2);
                        return;
                    }
                    if (huskTime > m.Time || past > 70f || !Body.Grounded || EdgeAhead(ctx.Map, Facing, 14f) || AcidAhead(ctx.Map, Facing, 14f)) { if (Body.Grounded) Body.Velocity.X = 0f; Phase(3); return; }
                    Body.Velocity.X = Facing * m.Speed;
                    Attack.Resolve(Body.Feet, Facing, new IHittable[] { hero });
                    return;
                case 2: // dazed, bent over
                    Hold("attack", 8f + huskTime / m.Rest * 4f);
                    if (huskTime >= m.Rest) EndHusk();
                    return;
                default: // pulls up short
                    Hold("idle", huskTime * 7f);
                    if (huskTime >= 0.35f) EndHusk();
                    return;
            }
        }

        private void UpdateLeap(EnemyContext ctx, HuskMove m, Target target)
        {
            switch (huskPhase)
            {
                case 0: // crouches
                    Hold("roar", huskTime / m.WindUp * 2f);
                    Body.Velocity.X = 0f;
                    if (huskTime < m.WindUp) return;
                    // to where the hero is now: he has the time of the flight to get away
                    float dx = (LeapSpot(ctx.Map, target.Feet.X) ?? Body.Feet.X) - Body.Feet.X, air = 2f * m.Speed / Data.Gravity;
                    if (!Body.Grounded) dx = 0f;
                    if (dx != 0f) Facing = dx < 0f ? -1 : 1;
                    Body.Velocity = new Vector2(Math.Clamp(dx / air, -m.Range[1] * 1.15f / air, m.Range[1] * 1.15f / air), -m.Speed);
                    GameEvents.RaiseBossSound("enemy_swing", Body.Feet);
                    Phase(1);
                    return;
                case 1:
                    Hold("attack", Body.Velocity.Y < 0f ? 4f : 6f);
                    if (huskTime < 0.1f || !Body.Grounded) return;
                    Body.Velocity.X = 0f;
                    SlamAt = Body.Feet;
                    ScreenShake.Add(6f);
                    GameEvents.RaiseBossSound("boss_slam", Body.Feet);
                    Quake(ctx, m.Waves, 34f);
                    Phase(2);
                    return;
                default:
                    if (huskTime < 0.12f) Attack.Resolve(Body.Feet, Facing, new IHittable[] { ctx.Player });
                    Hold("attack", 7f + huskTime / m.Rest * 6f);
                    if (huskTime >= m.Rest) EndHusk();
                    return;
            }
        }
    }
}
