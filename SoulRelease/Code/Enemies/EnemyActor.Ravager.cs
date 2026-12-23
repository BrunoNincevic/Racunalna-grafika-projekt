using System;
using SoulRelease.Data;
using SoulRelease.Physics2D;
using SoulRelease.Player;
using Stride.Core.Mathematics;

namespace SoulRelease.Enemies
{
    /// <summary>Numbers of the Ravager (enemies.json "ravager"). Its quick sweep is the ordinary "attack".</summary>
    public sealed class RavagerData
    {
        /// <summary>The slow overhead blow. Nothing makes it flinch while it swings this one.</summary>
        public AttackData Heavy { get; set; }
        public float HeavyRange { get; set; } = 54f;
        /// <summary>How often it picks the heavy blow when both would reach, and how often one follows a sweep (0-1).</summary>
        public float HeavyChance { get; set; } = 0.35f;
        public float FollowUp { get; set; } = 0.4f;
        /// <summary>Nearer than this it fights with its head; farther away it just runs at him.</summary>
        public float Engage { get; set; } = 170f;
        /// <summary>Distance it keeps while it looks for an opening, and the seconds it looks [least, most].</summary>
        public float Spacing { get; set; } = 84f;
        public float[] Wait { get; set; } = { 0.2f, 0.6f };
        /// <summary>Seconds it steps back after a swing [least, most].</summary>
        public float[] BackOff { get; set; } = { 0.3f, 0.7f };
        /// <summary>A hero swinging nearer than this makes it step back, and go for him as soon as the swing is over.</summary>
        public float Wary { get; set; } = 84f;
        /// <summary>His swing counts as over once he hasn't swung for this many seconds.</summary>
        public float Calm { get; set; } = 0.22f;
        /// <summary>A hero who keeps swinging for this many seconds in a row gets the heavy blow right through it, from this far away.</summary>
        public float Patience { get; set; } = 1.4f;
        public float PatienceRange { get; set; } = 88f;
        /// <summary>Speed of a step back, as a part of moveSpeed.</summary>
        public float Retreat { get; set; } = 0.8f;
        /// <summary>After this many hits in a row it leaps away (0 = never), at this speed.</summary>
        public int EvadeAfter { get; set; } = 2;
        public float EvadeSpeed { get; set; } = 240f;
    }

    /// <summary>
    /// The Ravager: the Shieldbearer's idea without a shield, and in more of a hurry. It runs the hero down, stops just out
    /// of his reach, backs away from his swings and strikes when they are over.
    /// </summary>
    public sealed partial class EnemyActor
    {
        private bool sawSwing;      // he swung at it, it is waiting for the end of that
        private float annoyed;      // how long he has kept swinging
        private int hitsInRow;
        private float sinceHit = 9f;
        private bool evading;

        /// <summary>In the middle of a heavy blow: hits hurt it but don't stop it.</summary>
        private bool Poised => Data.Ravager?.Heavy != null && Current == State.Attack && Attack?.Data == Data.Ravager.Heavy;

        private float UpdateRavager(EnemyContext ctx, Target target, float dt)
        {
            var v = Data.Ravager;
            var map = ctx.Map;
            var hero = ctx.Player;
            sinceHit += dt;
            if (!target.Valid) { Animator.Play(sprites.Get("idle")); return 0f; }
            if (!Body.Grounded) return UpdateChaser(ctx, target, dt); // on its way down from a ledge
            if (!Notices(map, target, dt)) { plan = Plan.Watch; planTimer = 0.15f; evading = false; return Wander(map, dt); }

            float dx = target.Feet.X - Body.Feet.X, gap = MathF.Abs(dx);
            int toward = dx < 0f ? -1 : 1;
            if (target.IsSoul || MathF.Abs(target.Feet.Y - Body.Feet.Y) >= 24f || gap > v.Engage || !InView(map, target.Center))
                return UpdateChaser(ctx, target, dt); // not in front of him yet: finds its way there

            navMove = null;
            wasGrounded = true;
            Facing = toward;
            planTimer -= dt;
            bool swings = hero.Current == PlayerController.State.Attack && gap < v.Wary;
            bool room = Footing(map, -toward);
            calm = swings ? 0f : calm + dt;
            bool flurry = calm < v.Calm;
            annoyed = hero.Current == PlayerController.State.Attack ? annoyed + dt : MathF.Max(0f, annoyed - dt * 0.4f);
            if (annoyed > v.Patience && attackCooldown <= 0f)
            {
                // he just keeps swinging: in, and the heavy blow right through it
                evading = false;
                if (gap <= v.PatienceRange) { annoyed = 0f; Strike(heavy: true); return 0f; }
                if (Footing(map, toward)) { Animator.Play(sprites.Get("run")); return toward; }
            }
            float move = 0f;

            if (evading)
            {
                // two hits taken: away from him in one leap
                if (planTimer <= 0f || !room) { evading = false; plan = Plan.Watch; planTimer = Between(v.Wait); }
                else { Body.Velocity.X = -toward * v.EvadeSpeed; Animator.Play(sprites.Get("walk")); return -toward * v.EvadeSpeed / Data.MoveSpeed; }
            }

            switch (plan)
            {
                case Plan.Watch:
                    if (flurry) { sawSwing = true; move = -toward * v.Retreat; }
                    else if (sawSwing) { sawSwing = false; GoIn(); }             // his swing is over: now
                    else if (gap < v.Spacing - 16f) move = -toward * v.Retreat;
                    else if (gap > v.Spacing + 24f) move = toward;
                    bool cornered = move == -toward * v.Retreat && !room;
                    if (cornered && attackCooldown <= 0f && gap <= Data.AttackRange) { Strike(heavy: true); return 0f; }
                    if (!flurry && planTimer <= 0f && attackCooldown <= 0f) GoIn();
                    break;

                case Plan.GoIn:
                    if (flurry && gap > Data.AttackRange * 0.7f) { plan = Plan.Watch; break; } // he is swinging again: not into that
                    if (gap <= Data.AttackRange && attackCooldown <= 0f)
                    {
                        Strike(gap <= v.HeavyRange && Random.Shared.NextDouble() < v.HeavyChance);
                        return 0f;
                    }
                    move = gap > Data.AttackRange * 0.7f ? toward : 0f;
                    if (planTimer <= 0f) { plan = Plan.Watch; planTimer = Between(v.Wait); }
                    break;

                case Plan.BackOff:
                    move = -toward * v.Retreat;
                    if (planTimer <= 0f || gap >= v.Spacing + 20f || !room) { plan = Plan.Watch; planTimer = Between(v.Wait); }
                    break;
            }
            if (move != 0f && !Footing(map, MathF.Sign(move))) move = 0f;
            Animator.Play(sprites.Get(move == 0f ? "idle" : MathF.Abs(move) < 0.9f && sprites.Has("walk") ? "walk" : "run"));
            return move;

            void GoIn() { plan = Plan.GoIn; planTimer = 1.6f; }
            void Strike(bool heavy) => StartAttack(heavy && v.Heavy != null ? v.Heavy : Data.Attack);
        }

        /// <summary>Its swing is over: sometimes the heavy blow comes right after a sweep, otherwise it steps back.</summary>
        private void RavagerSwung(AttackData swing, Target target)
        {
            var v = Data.Ravager;
            float dx = target.Feet.X - Body.Feet.X;
            if (swing == Data.Attack && v.Heavy != null && target.Valid && MathF.Abs(dx) <= v.HeavyRange && MathF.Abs(target.Feet.Y - Body.Feet.Y) < 40f && Random.Shared.NextDouble() < v.FollowUp)
            {
                Facing = dx < 0f ? -1 : 1;
                StartAttack(v.Heavy);
                return;
            }
            plan = Plan.BackOff;
            planTimer = Between(v.BackOff);
        }

        /// <summary>Counts hits that come quickly one after another; too many and it gets out of there (see UpdateRavager).</summary>
        private void RavagerHit()
        {
            hitsInRow = sinceHit < 1.2f ? hitsInRow + 1 : 1;
            sinceHit = 0f;
            if (Data.Ravager.EvadeAfter <= 0 || hitsInRow < Data.Ravager.EvadeAfter) return;
            hitsInRow = 0;
            evading = true;
            planTimer = 0.3f;
        }

        /// <summary>Floor to step on that way, no wall, and nobody in the way.</summary>
        private bool Footing(TileMap map, int dir) => !EdgeAhead(map, dir, 4f) && !WallAhead(map, dir, 3f) && !Near(dir);
    }
}
