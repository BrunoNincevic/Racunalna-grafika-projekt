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
    /// One enemy. Its numbers, art and attack come from Content/data/enemies.json, and its behaviour
    /// is picked by the "brain" field:
    ///   "dummy"  - stands still and takes hits (training target)
    ///   "chaser" - the Ghoul: runs at the player, jumps up and drops down platforms, bites when close
    /// Wraith, Husk Brute and Bone Caster brains come in milestone 3.
    /// </summary>
    public sealed class EnemyActor : IHittable
    {
        public enum State { Spawning, Idle, Chase, Attack, Hurt, Dead }

        public readonly EnemyData Data;
        public readonly Body2D Body;
        public readonly Animator Animator = new();
        public State Current { get; private set; } = State.Spawning;
        public int Facing { get; set; } = -1;
        public int Health { get; private set; }
        public AttackInstance Attack { get; private set; }

        /// <summary>True once the corpse has faded: the game removes the enemy.</summary>
        public bool Remove { get; private set; }

        private readonly SpriteSet sprites;
        private float timer;          // meaning depends on state
        private float attackCooldown;
        private float jumpCooldown;
        private float flashTimer;
        private float bobTime;
        private readonly float homeY;

        public EnemyActor(EnemyData data, SpriteSet sprites, Vector2 spawnFeet)
        {
            Data = data;
            this.sprites = sprites;
            Body = new Body2D(data.Body.W, data.Body.H) { Flying = data.Flying };
            Body.Feet = spawnFeet - new Vector2(0, data.HoverHeight);
            homeY = Body.Feet.Y;
            Health = data.MaxHealth;
            timer = data.SpawnTime;
            attackCooldown = data.AttackCooldown * 0.5f;
            Animator.Play(sprites.Get("idle"), restart: true);
        }

        public Aabb Hurtbox => Data.Hurtbox != null ? Aabb.FromFeet(Body.Feet, Data.Hurtbox, Facing) : Body.Box;
        public bool CanBeHit => Current != State.Dead && Current != State.Spawning;
        public bool Alive => Current != State.Dead;

        public void TakeHit(in HitInfo hit, Vector2 knockback)
        {
            Health -= hit.Damage;
            flashTimer = 0.12f;
            Body.Velocity = knockback * Data.KnockbackScale;
            Attack = null;
            if (hit.Attacker is Player.PlayerController p) Facing = p.Body.Feet.X < Body.Feet.X ? -1 : 1;

            if (Health <= 0)
            {
                Current = State.Dead;
                timer = 0f;
                Animator.Play(sprites.Get("death"), restart: true);
                GameEvents.RaiseEnemyDied(this);
            }
            else if (Data.KnockbackScale > 0.4f || hit.Damage >= 3)
            {
                // Light enemies flinch; heavy ones only flinch from heavy blows.
                Current = State.Hurt;
                Animator.Play(sprites.Get("hurt"), restart: true);
            }
        }

        public void Update(TileMap map, Player.PlayerController player, float dt)
        {
            if (dt <= 0f) return;
            flashTimer -= dt;
            attackCooldown -= dt;
            jumpCooldown -= dt;

            float moveX = 0f;
            switch (Current)
            {
                case State.Spawning:
                    timer -= dt;
                    if (timer <= 0f) Current = Data.Brain == "chaser" ? State.Chase : State.Idle;
                    break;

                case State.Idle:
                    Facing = player.Body.Feet.X < Body.Feet.X ? -1 : 1;
                    Animator.Play(sprites.Get("idle"));
                    break;

                case State.Chase:
                    moveX = UpdateChase(player);
                    break;

                case State.Attack:
                    if (Attack != null && Attack.IsActiveOnFrame(Animator.Frame))
                        Attack.Resolve(Body.Feet, Facing, new IHittable[] { player });
                    if (Animator.Finished)
                    {
                        Attack = null;
                        attackCooldown = Data.AttackCooldown;
                        Current = State.Chase;
                    }
                    break;

                case State.Hurt:
                    if (Animator.Finished) Current = Data.Brain == "chaser" ? State.Chase : State.Idle;
                    break;

                case State.Dead:
                    if (Animator.Finished) timer += dt;
                    if (timer > Data.CorpseTime) Remove = true;
                    break;
            }

            Move(map, moveX, dt);
            Animator.Update(dt);
        }

        private float UpdateChase(Player.PlayerController player)
        {
            if (!player.Alive)
            {
                Animator.Play(sprites.Get("idle"));
                return 0f;
            }

            float dx = player.Body.Feet.X - Body.Feet.X;
            float dy = player.Body.Feet.Y - Body.Feet.Y; // > 0: player is below
            Facing = dx < 0 ? -1 : 1;

            bool sameLevel = MathF.Abs(dy) < 24f;
            if (sameLevel && MathF.Abs(dx) <= Data.AttackRange && attackCooldown <= 0f && Body.Grounded && Data.Attack != null)
            {
                Current = State.Attack;
                Attack = new AttackInstance(Data.Attack, this);
                Body.Velocity.X = Facing * Data.Attack.Lunge;
                Animator.Play(sprites.Get(Data.Attack.Anim), restart: true);
                return 0f;
            }

            float moveX = MathF.Abs(dx) > Data.AttackRange * 0.7f ? MathF.Sign(dx) : 0f;

            if (Body.Grounded && jumpCooldown <= 0f)
            {
                bool playerAbove = dy < -40f && MathF.Abs(dx) < 110f;
                bool blocked = Body.WallContact != 0 && moveX != 0f;
                if (playerAbove || blocked)
                {
                    Body.Velocity.Y = -Data.JumpVelocity;
                    jumpCooldown = 0.6f;
                }
                else if (dy > 40f && Body.OnOneWay)
                {
                    Body.DropThroughTimer = 0.25f;
                    jumpCooldown = 0.4f;
                }
            }

            Animator.Play(sprites.Get(moveX != 0f ? "run" : "idle"));
            return moveX;
        }

        private void Move(TileMap map, float moveX, float dt)
        {
            if (Data.Flying)
            {
                bobTime += dt;
                Body.Velocity *= MathF.Pow(0.02f, dt); // knockback fades out in the air
                float targetY = homeY + MathF.Sin(bobTime * 2.2f) * 4f;
                Body.Velocity.Y += (targetY - Body.Feet.Y) * 60f * dt;
            }
            else
            {
                bool controlled = Current == State.Chase;
                if (controlled)
                {
                    float target = moveX * Data.MoveSpeed;
                    float accel = Body.Grounded ? Data.Accel : Data.Accel * 0.5f;
                    Body.Velocity.X = Approach(Body.Velocity.X, target, accel * dt);
                }
                else if (Body.Grounded)
                {
                    Body.Velocity.X = Approach(Body.Velocity.X, 0f, 900f * dt); // friction
                }
                Body.Velocity.Y = MathF.Min(Body.Velocity.Y + Data.Gravity * dt, 420f);
            }
            Physics.Move(Body, map, dt);
        }

        /// <summary>Keeps enemies from stacking on one spot.</summary>
        public static void Separate(System.Collections.Generic.List<EnemyActor> list, float dt)
        {
            for (int i = 0; i < list.Count; i++)
            for (int j = i + 1; j < list.Count; j++)
            {
                var a = list[i]; var b = list[j];
                if (!a.Alive || !b.Alive) continue;
                float dx = b.Body.Feet.X - a.Body.Feet.X;
                float minGap = (a.Body.Width + b.Body.Width) * 0.45f;
                if (MathF.Abs(dx) >= minGap || MathF.Abs(b.Body.Feet.Y - a.Body.Feet.Y) > 20f) continue;
                float push = (minGap - MathF.Abs(dx)) * 8f * dt * (dx >= 0 ? 1 : -1);
                if (dx == 0f) push = 1f;
                a.Body.Feet.X -= push;
                b.Body.Feet.X += push;
            }
        }

        public void Draw(PixelRenderer r)
        {
            var tint = Color.White;
            if (Current == State.Spawning)
            {
                // Rise out of the dark: fade in from black
                float t = 1f - Math.Clamp(timer / Data.SpawnTime, 0f, 1f);
                byte a = (byte)(255 * t);
                byte c = (byte)(a * t);
                tint = new Color(c, c, c, a); // premultiplied alpha
            }
            else if (flashTimer > 0f) tint = new Color(255, 120, 120);
            else if (Current == State.Dead && timer > Data.CorpseTime - 0.5f)
            {
                byte a = (byte)(255 * Math.Clamp((Data.CorpseTime - timer) / 0.5f, 0f, 1f));
                tint = new Color(a, a, a, a);
            }
            r.DrawSprite(Animator.Current, Animator.Texture, Body.Feet, Facing, tint);

            // Health bar once damaged
            if (Alive && Health < Data.MaxHealth)
            {
                var box = Hurtbox;
                float w = 18f, x = box.Center.X - w / 2, y = box.Top - 6;
                r.FillRect(x - 1, y - 1, w + 2, 4, new Color(10, 8, 12));
                r.FillRect(x, y, w * Health / Data.MaxHealth, 2, new Color(170, 40, 40));
            }
        }

        private static float Approach(float value, float target, float maxDelta)
        {
            if (value < target) return MathF.Min(value + maxDelta, target);
            return MathF.Max(value - maxDelta, target);
        }
    }
}
