using System;
using SoulRelease.Combat;
using SoulRelease.Data;
using SoulRelease.Game;
using SoulRelease.Physics2D;
using SoulRelease.Presentation;
using Stride.Core.Mathematics;

namespace SoulRelease.Enemies
{
    /// <summary>
    /// MILESTONE 1: enemies are training dummies. They idle, react to hits (flash, knockback, hurt animation),
    /// die and come back after a moment. Chasing and attacking come in milestones 2 and 3.
    /// </summary>
    public sealed class EnemyActor : IHittable
    {
        public enum State { Idle, Hurt, Dead }

        public readonly EnemyData Data;
        public readonly Body2D Body;
        public readonly Animator Animator = new();
        public State Current { get; private set; } = State.Idle;
        public int Facing { get; set; } = -1;
        public int Health { get; private set; }

        private readonly SpriteSet sprites;
        private readonly Vector2 spawn;
        private float flashTimer;
        private float respawnTimer;
        private float bobTime;

        public EnemyActor(EnemyData data, SpriteSet sprites, Vector2 spawnFeet)
        {
            Data = data;
            this.sprites = sprites;
            spawn = spawnFeet;
            Body = new Body2D(data.Body.W, data.Body.H) { Flying = data.Flying };
            Respawn();
        }

        private void Respawn()
        {
            Body.Feet = spawn - new Vector2(0, Data.HoverHeight);
            Body.Velocity = Vector2.Zero;
            Health = Data.MaxHealth;
            Current = State.Idle;
            Animator.Play(sprites.Get("idle"), restart: true);
        }

        public Aabb Hurtbox => Data.Hurtbox != null ? Aabb.FromFeet(Body.Feet, Data.Hurtbox, Facing) : Body.Box;
        public bool CanBeHit => Current != State.Dead;

        public void TakeHit(in HitInfo hit, Vector2 knockback)
        {
            Health -= hit.Damage;
            flashTimer = 0.1f;
            Body.Velocity = knockback * Data.KnockbackScale;
            if (hit.Attacker is Player.PlayerController p) Facing = p.Body.Feet.X < Body.Feet.X ? -1 : 1;

            if (Health <= 0)
            {
                Current = State.Dead;
                respawnTimer = 2.5f;
                Animator.Play(sprites.Get("death"), restart: true);
            }
            else
            {
                Current = State.Hurt;
                Animator.Play(sprites.Get("hurt"), restart: true);
            }
        }

        public void Update(TileMap map, Vector2 playerFeet, float dt)
        {
            if (dt <= 0f) return;
            flashTimer -= dt;

            if (Current == State.Idle) Facing = playerFeet.X < Body.Feet.X ? -1 : 1;

            if (Data.Flying)
            {
                bobTime += dt;
                Body.Velocity *= MathF.Pow(0.02f, dt); // knockback fades out in the air
                float targetY = spawn.Y - Data.HoverHeight + MathF.Sin(bobTime * 2.2f) * 4f;
                Body.Velocity.Y += (targetY - Body.Feet.Y) * 6f * dt * 10f;
            }
            else
            {
                Body.Velocity.Y = MathF.Min(Body.Velocity.Y + 1100f * dt, 420f);
                if (Body.Grounded) Body.Velocity.X *= MathF.Pow(0.0005f, dt); // friction
            }
            Physics.Move(Body, map, dt);

            switch (Current)
            {
                case State.Hurt:
                    if (Animator.Finished) { Current = State.Idle; Animator.Play(sprites.Get("idle")); }
                    break;
                case State.Dead:
                    respawnTimer -= dt;
                    if (respawnTimer <= 0f) Respawn();
                    break;
            }
            Animator.Update(dt);
        }

        public void Draw(PixelRenderer r)
        {
            var tint = flashTimer > 0f ? new Color(255, 120, 120) : Color.White;
            if (Current == State.Dead && respawnTimer < 0.6f)
                { byte a = (byte)(255 * Math.Clamp(respawnTimer / 0.6f, 0f, 1f)); tint = new Color(a, a, a, a); } // premultiplied alpha
            r.DrawSprite(Animator.Current, Animator.Texture, Body.Feet, Facing, tint);
        }
    }
}
