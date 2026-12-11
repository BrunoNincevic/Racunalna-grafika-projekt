using System;
using System.Collections.Generic;
using SoulRelease.Combat;
using SoulRelease.Data;
using SoulRelease.Game;
using SoulRelease.Physics2D;
using SoulRelease.Player;
using SoulRelease.Presentation;
using Stride.Core.Mathematics;

namespace SoulRelease.Enemies
{
    /// <summary>What every enemy can see and use each frame.</summary>
    public sealed class EnemyContext
    {
        public TileMap Map;
        public PlayerController Player;
        public ProjectileSystem Projectiles;
        public SoulOrb Soul;

        private readonly Dictionary<(float, float, float), NavGraph> navs = new();
        private TileMap navMap;
        /// <summary>Path graph for walkers with this jump (built once per map and kind of jumper).</summary>
        public NavGraph NavFor(float jumpVelocity, float gravity, float leapSpeed)
        {
            if (navMap != Map) { navs.Clear(); navMap = Map; }
            var key = (jumpVelocity, gravity, leapSpeed);
            if (!navs.TryGetValue(key, out var g)) navs[key] = g = new NavGraph(Map, jumpVelocity, gravity, leapSpeed);
            return g;
        }
    }

    /// <summary>What an enemy is going after this frame: the hero, or the released soul.</summary>
    public readonly struct Target
    {
        public readonly Vector2 Feet;
        public readonly Vector2 Center;
        public readonly bool Valid;
        public readonly bool IsSoul;
        public Target(Vector2 feet, Vector2 center, bool valid, bool isSoul) { Feet = feet; Center = center; Valid = valid; IsSoul = isSoul; }
    }

    /// <summary>
    /// One enemy. Its numbers, art and attack come from Content/data/enemies.json, and its behaviour
    /// is picked by the "brain" field:
    ///   "dummy"  - stands still and takes hits (training target)
    ///   "chaser" - Ghoul, Husk Brute: runs at the player, jumps up / drops down platforms, melee attack
    ///   "flier"  - Wraith: floats to a spot near the player, then swoops through them
    ///   "caster" - Bone Caster: keeps its distance and fires projectiles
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
        public int MaxHealth { get; }
        public AttackInstance Attack { get; private set; }

        /// <summary>True once the corpse has faded: the game removes the enemy.</summary>
        public bool Remove { get; private set; }

        private readonly SpriteSet sprites;
        private float timer;          // meaning depends on state
        private float attackCooldown;
        private float jumpCooldown;
        private float flashTimer;
        private float bobTime;
        private bool fired;
        private Vector2 swoopDir;
        private float lureTimer;
        private NavGraph.Link navMove;   // the move we're making toward the target's platform
        private float repathTimer;
        private bool wasGrounded = true;
        /// <summary>For tests: the current path move.</summary>
        public string NavDebug => navMove == null ? "direct" : $"{navMove.Kind} to floor {navMove.To.Floor} [{navMove.To.X0}-{navMove.To.X1}] from x {navMove.FromMin:0}-{navMove.FromMax:0} land {navMove.LandX:0}";

        /// <summary>True while this enemy is chasing the released soul instead of the hero.</summary>
        public bool Lured { get; private set; }

        /// <summary>Called when the hero releases the soul: chase it for a while.</summary>
        public void Lure(SoulData soul, float maxSeconds = float.MaxValue)
        {
            float t = Data.LureTime ?? (Data.Boss ? soul.BossLureTime : soul.LureTime);
            lureTimer = MathF.Min(t, maxSeconds);
        }

        public EnemyActor(EnemyData data, SpriteSet sprites, Vector2 spawnFeet, float healthMultiplier = 1f)
        {
            Data = data;
            this.sprites = sprites;
            Body = new Body2D(data.Body.W, data.Body.H) { Flying = data.Flying };
            Body.Feet = spawnFeet - new Vector2(0, data.HoverHeight);
            MaxHealth = Math.Max(1, (int)MathF.Round(data.MaxHealth * healthMultiplier));
            Health = MaxHealth;
            timer = data.SpawnTime;
            attackCooldown = data.AttackCooldown * 0.5f;
            bobTime = spawnFeet.X; // desync bobbing between fliers
            Animator.Play(sprites.Get("idle"), restart: true);
        }

        public Aabb Hurtbox => Data.Hurtbox != null ? Aabb.FromFeet(Body.Feet, Data.Hurtbox, Facing) : Body.Box;
        public bool CanBeHit => Current != State.Dead && Current != State.Spawning;
        public bool Alive => Current != State.Dead;

        public void TakeHit(in HitInfo hit, Vector2 knockback)
        {
            Health -= hit.Damage;
            flashTimer = 0.12f;
            Body.Velocity += knockback * Data.KnockbackScale;
            if (hit.Attacker is PlayerController p && Current != State.Attack) Facing = p.Body.Feet.X < Body.Feet.X ? -1 : 1;

            if (Health <= 0)
            {
                Current = State.Dead;
                Attack = null;
                timer = 0f;
                Body.Flying = false; // fliers drop to the ground when they die
                Animator.Play(sprites.Get("death"), restart: true);
                GameEvents.RaiseEnemyDied(this);
            }
            else if (!Data.Boss && (Data.KnockbackScale > 0.4f || hit.Damage >= 3))
            {
                // Light enemies flinch; heavy ones only flinch from heavy blows (and keep swinging otherwise).
                Current = State.Hurt;
                Attack = null;
                Animator.Play(sprites.Get("hurt"), restart: true);
            }
        }

        public void Update(EnemyContext ctx, float dt)
        {
            if (dt <= 0f) return;
            flashTimer -= dt;
            attackCooldown -= dt;
            jumpCooldown -= dt;
            var player = ctx.Player;

            // Pick a target: the soul while lured, otherwise the hero
            lureTimer -= dt;
            Lured = ctx.Soul != null && ctx.Soul.IsLuring && lureTimer > 0f;
            var target = Lured
                ? new Target(ctx.Soul.Position + new Vector2(0, 26), ctx.Soul.Position, true, true)
                : new Target(player.Body.Feet, player.Body.Box.Center, player.Alive, false);

            float moveX = 0f;
            switch (Current)
            {
                case State.Spawning:
                    timer -= dt;
                    if (timer <= 0f) Current = Data.Brain == "dummy" ? State.Idle : State.Chase;
                    break;

                case State.Idle:
                    Facing = target.Feet.X < Body.Feet.X ? -1 : 1;
                    Animator.Play(sprites.Get("idle"));
                    break;

                case State.Chase:
                    switch (Data.Brain)
                    {
                        case "flier": UpdateFlier(target, dt); break;
                        case "caster": moveX = UpdateCaster(target); break;
                        default: moveX = UpdateChaser(ctx, target, dt); break;
                    }
                    break;

                case State.Attack:
                    UpdateAttack(ctx, target);
                    break;

                case State.Hurt:
                    if (Animator.Finished) Current = Data.Brain == "dummy" ? State.Idle : State.Chase;
                    break;

                case State.Dead:
                    if (Animator.Finished) timer += dt;
                    if (timer > Data.CorpseTime) Remove = true;
                    break;
            }

            Move(ctx.Map, moveX, dt);
            Animator.Update(dt);
        }

        // ------------------------------------------------------------------ brains

        /// <summary>Sideways speed of a path jump (a leap, faster than walking).</summary>
        private float LeapSpeed => Data.LeapSpeed > 0f ? Data.LeapSpeed : Data.MoveSpeed * 1.7f;

        private float UpdateChaser(EnemyContext ctx, Target target, float dt)
        {
            if (!target.Valid) { Animator.Play(sprites.Get("idle")); return 0f; }

            float dx = target.Feet.X - Body.Feet.X;
            float dy = target.Feet.Y - Body.Feet.Y; // > 0: player is below
            bool landed = Body.Grounded && !wasGrounded;
            wasGrounded = Body.Grounded;

            // In the air (jumping or falling): steer to where the current move lands, else keep going
            if (!Body.Grounded)
            {
                float airX = navMove != null ? navMove.LandX - Body.Feet.X : dx;
                float m = MathF.Abs(airX) > 4f ? MathF.Sign(airX) : 0f;
                if (navMove != null && navMove.Kind == NavGraph.Move.Jump)
                {
                    // a leap: carry straight to the landing spot, slowing as it gets close
                    Body.Velocity.X = MathF.Sign(airX) * MathF.Min(LeapSpeed, MathF.Abs(airX) * 6f);
                    if (m != 0f) Facing = (int)m;
                    Animator.Play(sprites.Get(Body.Velocity.Y < 0f && sprites.Has("jump") ? "jump" : sprites.Has("fall") ? "fall" : "run"));
                    return 0f;
                }
                if (m != 0f) Facing = (int)m;
                Animator.Play(sprites.Get(Body.Velocity.Y < 0f && sprites.Has("jump") ? "jump" : sprites.Has("fall") ? "fall" : "run"));
                return m;
            }
            if (landed) { navMove = null; repathTimer = 0f; if (sprites.Has("land")) { Animator.Play(sprites.Get("land"), restart: true); } }

            bool sameLevel = MathF.Abs(dy) < 24f;
            if (sameLevel && MathF.Abs(dx) <= Data.AttackRange && attackCooldown <= 0f && Data.Attack != null)
            {
                Facing = dx < 0 ? -1 : 1;
                StartAttack();
                Body.Velocity.X = Facing * Data.Attack.Lunge;
                return 0f;
            }

            // Find the way: which platform are we on, which is the target on, what's the next move?
            var nav = ctx.NavFor(Data.CanJump ? Data.JumpVelocity : 0f, Data.Gravity, LeapSpeed);
            var mine = nav.SegmentAt(Body.Feet, true);
            var theirs = nav.SegmentAt(target.Feet, false);
            repathTimer -= dt;
            if (repathTimer <= 0f || navMove == null)
            {
                navMove = nav.NextMove(mine, theirs);
                repathTimer = 0.3f;
            }

            float moveX;
            if (navMove == null || mine == null)
            {
                // Same platform (or no known way): run straight at it
                moveX = MathF.Abs(dx) > Data.AttackRange * 0.7f ? MathF.Sign(dx) : 0f;
                if (mine == null && Body.WallContact != 0 && moveX != 0f && Data.CanJump && jumpCooldown <= 0f)
                {
                    Body.Velocity.Y = -Data.JumpVelocity; // unknown spot: hop over the obstacle
                    jumpCooldown = 0.6f;
                }
            }
            else
            {
                float x = Body.Feet.X;
                if (x < navMove.FromMin - 2f) moveX = 1f;
                else if (x > navMove.FromMax + 2f) moveX = -1f;
                else
                {
                    // At the take-off spot: make the move
                    moveX = 0f;
                    switch (navMove.Kind)
                    {
                        case NavGraph.Move.WalkOff:
                            moveX = MathF.Sign(navMove.LandX - x);
                            break;
                        case NavGraph.Move.DropThrough:
                            if (jumpCooldown <= 0f) { Body.DropThroughTimer = 0.25f; jumpCooldown = 0.4f; }
                            break;
                        case NavGraph.Move.Jump:
                            if (jumpCooldown <= 0f)
                            {
                                Body.Velocity.Y = -Data.JumpVelocity;
                                jumpCooldown = 0.5f;
                                if (sprites.Has("jump")) Animator.Play(sprites.Get("jump"), restart: true);
                            }
                            moveX = MathF.Sign(navMove.LandX - x);
                            break;
                    }
                }
            }

            if (moveX != 0f) Facing = moveX < 0 ? -1 : 1;
            else Facing = dx < 0 ? -1 : 1;
            if (Animator.Current?.Name == "land" && !Animator.Finished && moveX == 0f) return 0f;
            Animator.Play(sprites.Get(moveX != 0f ? "run" : "idle"));
            return moveX;
        }
        /// <summary>Wraith: drift to a hover spot beside the player, then swoop straight through them.</summary>
        private void UpdateFlier(Target t, float dt)
        {
            Animator.Play(sprites.Get("idle"));
            if (!t.Valid) { Body.Velocity *= MathF.Pow(0.1f, dt); return; }

            var target = t.Center;
            float side = Body.Feet.X < target.X ? -1f : 1f; // stay on the side we're already on
            var hover = target + new Vector2(side * Data.HoverOffset[0], Data.HoverOffset[1]);
            var center = Body.Box.Center;
            var toHover = hover - center;

            var desired = toHover;
            if (desired.Length() > 1f) { desired.Normalize(); desired *= Data.MoveSpeed * MathF.Min(1f, toHover.Length() / 30f); }
            desired.Y += MathF.Sin(bobTime * 2.4f) * 14f;
            Body.Velocity = Approach(Body.Velocity, desired, Data.Accel * dt);
            Facing = target.X < center.X ? -1 : 1;

            if (attackCooldown <= 0f && toHover.Length() < 18f && Data.Attack != null)
            {
                swoopDir = target - center;
                swoopDir.Normalize();
                StartAttack();
                Body.Velocity = Vector2.Zero; // brief wind-up, the lunge comes on the active frames
            }
        }

        /// <summary>Bone Caster: walk to stay at a comfortable range, then fire a bolt.</summary>
        private float UpdateCaster(Target target)
        {
            if (!target.Valid) { Animator.Play(sprites.Get("idle")); return 0f; }
            float dx = target.Feet.X - Body.Feet.X;
            float dist = MathF.Abs(dx);
            Facing = dx < 0 ? -1 : 1;

            if (attackCooldown <= 0f && dist < Data.KeepDistance[1] + 80f && Body.Grounded && Data.Attack != null)
            {
                StartAttack();
                return 0f;
            }

            float moveX = 0f;
            if (dist < Data.KeepDistance[0]) moveX = -MathF.Sign(dx);       // too close: back off
            else if (dist > Data.KeepDistance[1]) moveX = MathF.Sign(dx);   // too far: approach
            if (moveX != 0f && Body.WallContact == MathF.Sign(moveX)) moveX = 0f; // cornered

            if (Body.Grounded && Body.OnOneWay && target.Feet.Y - Body.Feet.Y > 60f && jumpCooldown <= 0f)
            {
                Body.DropThroughTimer = 0.25f;
                jumpCooldown = 1.5f;
            }

            Animator.Play(sprites.Get(moveX != 0f ? "walk" : "idle"));
            return moveX;
        }

        private void StartAttack()
        {
            Current = State.Attack;
            Attack = new AttackInstance(Data.Attack, this);
            fired = false;
            Animator.Play(sprites.Get(Data.Attack.Anim), restart: true);
        }

        private void UpdateAttack(EnemyContext ctx, Target target)
        {
            if (Attack == null) { Current = State.Chase; return; }
            var a = Attack.Data;
            bool active = Attack.IsActiveOnFrame(Animator.Frame);

            if (Data.Brain == "flier" && active) Body.Velocity = swoopDir * a.Lunge;

            if (!string.IsNullOrEmpty(a.Projectile))
            {
                if (!fired && Animator.Frame >= a.FireFrame)
                {
                    fired = true;
                    var muzzle = Body.Feet + new Vector2(Facing * a.Muzzle[0], a.Muzzle[1]);
                    ctx.Projectiles.Fire(a.Projectile, muzzle, target.Center - muzzle, this);
                }
            }
            else if (active && a.Hitbox != null)
            {
                Attack.Resolve(Body.Feet, Facing, new IHittable[] { ctx.Player });
            }

            if (Animator.Finished)
            {
                Attack = null;
                attackCooldown = Data.AttackCooldown;
                Current = State.Chase;
            }
        }

        // ------------------------------------------------------------------ movement

        private void Move(TileMap map, float moveX, float dt)
        {
            if (Body.Flying)
            {
                bobTime += dt;
                if (Current != State.Chase && Current != State.Attack) Body.Velocity *= MathF.Pow(0.02f, dt); // knockback fades
            }
            else
            {
                bool leaping = !Body.Grounded && navMove != null && navMove.Kind == NavGraph.Move.Jump;
                if (Current == State.Chase && !leaping)
                {
                    float target = moveX * Data.MoveSpeed;
                    float accel = Body.Grounded || navMove != null ? Data.Accel : Data.Accel * 0.5f;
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
        public static void Separate(List<EnemyActor> list, float dt)
        {
            for (int i = 0; i < list.Count; i++)
            for (int j = i + 1; j < list.Count; j++)
            {
                var a = list[i]; var b = list[j];
                if (!a.Alive || !b.Alive || a.Body.Flying != b.Body.Flying) continue;
                float dx = b.Body.Feet.X - a.Body.Feet.X;
                float minGap = (a.Body.Width + b.Body.Width) * 0.45f;
                if (MathF.Abs(dx) >= minGap || MathF.Abs(b.Body.Feet.Y - a.Body.Feet.Y) > 20f) continue;
                float push = (minGap - MathF.Abs(dx)) * 8f * dt * (dx >= 0 ? 1 : -1);
                if (dx == 0f) push = 1f;
                a.Body.Feet.X -= push;
                b.Body.Feet.X += push;
            }
        }

        // ------------------------------------------------------------------ drawing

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
            else if (Lured) tint = new Color(255, 225, 160); // entranced by the soul
            else if (Current == State.Dead && timer > Data.CorpseTime - 0.5f)
            {
                byte a = (byte)(255 * Math.Clamp((Data.CorpseTime - timer) / 0.5f, 0f, 1f));
                tint = new Color(a, a, a, a);
            }
            r.DrawSprite(Animator, Body.Feet, Facing, tint);

            // Small health bar once damaged (bosses use the big bar at the top instead)
            if (Alive && Health < MaxHealth && !Data.Boss)
            {
                var box = Hurtbox;
                float w = 18f, x = box.Center.X - w / 2, y = box.Top - 6;
                r.FillRect(x - 1, y - 1, w + 2, 4, new Color(10, 8, 12));
                r.FillRect(x, y, w * Health / MaxHealth, 2, new Color(170, 40, 40));
            }
        }

        private static float Approach(float value, float target, float maxDelta)
        {
            if (value < target) return MathF.Min(value + maxDelta, target);
            return MathF.Max(value - maxDelta, target);
        }

        private static Vector2 Approach(Vector2 value, Vector2 target, float maxDelta)
        {
            var d = target - value;
            float len = d.Length();
            return len <= maxDelta || len == 0f ? target : value + d / len * maxDelta;
        }
    }
}
