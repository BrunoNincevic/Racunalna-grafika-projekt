using System;
using SoulRelease.Game;
using Stride.Core.Mathematics;

namespace SoulRelease.Enemies
{
    /// <summary>How a Wraith vanishes after its swoop (enemies.json "veil").</summary>
    public sealed class VeilData
    {
        /// <summary>Seconds it stays invisible, and the seconds it takes to fade.</summary>
        public float Time { get; set; } = 1.7f;
        public float Fade { get; set; } = 0.3f;
        /// <summary>Seconds you see it again before it may swoop.</summary>
        public float Ready { get; set; } = 0.8f;
        public float Speed { get; set; } = 210f;
        /// <summary>Where it goes: this far to either side of the hero and this high over him [least, most].</summary>
        public float[] Side { get; set; } = { 80f, 130f };
        public float[] Up { get; set; } = { 30f, 90f };
        /// <summary>It never drifts nearer to him than this while nobody sees it.</summary>
        public float Clear { get; set; } = 62f;
    }

    /// <summary>How a Wraith darts out of the way (enemies.json "dodge").</summary>
    public sealed class DodgeData
    {
        /// <summary>How often (0-1), and seconds between two times.</summary>
        public float Chance { get; set; } = 0.65f;
        public float Rest { get; set; } = 1.3f;
        public float Speed { get; set; } = 280f;
        public float Time { get; set; } = 0.18f;
        /// <summary>It minds a swing begun this near to it, and a cutting dash begun this near (px).</summary>
        public float Swing { get; set; } = 105f;
        public float Dash { get; set; } = 120f;
    }

    /// <summary>
    /// The Wraith after a swoop: fades out, drifts to another side of the hero by a way round him, and fades in there.
    /// Unseen it can't hurt anyone, but a blow that finds it still lands and tears it back into sight.
    /// </summary>
    public sealed partial class EnemyActor
    {
        private float veilTimer, veil; // time left unseen; 0 = in full sight .. 1 = gone
        private Vector2 veilSpot;      // from the hero's middle

        /// <summary>0-1: how much of it can be seen.</summary>
        public float Seen => 1f - veil;

        private Vector2 smokeAt;   // where it left the last puff
        private bool smoking;

        /// <summary>The blue smoke behind it while it can be seen; it goes when it does (Combat/Smoke.cs).</summary>
        private void LeaveSmoke(EnemyContext ctx, float dt)
        {
            if (Data.Trail == null || ctx.Projectiles == null) return;
            var at = Body.Box.Center + new Vector2(0f, Body.Height * 0.2f);
            bool smokes = Current is State.Chase or State.Attack or State.Hurt && veilTimer <= 0f && veil <= 0.05f; // a blow doesn't blow it away
            if (!smokes || !smoking)
            {
                if (smoking) ctx.Projectiles.Smoke.Vanish(this);
                smoking = smokes; smokeAt = at;
                return;
            }
            var way = at - smokeAt;
            float far = way.Length(), every = Data.Trail.Every;
            if (Body.Velocity.Length() < 30f) { if (far > every) smokeAt = at; return; } // hovering in one place leaves none
            for (; far >= every; far -= every)
            {
                smokeAt += way / way.Length() * every;
                ctx.Projectiles.Smoke.Add(smokeAt, Data.Trail, this);
            }
        }

        private float dodgeTime;   // seconds left of its leap aside
        private Vector2 dodgeWay;
        private bool dodgedDash;   // it has made up its mind about this dash
        /// <summary>For tests: how often it has leapt aside.</summary>
        public int Dodged { get; private set; }

        /// <summary>He swings at it, or comes at it with a dash that cuts: it darts out of the way, but not every time.</summary>
        private bool Dodges(EnemyContext ctx, float dt)
        {
            var d = Data.Dodge;
            if (d == null) return false;
            var hero = ctx.Player;
            dodgeRest -= dt;
            if (dodgeTime > 0f)
            {
                dodgeTime -= dt;
                Body.Velocity = dodgeWay * d.Speed * (dodgeTime > 0f ? 1f : 0.15f); // and stops there: it doesn't sail on across the map
                Facing = hero.Body.Feet.X < Body.Feet.X ? -1 : 1;
                return true;
            }
            var off = Body.Box.Center - hero.Body.Box.Center;
            bool fresh = hero.Current == Player.PlayerController.State.Attack && hero.Attack != null && hero.Attack != lastSwing;
            lastSwing = hero.Attack;
            bool dash = hero.DashCuts && !dodgedDash;
            dodgedDash = hero.DashCuts;
            bool ahead = off.X * hero.Facing > -14f;
            bool danger = fresh && ahead && off.Length() < d.Swing || dash && ahead && MathF.Abs(off.X) < d.Dash && MathF.Abs(off.Y) < 60f;
            if (!danger || dodgeRest > 0f || Random.Shared.NextDouble() >= d.Chance) return false;
            float side = off.X < 0f ? -1f : 1f;
            // from a sword backwards and up, from a dash up over him
            dodgeWay = dash ? new Vector2(side * 0.25f, -1f) : new Vector2(side, -0.45f);
            var inside = ctx.Map.Interior;
            if (Body.Feet.X + side * 60f < inside.Left || Body.Feet.X + side * 60f > inside.Right) dodgeWay = new Vector2(0f, -1f); // the end of the map: up
            dodgeWay.Normalize();
            dodgeTime = d.Time; dodgeRest = d.Rest;
            Dodged++;
            return true;
        }

        private void Vanish()
        {
            var v = Data.Veil;
            veilTimer = v.Time;
            veilSpot = new Vector2(Between(v.Side) * (Random.Shared.Next(2) * 2 - 1), -Between(v.Up));
            GameEvents.RaiseBossSound("wraith_vanish", Body.Feet);
        }

        private void UpdateVeil(float dt)
        {
            if (Data.Veil == null) return;
            if (Current is not (State.Chase or State.Attack)) veilTimer = 0f;
            bool was = veilTimer > 0f;
            veilTimer -= dt;
            if (was && veilTimer <= 0f) attackCooldown = MathF.Max(attackCooldown, Data.Veil.Ready);
            veil = Current == State.Dead ? 0f : Math.Clamp(veil + (veilTimer > 0f ? dt : -dt) / Data.Veil.Fade, 0f, 1f);
        }

        /// <summary>Unseen: to its new spot, in a bow over the hero if he is in between.</summary>
        private void DriftUnseen(Vector2 hero, float dt)
        {
            var v = Data.Veil;
            var me = Body.Box.Center;
            var to = hero + veilSpot;
            bool across = (me.X - hero.X) * veilSpot.X < 0f;
            if (across) to = MathF.Abs(me.X - hero.X) < v.Clear + 10f && me.Y > hero.Y - v.Clear ? new Vector2(hero.X + MathF.Sign(me.X - hero.X) * (v.Clear + 30f), hero.Y - v.Clear - 40f)
                : new Vector2(to.X, hero.Y - v.Clear - 40f);
            var way = to - me;
            float far = way.Length();
            var go = far > 1f ? way / far * v.Speed * MathF.Min(1f, far / 30f) : Vector2.Zero;
            var off = me - hero;
            float near = off.Length();
            if (near < v.Clear + 20f)
            {
                // never through him: whatever part of the way leads to him is turned away
                off = near > 1f ? off / near : new Vector2(0f, -1f);
                go -= off * MathF.Min(0f, Vector2.Dot(go, off));
                if (near < v.Clear) go += off * v.Speed * 0.8f;
            }
            Body.Velocity = Approach(Body.Velocity, go, Data.Accel * 3f * dt);
            Facing = hero.X < me.X ? -1 : 1;
        }
    }
}
