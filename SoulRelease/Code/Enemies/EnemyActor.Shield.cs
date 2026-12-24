using System;
using SoulRelease.Combat;
using SoulRelease.Data;
using SoulRelease.Game;
using SoulRelease.Physics2D;
using SoulRelease.Player;
using Stride.Core.Mathematics;

namespace SoulRelease.Enemies
{
    /// <summary>
    /// The Shieldbearer. Until it sees the hero it wanders with its guard lowered. Then the shield goes up and it plays
    /// for time: keeps its distance, watches, steps in, strikes, steps back. While it swings, and for a moment after,
    /// the shield is out of the way (enemies.json "shield").
    /// </summary>
    public sealed partial class EnemyActor
    {
        private enum Plan { Watch, GoIn, BackOff }

        private Plan plan = Plan.Watch;
        private float planTimer = 0.6f;
        private float openTimer;    // the guard is still down after a swing
        private float blockTimer;   // braced behind the shield, a blow just hit it
        private float sinceBlock;   // seconds since the last one
        private int blocks;         // blows caught in a row
        private bool guardUp;
        private float lowerTimer;   // letting the shield sink again
        private float calm;         // seconds since the hero last swung near it

        /// <summary>For tests and drawing: is the shield up and would it stop a blow from the front?</summary>
        public bool Guarded => Data.Shield != null && Current is State.Chase or State.Hurt && openTimer <= 0f;
        public string PlanDebug => $"{plan} {(guardUp ? "up" : "down")}{(openTimer > 0f ? " OPEN" : "")}";

        public bool TryBlock(in HitInfo hit, AttackData attack)
        {
            if (Data.Shield == null || hit.Attacker is not PlayerController hero) return false;
            var feet = hero.Body.Feet;
            bool dash = attack.Id == hero.Data.DashAttack;
            bool pogo = attack.Pogo > 0f && feet.Y < Hurtbox.Center.Y;  // stabbed from above
            bool below = feet.Y > Body.Feet.Y + 36f;     // from right underneath, not just from a lower step
            bool swinging = Current == State.Attack && Animator.Frame >= Data.Shield.OpenFrame && Animator.Frame <= Data.Shield.OpenTo;
            if (dash || pogo || below || swinging || openTimer > 0f) return false;

            // Up with the shield, whatever it was doing, and turned to the blow
            Alert(); calls = true;
            Attack = null;
            Current = State.Chase;
            guardUp = true;
            Facing = feet.X < Body.Feet.X ? -1 : 1;
            blocks = sinceBlock < 1.2f ? blocks + 1 : 1;
            sinceBlock = 0f;
            calm = 0f;
            blockTimer = 0.3f;
            Body.Velocity.X = -Facing * 35f * attack.Damage;
            Animator.Play(sprites.Get(sprites.Has("block") ? "block" : "idle"), restart: true);
            if (Data.Shield.CounterAfter > 0 && blocks >= Data.Shield.CounterAfter) { plan = Plan.GoIn; planTimer = 2f; attackCooldown = 0f; blocks = 0; }
            return true;
        }

        private static float Between(float[] range) => range[0] + (range[1] - range[0]) * (float)Random.Shared.NextDouble();

        /// <summary>The swing is over: the guard stays down a moment, then it steps back.</summary>
        private void SwingDone()
        {
            openTimer = Data.Shield.Recover;
            guardUp = false;
            plan = Plan.BackOff;
            planTimer = openTimer + Between(Data.Shield.BackOff);
        }

        private void LowerGuard()
        {
            if (!guardUp) return;
            guardUp = false;
            if (!sprites.Has("lower")) return;
            lowerTimer = 0.3f;
            Animator.Play(sprites.Get("lower"), restart: true);
        }

        private float UpdateShieldbearer(EnemyContext ctx, Target target, PlayerController hero, float dt)
        {
            var map = ctx.Map;
            var s = Data.Shield;
            sinceBlock += dt;
            // While he keeps swinging at it, it stays behind the shield and waits: no answering blow into a flurry
            calm += dt;
            if (hero != null && hero.Current == PlayerController.State.Attack && MathF.Abs(hero.Body.Feet.X - Body.Feet.X) < 110f) calm = 0f;
            bool quiet = calm >= s.Calm;
            blockTimer -= dt;
            if (!Body.Grounded && navMove != null) return UpdateChaser(ctx, target, dt); // on its way down to him
            if (!Body.Grounded) { Animator.Play(sprites.Get("idle")); return 0f; }
            if (!target.Valid) { guardUp = false; Animator.Play(sprites.Get("idle")); return 0f; }

            if (openTimer > 0f)
            {
                // Sword still low, shield still at its side: this is the moment to hit it
                guardUp = false;
                Animator.Play(sprites.Get(sprites.Has("recover") ? "recover" : "idle"));
                return 0f;
            }
            if (blockTimer > 0f) return 0f;
            lowerTimer -= dt;

            if (!Notices(map, target, dt))
            {
                LowerGuard();
                plan = Plan.Watch;
                planTimer = 0.3f;
                return lowerTimer > 0f ? 0f : Wander(map, dt);
            }

            float dx = target.Feet.X - Body.Feet.X, gap = MathF.Abs(dx);
            int toward = dx < 0f ? -1 : 1;
            bool sameLevel = MathF.Abs(target.Feet.Y - Body.Feet.Y) < 30f;
            if (target.Feet.Y - Body.Feet.Y >= 30f)
            {
                // he is below: down after him, over the edge or through the wood
                LowerGuard();
                plan = Plan.Watch;
                planTimer = 0.3f;
                return lowerTimer > 0f ? 0f : UpdateChaser(ctx, target, dt);
            }
            navMove = null;
            wasGrounded = true;
            Facing = toward; // it never turns its back on him

            // Guard: up as soon as he is near, down again when he is well away
            if (!guardUp && gap < s.RaiseRange)
            {
                guardUp = true;
                if (sprites.Has("raise")) Animator.Play(sprites.Get("raise"), restart: true);
            }
            else if (guardUp && gap > s.RaiseRange * 1.25f) LowerGuard();
            if (lowerTimer > 0f && !guardUp) return 0f;
            if (guardUp && Animator.Current?.Name == "raise" && !Animator.Finished) return 0f;

            planTimer -= dt;
            if (target.IsSoul && plan != Plan.GoIn) { plan = Plan.GoIn; planTimer = 2.2f; } // the soul doesn't strike back: nothing to wait for
            float move = 0f;
            switch (plan)
            {
                case Plan.Watch:
                    // Holds its distance: a step back when he comes close, a step after him when he leaves
                    if (gap < s.Spacing - 14f) move = -toward * s.Retreat;
                    else if (gap > s.Spacing + 22f) move = toward * s.Advance;
                    bool cornered = move == -toward && !Room(map, -toward);
                    if (sameLevel && quiet && attackCooldown <= 0f && (planTimer <= 0f || cornered)) { plan = Plan.GoIn; planTimer = 2.2f; }
                    break;

                case Plan.GoIn:
                    if (sameLevel && quiet && gap <= Data.AttackRange && attackCooldown <= 0f && InView(map, target.Center))
                    {
                        StartAttack();
                        return 0f;
                    }
                    move = gap > Data.AttackRange * 0.8f && quiet ? toward * s.Advance : 0f;
                    if (planTimer <= 0f || !sameLevel) { plan = Plan.Watch; planTimer = Between(s.Wait); }
                    break;

                case Plan.BackOff:
                    if (gap < s.Spacing + 30f) move = -toward * s.Retreat;
                    if (planTimer <= 0f || gap >= s.Spacing + 30f || !Room(map, -toward)) { plan = Plan.Watch; planTimer = Between(s.Wait); }
                    break;
            }
            if (move != 0f && (!Room(map, MathF.Sign(move)) || Near(MathF.Sign(move)))) move = 0f;

            string still = guardUp && sprites.Has("guard") ? "guard" : "idle", walk = guardUp && sprites.Has("guard_walk") ? "guard_walk" : "walk";
            Animator.Play(sprites.Get(move != 0f && sprites.Has(walk) ? walk : still));
            return move;
        }

        /// <summary>Floor to step on that way (stone or wood), and no wall.</summary>
        private bool Room(TileMap map, int dir)
        {
            int tx = TileMap.ToTile(Body.Feet.X + dir * (Body.Width * 0.5f + 4f)), ty = TileMap.ToTile(Body.Feet.Y + 1f);
            return map.Get(tx, ty) is TileKind.Solid or TileKind.OneWay && !WallAhead(map, dir, 3f);
        }
    }
}
