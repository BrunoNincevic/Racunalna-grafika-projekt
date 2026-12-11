using System;
using System.Collections.Generic;
using SoulRelease.Combat;
using SoulRelease.Data;
using SoulRelease.Game;
using SoulRelease.Physics2D;
using SoulRelease.Presentation;
using Stride.Core.Mathematics;

namespace SoulRelease.Player
{
    /// <summary>
    /// The Ashen Duelist. All numbers come from Content/data/player.json and all animation choices
    /// use logical names (idle, run, jump, fall, light, heavy, dash ...) that the JSON maps to sprite folders.
    /// </summary>
    public sealed class PlayerController : IHittable
    {
        public enum State { Normal, Attack, Dash, Hurt, Dead, SoulCast }

        public readonly PlayerData Data;
        public readonly Body2D Body;
        public readonly Animator Animator = new();
        public State Current { get; private set; } = State.Normal;
        public int Facing { get; private set; } = 1;
        public AttackInstance Attack { get; private set; }
        public bool Invulnerable => Current == State.Dash || invulnTimer > 0f;
        public int Health { get; private set; }
        public bool Alive => Current != State.Dead;
        /// <summary>The hero's soul (null if player.json has no "soul" block).</summary>
        public SoulOrb Soul { get; }
        private bool soulSpawned;

        private readonly SpriteSet sprites;
        private float coyoteTimer;
        private float jumpBufferTimer;
        private float dashTimer;
        private float dashCooldownTimer;
        private int airDashesLeft;
        private bool jumpCutDone;
        private string bufferedAttack;
        private float bufferTimer;
        private float invulnTimer;
        private float hurtTimer;

        public PlayerController(PlayerData data, SpriteSet sprites, Vector2 spawnFeet, SpriteSet soulSprites = null, Stride.Graphics.Texture soulGlow = null)
        {
            Data = data;
            this.sprites = sprites;
            Body = new Body2D(data.Body.W, data.Body.H) { Feet = spawnFeet };
            if (soulSprites != null && data.Soul != null) Soul = new SoulOrb(data.Soul, soulSprites, soulGlow);
            Health = data.MaxHealth;
            Animator.Play(sprites.Get("idle"));
        }

        public Aabb Hurtbox => Body.Box;

        public void Heal(int amount) { if (Alive) Health = Math.Min(Data.MaxHealth, Health + amount); }
        public bool CanBeHit => Alive && !Invulnerable;

        public void TakeHit(in HitInfo hit, Vector2 knockback)
        {
            Health = Math.Max(0, Health - hit.Damage);
            Attack = null;
            bufferedAttack = null;
            Body.Velocity = new Vector2(knockback.X * 1.4f, -160f);
            if (MathF.Abs(knockback.X) > 1f) Facing = knockback.X > 0 ? -1 : 1; // face the attacker
            GameClock.Hitstop(0.08f);

            if (Health <= 0)
            {
                Current = State.Dead;
                Animator.Play(sprites.Get("death"), restart: true);
                GameEvents.RaisePlayerDied();
            }
            else
            {
                Current = State.Hurt;
                hurtTimer = Data.HurtStun;
                invulnTimer = Data.HurtInvulnerability;
                Animator.Play(sprites.Get("hurt"), restart: true);
                GameEvents.RaisePlayerHurt(Health);
            }
        }

        public void Update(GameInput input, TileMap map, IEnumerable<IHittable> targets, float dt)
        {
            if (dt <= 0f) return;

            bool wasGrounded = Body.Grounded;
            if (Body.Grounded) { coyoteTimer = Data.CoyoteTime; airDashesLeft = Data.AirDashes; }
            else coyoteTimer -= dt;

            jumpBufferTimer = input.JumpPressed ? Data.JumpBuffer : jumpBufferTimer - dt;
            dashCooldownTimer -= dt;
            invulnTimer -= dt;
            bufferTimer -= dt;
            if (input.LightAttackPressed) { bufferedAttack = "light"; bufferTimer = 0.25f; }
            if (input.HeavyAttackPressed) { bufferedAttack = "heavy"; bufferTimer = 0.25f; }
            if (bufferTimer <= 0f) bufferedAttack = null;

            switch (Current)
            {
                case State.Normal: UpdateNormal(input, dt); break;
                case State.Attack: UpdateAttack(input, targets, dt); break;
                case State.Dash: UpdateDash(dt); break;
                case State.SoulCast: UpdateSoulCast(dt); break;
                case State.Hurt:
                    hurtTimer -= dt;
                    Run(0f, 0f, dt * 0.3f);
                    if (hurtTimer <= 0f) Current = State.Normal;
                    break;
                case State.Dead:
                    if (Body.Grounded) Body.Velocity.X *= MathF.Pow(0.001f, dt);
                    break;
            }

            // Gravity (heavier when falling, so jumps feel snappy)
            if (Current != State.Dash)
            {
                float g = Data.Gravity * (Body.Velocity.Y > 0f ? Data.FallGravityMultiplier : 1f);
                Body.Velocity.Y = MathF.Min(Body.Velocity.Y + g * dt, Data.MaxFallSpeed);
            }

            Physics.Move(Body, map, dt);

            if (!wasGrounded && Body.Grounded) GameEvents.RaisePlayerLanded();

            UpdateAnimation();
            Animator.Update(dt);
            Soul?.Update(Body.Feet + new Vector2(0, -32), dt);
        }

        // ------------------------------------------------------------------ states

        private void UpdateNormal(GameInput input, float dt)
        {
            Run(input.MoveX, 1f, dt);

            // Drop through a one-way platform: Down + Jump
            if (jumpBufferTimer > 0f && input.DownHeld && Body.Grounded && Body.OnOneWay)
            {
                Body.DropThroughTimer = Data.DropThroughTime;
                Body.Grounded = false;
                jumpBufferTimer = 0f;
                coyoteTimer = 0f;
            }
            else if (jumpBufferTimer > 0f && coyoteTimer > 0f)
            {
                Body.Velocity.Y = -Data.JumpVelocity;
                jumpBufferTimer = 0f;
                coyoteTimer = 0f;
                jumpCutDone = false;
                GameEvents.RaisePlayerJumped();
            }

            // Variable jump height: let go early to jump lower
            if (!input.JumpHeld && Body.Velocity.Y < 0f && !jumpCutDone)
            {
                Body.Velocity.Y = MathF.Max(Body.Velocity.Y, -Data.JumpVelocity * Data.JumpCutMultiplier);
                jumpCutDone = true;
            }

            if (input.DashPressed && dashCooldownTimer <= 0f && (Body.Grounded || airDashesLeft > 0))
            {
                StartDash(input.MoveX);
                return;
            }

            if (input.SoulPressed && Soul != null && Soul.Ready && Body.Grounded)
            {
                Current = State.SoulCast;
                soulSpawned = false;
                Animator.Play(sprites.Get(Soul.Data.CastAnim), restart: true);
                return;
            }

            TryStartBufferedAttack();
        }

        private void Run(float moveX, float control, float dt)
        {
            float target = moveX * Data.RunSpeed * control;
            float accel = Body.Grounded ? (moveX != 0f ? Data.GroundAccel : Data.GroundDecel) : Data.AirAccel;
            Body.Velocity.X = Approach(Body.Velocity.X, target, accel * dt);
            if (moveX != 0f && Current == State.Normal) Facing = MathF.Sign(moveX) > 0 ? 1 : -1;
        }

        private void TryStartBufferedAttack()
        {
            if (bufferedAttack == null) return;
            if (!Data.Attacks.TryGetValue(bufferedAttack, out var attack)) { bufferedAttack = null; return; }
            if (!Body.Grounded && !attack.AllowedInAir) return;

            bufferedAttack = null;
            Attack = new AttackInstance(attack, this);
            Current = State.Attack;
            Body.Velocity.X += Facing * attack.Lunge;
            Animator.Play(sprites.Get(attack.Anim), restart: true);
            GameEvents.RaisePlayerAttackStarted(attack.Id);
        }

        private void UpdateAttack(GameInput input, IEnumerable<IHittable> targets, float dt)
        {
            Run(input.MoveX, Attack.Data.MoveControl, dt);

            if (Attack.IsActiveOnFrame(Animator.Frame))
                Attack.Resolve(Body.Feet, Facing, targets);

            bool canCancel = Animator.Progress >= Attack.Data.CancelAt;
            if (canCancel && input.DashPressed && dashCooldownTimer <= 0f && (Body.Grounded || airDashesLeft > 0))
            {
                EndAttack();
                StartDash(input.MoveX);
                return;
            }
            if (canCancel && bufferedAttack != null)
            {
                EndAttack();
                if (input.MoveX != 0f) Facing = input.MoveX > 0 ? 1 : -1;
                TryStartBufferedAttack();
                return;
            }
            if (Animator.Finished) EndAttack();
        }

        private void EndAttack()
        {
            Attack = null;
            Current = State.Normal;
        }

        private void StartDash(float moveX)
        {
            if (moveX != 0f) Facing = moveX > 0 ? 1 : -1;
            if (!Body.Grounded) airDashesLeft--;
            Current = State.Dash;
            dashTimer = Data.DashTime;
            dashCooldownTimer = Data.DashCooldown;
            Body.Velocity = new Vector2(Facing * Data.DashSpeed, 0f);
            Animator.Play(sprites.Get("dash"), restart: true);
            GameEvents.RaisePlayerDashed();
        }

        private void UpdateSoulCast(float dt)
        {
            Run(0f, 0f, dt);
            if (!soulSpawned && Animator.Frame >= Soul.Data.ReleaseFrame)
            {
                soulSpawned = true;
                var o = Soul.Data.SpawnOffset;
                Soul.Release(Body.Feet + new Vector2(Facing * o[0], o[1]), Facing);
                GameEvents.RaiseSoulReleased();
            }
            if (Animator.Finished) Current = State.Normal;
        }

        private void UpdateDash(float dt)
        {
            dashTimer -= dt;
            Body.Velocity.Y = 0f;
            if (dashTimer <= 0f)
            {
                Current = State.Normal;
                Body.Velocity.X = Facing * Data.RunSpeed;
            }
        }

        // ------------------------------------------------------------------ animation

        private void UpdateAnimation()
        {
            if (Current != State.Normal) return; // attack/dash/hurt chose their own animation

            if (!Body.Grounded)
                Animator.Play(sprites.Get(Body.Velocity.Y < 0f ? "jump" : "fall"));
            else if (MathF.Abs(Body.Velocity.X) > 10f)
                Animator.Play(sprites.Get("run"));
            else
                Animator.Play(sprites.Get("idle"));
        }

        public void Draw(PixelRenderer r)
        {
            // Blink while invulnerable after a hit
            if (invulnTimer > 0f && Current != State.Hurt && (int)(invulnTimer * 14f) % 2 == 0) return;
            var tint = Current == State.Dash ? new Stride.Core.Mathematics.Color(255, 230, 180) : Stride.Core.Mathematics.Color.White;
            r.DrawSprite(Animator, Body.Feet, Facing, tint);
        }

        private static float Approach(float value, float target, float maxDelta)
        {
            if (value < target) return MathF.Min(value + maxDelta, target);
            return MathF.Max(value - maxDelta, target);
        }
    }
}
