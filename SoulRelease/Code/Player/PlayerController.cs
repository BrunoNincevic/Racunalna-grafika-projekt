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
    /// <summary>What acid ("~" in a level) does to the hero (player.json "acid").</summary>
    public sealed class AcidData
    {
        /// <summary>Hearts it costs, whatever he is doing: a dash, the blink after a hit or an absent soul don't protect him from it.</summary>
        public int Damage { get; set; } = 1;
        /// <summary>How deep his feet sink before it counts, in pixels.</summary>
        public float Depth { get; set; } = 3f;
        /// <summary>Back on safe ground: seconds he can't move, and seconds he blinks and can't be hurt.</summary>
        public float Stun { get; set; } = 0.35f;
        public float Blink { get; set; } = 1.3f;
        /// <summary>Safe ground must reach this far to both sides of him, in pixels.</summary>
        public float FromEdge { get; set; } = 20f;
        /// <summary>Pixels per second his body goes under when he dies in it.</summary>
        public float SinkSpeed { get; set; } = 14f;
    }

    /// <summary>
    /// A ledge he only just missed (player.json "mantle"): feet up to Pop pixels under its top are simply put on it,
    /// up to Reach pixels he pulls himself up, any lower is a miss.
    /// </summary>
    public sealed class MantleData
    {
        /// <summary>Falling faster than this he can no longer catch a ledge.</summary>
        public float MaxFall { get; set; } = 150f;
        /// <summary>Skin: his mantle is drawn from the ledge, hanging this many pixels under the top at first (0 = the art moves with the body).</summary>
        public float Hang { get; set; }
        public float Pop { get; set; } = 4f;
        public float Reach { get; set; } = 12f;
        /// <summary>Seconds the pull takes, and how far onto the ledge it carries him, in pixels.</summary>
        public float Time { get; set; } = 0.15f;
        public float Forward { get; set; } = 12f;
    }

    /// <summary>
    /// The hero. All numbers come from Content/data/player.json (+ the skin file) and all animation choices
    /// use logical names (idle, run, runStart, jump, apex, fall, land, light, light2 ...) that the skin maps to
    /// sprite folders. An animation the skin doesn't have is simply skipped (falls back to the basic one).
    /// </summary>
    public sealed class PlayerController : IHittable
    {
        public enum State { Normal, Attack, Dash, Hurt, Dead, SoulCast, WallSlide, Mantle, Grabbed }

        public readonly PlayerData Data;
        public readonly Body2D Body;
        public readonly Animator Animator = new();
        /// <summary>The painted bone rig, when the skin has one (drawn instead of the sprites).</summary>
        public Presentation.RigPlayer Rig;
        public State Current { get; private set; } = State.Normal;
        public int Facing { get; private set; } = 1;
        public AttackInstance Attack { get; private set; }
        public bool Invulnerable => Current == State.Dash || invulnTimer > 0f || SoulAway && Soul.Data.ProtectsHero;
        /// <summary>True from the start of the soul cast until the soul is back inside the hero.</summary>
        public bool SoulAway => Alive && Soul != null && (Current == State.SoulCast || Soul.Current != SoulOrb.State.Held);
        public int Health { get; private set; }
        public bool Alive => Current != State.Dead;
        /// <summary>The hero's soul (null if player.json has no "soul" block).</summary>
        public SoulOrb Soul { get; }
        /// <summary>Which swing of the light combo comes next (0 = first).</summary>
        public int ComboStep { get; private set; }
        /// <summary>How far the last fall before landing was, in pixels (dust and shake on hard landings).</summary>
        public float LastFallHeight { get; private set; }
        private bool soulSpawned;

        private readonly SpriteSet sprites;
        private float coyoteTimer;
        private float jumpBufferTimer;
        private float dashTimer;
        private float dashCooldownTimer;
        private float dashBufferTimer; // a dash pressed a moment too early still comes out
        private float dashExtra;
        private int airDashesLeft;
        private bool airJumpReady;
        /// <summary>He may jump once more in the air. Earned during a run (the Hollow Seraph's death gives it); a new run starts without it.</summary>
        public bool DoubleJump { get; set; }
        private AttackInstance dashCut; // this dash wounds whoever it passes through (Reaping Step), null = a plain dodge
        private float dashCutTimer;
        /// <summary>Dashing, and this dash wounds (WorldEffects draws its red trail).</summary>
        public bool DashCuts => Current == State.Dash && dashCut != null;
        private bool jumpCutDone;
        private string bufferedAttack;
        private bool bufferedUp, bufferedDown;
        private float bufferTimer;
        private float invulnTimer;
        private bool blinks;         // he shows it by blinking; the short safety after a dash does not (it looked like a twitch)
        private bool mantled;        // just stood up on a ledge: that is no landing
        private float hurtTimer;
        private float comboTimer;
        private float wallJumpLockTimer;
        private float landStunTimer;
        private int wallSide;        // the wall he touches or has just left (-1 left, 1 right)
        private float wallTimer;     // ...and how long he can still kick off it
        /// <summary>The side of the wall he kicked off in this step (0 = he didn't).</summary>
        public int KickedOff { get; private set; }
        private int wallJumpAway;    // looking away from the wall he jumped off, until he moves back towards it (0 = no)
        private float mantleTimer;
        private bool leapt;          // in the air because he jumped or dashed, not because he walked off an edge
        private float artLift;       // still drawn this much lower after being put on a ledge he missed by a hair
        private Vector2 mantleFrom, mantleTo;
        private Vector2 safeGround;  // where he last stood well away from any edge: acid throws him back there
        private float fallStartY, lastAirY; // where the current fall began, for hard landings

        // Movement animation bookkeeping (purely visual, never blocks input)
        private string moveAnim;      // one-shot movement anim playing (runStart, runStop, turn, land, landHard, jump)
        private bool jumpedFromRun;
        private int drawFacing;       // facing used while the turn animation plays

        public PlayerController(PlayerData data, SpriteSet sprites, Vector2 spawnFeet, SpriteSet soulSprites = null, Stride.Graphics.Texture soulGlow = null)
        {
            Data = data;
            this.sprites = sprites;
            Body = new Body2D(data.Body.W, data.Body.H) { Feet = spawnFeet };
            if (soulSprites != null && data.Soul != null) Soul = new SoulOrb(data.Soul, soulSprites, soulGlow);
            Health = data.MaxHealth;
            safeGround = spawnFeet;
            Animator.Play(sprites.Get("idle"));
        }

        public Aabb Hurtbox => Body.Box;

        public void Heal(int amount) { if (Alive) Health = Math.Min(Data.MaxHealth, Health + amount); }
        public bool CanBeHit => Alive && !Invulnerable;

        private float soulGrace; // seconds the soul's protection lasts after it is back
        /// <summary>His soul is out: nothing can touch him, bodies and acid included.</summary>
        public bool Ghostly => SoulAway && Soul.Data.ProtectsHero;

        private float shove;
        /// <summary>Something big he has walked into pushes him away, without hurting or stopping him. A dash goes through.</summary>
        public void Shove(float speed) { if (Alive && !SoulAway) shove = speed; }

        /// <summary>An enemy's body is in his way: out of it again, to the side he came from. Only a dash goes through, or he himself while his soul is out.</summary>
        public void KeepOut(in Aabb other, TileMap map, float dt)
        {
            if (!Alive || Ghostly || Current is State.Dash or State.Mantle or State.Grabbed) return;
            var me = Body.Box;
            if (!me.Intersects(other) || me.Bottom - other.Top < 6f) return; // skimming over its head is fine
            float side = me.Center.X != other.Center.X ? MathF.Sign(me.Center.X - other.Center.X) : -Facing;
            float depth = side > 0f ? other.Right - me.Left : me.Right - other.Left;
            Physics.Push(Body, map, side * MathF.Min(depth, 320f * dt)); // faster than he runs, but he never jumps
        }

        // ------------------------------------------------------------------ caught by the leg

        private object grabber;
        private float grabHold, grabSafe, dragTo;

        /// <summary>Someone's hand closes on him: he can do nothing until it lets go. False when it can't hold him now.</summary>
        public bool Grab(object by)
        {
            if (!CanBeHit || grabSafe > 0f || Current == State.Grabbed) return false;
            grabber = by;
            grabHold = 0.12f;
            dragTo = Body.Feet.X;
            Attack = null;
            bufferedAttack = null;
            moveAnim = null;
            ComboStep = 0;
            jumpBufferTimer = dashBufferTimer = 0f;
            Current = State.Grabbed;
            if (by is Enemies.EnemyActor e && e.Body.Feet.X != Body.Feet.X) Facing = e.Body.Feet.X < Body.Feet.X ? -1 : 1;
            return true;
        }

        /// <summary>Call every frame while holding him: he is dragged to this x. False when he is free (hit by another, dead).</summary>
        public bool Drag(object by, float x)
        {
            if (Current != State.Grabbed || grabber != by) return false;
            grabHold = 0.12f; // whoever holds him may die or be struck: then nobody calls this, and he is free
            dragTo = x;
            return true;
        }

        /// <summary>The hand opens. For a while nobody can grab him again.</summary>
        public void LetGo(object by, float safe)
        {
            if (grabber != by) return;
            grabber = null;
            grabSafe = safe;
            if (Current == State.Grabbed) Current = State.Normal;
        }

        private void UpdateGrabbed(float dt)
        {
            grabHold -= dt;
            if (grabHold <= 0f) { LetGo(grabber, 1.5f); return; }
            Body.Velocity.X = Math.Clamp((dragTo - Body.Feet.X) / dt, -260f, 260f);
            if (sprites.Has("hurt")) { var art = sprites.Get("hurt"); Animator.Hold(art, (int)(art.Frames.Length * 0.7f)); } // leaning back against it
        }

        public void TakeHit(in HitInfo hit, Vector2 knockback)
        {
            Health = Math.Max(0, Health - hit.Damage);
            Attack = null;
            bufferedAttack = null;
            moveAnim = null;
            ComboStep = 0;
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
                blinks = true;
                invulnTimer = Data.HurtInvulnerability;
                Animator.Play(sprites.Get("hurt"), restart: true);
                GameEvents.RaisePlayerHurt(Health);
            }
        }

        public void Update(GameInput input, TileMap map, IEnumerable<IHittable> targets, float dt)
        {
            if (input.DashPressed) dashBufferTimer = Data.DashBuffer; // also heard during hitstop, when nothing else moves
            if (dt <= 0f) return;

            bool wasGrounded = Body.Grounded;
            if (Body.Grounded) { coyoteTimer = Data.CoyoteTime; RefreshAir(); }
            else coyoteTimer -= dt;

            jumpBufferTimer = input.JumpPressed ? Data.JumpBuffer : jumpBufferTimer - dt;
            KickedOff = 0;
            FeelWalls(input, map, dt);
            dashCooldownTimer -= dt;
            dashBufferTimer -= dt;
            dashCutTimer -= dt;
            invulnTimer -= dt;
            grabSafe -= dt;
            if (invulnTimer <= 0f) blinks = false;
            bufferTimer -= dt;
            wallJumpLockTimer -= dt;
            landStunTimer -= dt;
            if (Current != State.Attack) comboTimer -= dt;
            if (input.LightAttackPressed) { bufferedAttack = "light"; bufferedUp = input.UpHeld; bufferedDown = input.DownHeld; bufferTimer = 0.25f; }
            if (input.HeavyAttackPressed) { bufferedAttack = "heavy"; bufferTimer = 0.25f; }
            if (bufferTimer <= 0f && Current != State.Attack) bufferedAttack = null; // a press during a swing waits for it (combo)
            if (SoulAway && Soul.Data.BlocksAttacks) bufferedAttack = null; // no soul, no strength to strike

            switch (Current)
            {
                case State.Normal: UpdateNormal(input, map, dt); break;
                case State.WallSlide: UpdateWallSlide(input, dt); break;
                case State.Mantle: UpdateMantle(input, dt); break;
                case State.Attack: UpdateAttack(input, targets, map, dt); break;
                case State.Dash: UpdateDash(targets, map, dt); break;
                case State.SoulCast: UpdateSoulCast(dt); break;
                case State.Grabbed: UpdateGrabbed(dt); break;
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
            if (Current is not (State.Dash or State.Mantle) && !sunk)
            {
                float g = Data.Gravity * (Body.Velocity.Y > 0f ? Data.FallGravityMultiplier : 1f);
                Body.Velocity.Y = MathF.Min(Body.Velocity.Y + g * dt, Data.MaxFallSpeed);
                if (Current == State.WallSlide) Body.Velocity.Y = MathF.Min(Body.Velocity.Y, Data.WallSlideSpeed);
            }

            var before = Body.Velocity;
            if (Current != State.Mantle) Physics.Move(Body, map, dt); // a mantle moves him itself, along a way it knows is free
            if (shove != 0f)
            {
                if (Current is State.Dash or State.Mantle or State.Grabbed) shove = 0f;
                else Physics.Push(Body, map, shove * dt);
                shove = Approach(shove, 0f, 1100f * dt);
            }
            if (Body.Grounded && Current != State.Dash) leapt = false;
            TryMantle(input, map, before);
            if (Body.Grounded || Current == State.Mantle || Current == State.WallSlide || Body.Velocity.Y < 0f) fallStartY = Body.Feet.Y;

            if (!wasGrounded && Body.Grounded)
            {
                LastFallHeight = Body.Feet.Y - lastAirY;
                GameEvents.RaisePlayerLanded();
                if (!mantled) OnLanded(LastFallHeight);
                mantled = false;
            }
            if (!Body.Grounded) lastAirY = fallStartY;
            if (map.HasAcid && !Alive && map.InAcid(Body.Box, Data.Acid.Depth))
            {
                if (!sunk) { sunk = true; GameEvents.RaiseAcidTouched(this, Body.Feet); } // killed over the pool, falls in
                Body.Velocity.X = 0f;
                Body.Velocity.Y = Data.Acid.SinkSpeed;
            }
            if (map.HasAcid && Alive)
            {
                soulGrace -= dt;
                if (map.InAcid(Body.Box, Data.Acid.Depth)) { if (!Ghostly && soulGrace <= 0f) FallInAcid(); }
                else if (Body.Grounded && FirmGround(map)) safeGround = Body.Feet;
            }

            UpdateAnimation(input);
            Animator.Update(Attack != null ? dt * Attack.Data.Speed : dt);
            // the nudge glides too slowly to see; only a dash into a wall and a jump off one need it at once
            bool offWall = Animator.Current?.Name == "wallJump";
            float nudge = ArtNudge(map);
            // flying at a wall: the picture stops there while the body goes the last few pixels
            float glide = nudge * before.X < 0f && MathF.Abs(nudge) > MathF.Abs(artNudge) ? MathF.Abs(before.X) + 20f : 0f;
            artNudge = lastState == State.WallSlide && offWall ? nudge : Approach(artNudge, nudge, MathF.Max(glide, Current == State.Dash || offWall ? 900f : 90f) * dt);
            artLift = Approach(artLift, 0f, 60f * dt);
            lastState = Current;
            Rig?.Follow(Animator.Current?.Name, MathF.Abs(Body.Velocity.X), dt);
            bool wasAway = SoulAway;
            Soul?.Update(Body.Feet + new Vector2(0, -32), dt);
            if (wasAway && !SoulAway && Soul.Data.ProtectsHero) { soulGrace = Soul.Data.ReturnGrace; invulnTimer = MathF.Max(invulnTimer, soulGrace); blinks = true; } // blinks: protection is ending
        }

        // ------------------------------------------------------------------ acid

        private bool sunk; // his body lies in it

        /// <summary>Floor under him and to both sides, with room to stand.</summary>
        private bool FirmGround(TileMap map)
        {
            int row = TileMap.ToTile(Body.Feet.Y + 1f), head = TileMap.ToTile(Body.Feet.Y - Body.Height + 1f);
            for (int x = TileMap.ToTile(Body.Feet.X - Data.Acid.FromEdge); x <= TileMap.ToTile(Body.Feet.X + Data.Acid.FromEdge); x++)
            {
                if (map.Get(x, row) is not (TileKind.Solid or TileKind.OneWay)) return false;
                for (int y = head; y < row; y++) if (map.Get(x, y) == TileKind.Solid) return false;
            }
            return true;
        }

        /// <summary>Costs hearts and puts him back where he last stood safely, so he can never stay in it. With his last heart he dies in it.</summary>
        private void FallInAcid()
        {
            var at = Body.Feet;
            Health = Math.Max(0, Health - Data.Acid.Damage);
            Attack = null;
            bufferedAttack = null;
            moveAnim = null;
            ComboStep = 0;
            jumpBufferTimer = dashBufferTimer = coyoteTimer = wallJumpLockTimer = 0f;
            Body.Velocity = Vector2.Zero;
            GameClock.Hitstop(0.08f);
            GameEvents.RaiseAcidTouched(this, at);
            if (Health <= 0)
            {
                sunk = true; // stays in it and slowly goes under
                Current = State.Dead;
                Animator.Play(sprites.Get("death"), restart: true);
                GameEvents.RaisePlayerDied();
                return;
            }
            Body.Feet = safeGround;
            Body.Grounded = true;
            fallStartY = lastAirY = safeGround.Y;
            Current = State.Hurt;
            hurtTimer = Data.Acid.Stun;
            blinks = true;
            invulnTimer = MathF.Max(invulnTimer, Data.Acid.Blink);
            Animator.Play(sprites.Get("hurt"), restart: true);
            GameEvents.RaisePlayerHurt(Health);
        }

        // ------------------------------------------------------------------ states

        private void UpdateNormal(GameInput input, TileMap map, float dt)
        {
            if (wallJumpAway != 0 && (Body.Grounded || Body.Velocity.X * wallJumpAway <= 0f)) wallJumpAway = 0;
            float move = landStunTimer > 0f ? 0f : input.MoveX;
            int oldFacing = Facing;
            Run(move, 1f, dt);

            // Ground turn: art for the quick turn plays with the old facing, then the hero faces the new way
            if (Body.Grounded && Facing != oldFacing && MathF.Abs(Body.Velocity.X) > 60f && sprites.Has("turn"))
            {
                PlayMove("turn");
                drawFacing = oldFacing;
            }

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
                Jump(-Data.JumpVelocity);
            }
            else if (WantsWallJump(input, map))
            {
                WallJump(-wallSide);
                return;
            }
            else if (jumpBufferTimer > 0f && DoubleJump && airJumpReady && !Body.Grounded && !(Body.Velocity.Y > 0f && FloorWithin(map, Body.Velocity.Y * 0.05f)))
            {
                // the second jump, on wings (a press just above the floor waits for the floor instead)
                airJumpReady = false;
                wallJumpAway = 0;
                wallJumpLockTimer = 0f;
                Jump(-Data.JumpVelocity * Data.AirJump, inAir: true);
            }

            // Variable jump height: let go early to jump lower
            if (!input.JumpHeld && Body.Velocity.Y < 0f && !jumpCutDone)
            {
                Body.Velocity.Y = MathF.Max(Body.Velocity.Y, -Data.JumpVelocity * Data.JumpCutMultiplier);
                jumpCutDone = true;
            }

            if (WantsDash)
            {
                StartDash(input.MoveX);
                return;
            }

            if (TrySoulCast(input)) return;

            // Wall slide: in the air, falling, pushing into a wall
            if (Data.WallSlideSpeed > 0f && !Body.Grounded && Body.Velocity.Y > 0f && Body.WallContact != 0
                && input.MoveX != 0f && MathF.Sign(input.MoveX) == Body.WallContact && sprites.Has("wallSlide")
                && !FloorWithin(map, Data.WallSlideMinHeight) && WallAt(map, Body.WallContact, -Body.Height * 0.6f) && WallAt(map, Body.WallContact, 8f)
                && !map.NoGrip(TileMap.ToTile(Body.Feet.X + Body.WallContact * (Body.Width * 0.5f + 2f)), TileMap.ToTile(Body.Feet.Y - Body.Height * 0.5f)))
            {
                Current = State.WallSlide;
                Facing = Data.WallSlideFacesWall ? Body.WallContact : -Body.WallContact; // which way the skin's slide art looks
                moveAnim = null;
                Animator.Play(sprites.Get("wallSlide"), restart: true);
                return;
            }

            // he may still strike back at the wall side while he flies away from it
            if (bufferedAttack != null && wallJumpAway != 0 && wallJumpLockTimer <= 0f && input.MoveX != 0f)
            {
                Facing = input.MoveX > 0f ? 1 : -1;
                wallJumpAway = 0;
            }
            TryStartBufferedAttack();
        }

        /// <summary>Is there stone right beside him, this far under his feet (negative: above them)? The side of a thin ledge is no wall.</summary>
        private bool WallAt(TileMap map, int side, float y) =>
            map.Get(TileMap.ToTile(Body.Feet.X + side * (Body.Width * 0.5f + 2f)), TileMap.ToTile(Body.Feet.Y + y)) == TileKind.Solid;

        /// <summary>Is there something to land on less than this far under his feet? (Acid is not.)</summary>
        private bool FloorWithin(TileMap map, float distance)
        {
            var box = Body.Box;
            for (int x = TileMap.ToTile(box.Left + 0.1f); x <= TileMap.ToTile(box.Right - 0.1f); x++)
            for (int y = TileMap.ToTile(box.Bottom + 0.1f); y * TileMap.TileSize - box.Bottom < distance; y++)
            {
                var kind = map.Get(x, y);
                if (kind == TileKind.Acid) break;
                if (kind is TileKind.Solid or TileKind.OneWay) return true;
            }
            return false;
        }

        /// <summary>
        /// After moving: did he just miss the top of a ledge he is heading for? Then he gets onto it. Works out of a dash
        /// and when pushing towards the ledge in the air; not while Down is held, and not if his jump still carries him over.
        /// </summary>
        private void TryMantle(GameInput input, TileMap map, Vector2 velocity)
        {
            if (!leapt || velocity.Y > Data.Mantle.MaxFall) return; // walking off an edge and falling are never a mantle
            // an air attack doesn't keep him from a ledge once its blow is out
            bool swung = Current == State.Attack && Attack != null && Animator.Frame > Attack.Data.ActiveFrames[1];
            if (Current is not (State.Normal or State.Dash) && !swung || Body.Grounded || input.DownHeld || Body.DropThroughTimer > 0f) return;
            int dir = Current == State.Dash ? Facing : MathF.Sign(input.MoveX);
            if (Current == State.Normal && TryMantleThrough(input, map, velocity)) return;
            if (dir == 0 || wallJumpLockTimer > 0f) return;

            float half = Body.Width * 0.5f, front = Body.Feet.X + dir * (half + (Body.WallContact == dir ? 1f : 0f));
            int tx = TileMap.ToTile(front), ty = TileMap.ToTile(Body.Feet.Y - 0.1f);
            // the top of what is in front of him: up from his feet, as far as he can reach
            int lowest = ty;
            while (Body.Feet.Y - (ty - 1) * TileMap.TileSize <= Data.Mantle.Reach && map.Get(tx, ty - 1) != TileKind.Empty
                || map.Get(tx, ty) == TileKind.Empty && ty == lowest && Body.Feet.Y - (ty - 1) * TileMap.TileSize <= Data.Mantle.Reach) ty--;
            float top = ty * TileMap.TileSize, below = Body.Feet.Y - top;
            if (below > Data.Mantle.Reach) return;
            var kind = map.Get(tx, ty);
            // stone has to have stopped him; a wooden ledge he has to be entering from its end
            bool ledge = kind == TileKind.Solid && Body.WallContact == dir
                || kind == TileKind.OneWay && map.Get(TileMap.ToTile(Body.Feet.X - dir * half), ty) == TileKind.Empty;
            if (!ledge) return;
            if (velocity.Y < 0f && velocity.Y * velocity.Y / (2f * Data.Gravity) >= below) return; // still rising past it by himself

            var up = new Vector2(Body.Feet.X, top);
            float edge = dir > 0 ? tx * TileMap.TileSize : (tx + 1) * TileMap.TileSize;
            var on = new Vector2(edge + dir * (Data.Mantle.Forward - half), top);
            if ((on.X - up.X) * dir < 0f) on = up;
            GetOnto(up, on, below, dir, velocity, map);
        }

        /// <summary>He jumped straight up under a wooden platform and his feet stay just under its top: up through it, as long as he holds jump, up or a direction.</summary>
        private bool TryMantleThrough(GameInput input, TileMap map, Vector2 velocity)
        {
            if (velocity.Y < 0f || !input.JumpHeld && input.MoveX == 0f && !input.UpHeld) return false; // still rising: he may clear it by himself
            int row = TileMap.ToTile(Body.Feet.Y - 0.1f);
            int x0 = TileMap.ToTile(Body.Feet.X - Body.Width * 0.5f + 0.1f), x1 = TileMap.ToTile(Body.Feet.X + Body.Width * 0.5f - 0.1f);
            for (int y = row; Body.Feet.Y - y * TileMap.TileSize <= Data.Mantle.Reach; y--)
            for (int x = x0; x <= x1; x++)
            {
                if (map.Get(x, y) != TileKind.OneWay) continue;
                var up = new Vector2(Body.Feet.X, y * TileMap.TileSize);
                return GetOnto(up, up, Body.Feet.Y - up.Y, input.MoveX != 0f ? MathF.Sign(input.MoveX) : Facing, velocity, map);
            }
            return false;
        }

        /// <summary>Puts him on the ledge (a hair too low) or starts the pull. False when there is no room up there.</summary>
        private bool GetOnto(Vector2 up, Vector2 on, float below, int dir, Vector2 velocity, TileMap map)
        {
            if (Physics.InStone(Body, map, up - Body.Feet) || Physics.InStone(Body, map, on - Body.Feet)) return false;
            if (Current == State.Attack) EndAttack();

            wallJumpAway = 0;
            if (below <= Data.Mantle.Pop)
            {
                artLift = below;
                Body.Feet = up;
                Body.Velocity = new Vector2(velocity.X, 0f);
                return true;
            }
            if (Current == State.Dash) invulnTimer = MathF.Max(invulnTimer, Data.DashAfterInvulnerability);
            Current = State.Mantle;
            Facing = dir;
            moveAnim = null;
            bufferedAttack = null;
            Body.Velocity = Vector2.Zero;
            mantleTimer = 0f;
            mantleFrom = Body.Feet;
            mantleTo = on;
            Animator.Play(sprites.Get(sprites.Has("mantle") ? "mantle" : "land"), restart: true);
            return true;
        }

        /// <summary>Up beside the ledge first, then over it, so he never passes through its corner.</summary>
        private void UpdateMantle(GameInput input, float dt)
        {
            mantleTimer += dt;
            float k = Data.Mantle.Time > 0f ? Math.Clamp(mantleTimer / Data.Mantle.Time, 0f, 1f) : 1f;
            float rise = Math.Clamp(k / 0.5f, 0f, 1f), over = Math.Clamp((k - 0.5f) / 0.3f, 0f, 1f);
            rise = 1f - (1f - rise) * (1f - rise);
            Body.Feet = new Vector2(MathUtil.Lerp(mantleFrom.X, mantleTo.X, over), MathUtil.Lerp(mantleFrom.Y, mantleTo.Y, rise));
            Body.Velocity = Vector2.Zero;
            bool goesOn = input.MoveX != 0f && MathF.Sign(input.MoveX) == Facing;
            if (k < 1f && !(k > 0.8f && (goesOn || jumpBufferTimer > 0f))) return; // running on or jumping cuts off the standing up
            Body.Feet = mantleTo;
            Current = State.Normal;
            leapt = false;
            mantled = true;
            Body.Velocity.X = goesOn ? Facing * Data.RunSpeed * 0.5f : 0f;
            Body.Velocity.Y = 1f; // the next move sets him down
        }

        private void UpdateWallSlide(GameInput input, float dt)
        {
            // Keep pressing into the wall to stay on it
            int away = Data.WallSlideFacesWall ? -Facing : Facing;
            Body.Velocity.X = Body.WallContact != 0 ? Body.WallContact * 30f : -away * 30f;
            RefreshAir();

            if (jumpBufferTimer > 0f)
            {
                WallJump(away);
                return;
            }

            if (TrySoulCast(input)) return;

            bool stillOnWall = Body.WallContact != 0 && input.MoveX != 0f && MathF.Sign(input.MoveX) == Body.WallContact;
            if (Body.Grounded || !stillOnWall)
            {
                Current = State.Normal;
                return;
            }
            if (WantsDash)
            {
                Current = State.Normal;
                StartDash(Facing);
            }
        }

        /// <summary>
        /// Remembers the wall beside him for a moment, so that a jump pressed just after he let go of it still kicks off.
        /// He doesn't have to be sliding down it: touching it is enough, on the way up as well.
        /// </summary>
        private void FeelWalls(GameInput input, TileMap map, float dt)
        {
            wallTimer -= dt;
            if (Body.Grounded || Data.WallSlideSpeed <= 0f) { wallTimer = 0f; return; }
            int first = Body.WallContact != 0 ? Body.WallContact : input.MoveX < 0f ? -1 : 1;
            foreach (int side in new[] { first, -first })
            {
                // a real wall, from his feet to his chest; the side of a thin platform is none
                if (!WallAt(map, side, -4f) || !WallAt(map, side, -Body.Height * 0.6f)) continue;
                if (map.NoGrip(TileMap.ToTile(Body.Feet.X + side * (Body.Width * 0.5f + 2f)), TileMap.ToTile(Body.Feet.Y - Body.Height * 0.5f))) continue;
                wallSide = side;
                wallTimer = Data.WallCoyote;
                return;
            }
        }

        /// <summary>Jump pressed in the air at a wall he isn't sliding down. With the second jump ready he has to mean the wall: away from it, or falling along it.</summary>
        private bool WantsWallJump(GameInput input, TileMap map)
        {
            if (jumpBufferTimer <= 0f || wallTimer <= 0f || Body.Grounded || coyoteTimer > 0f || wallJumpLockTimer > 0f || !sprites.Has("wallSlide")) return false;
            if (FloorWithin(map, Body.Velocity.Y > 0f ? MathF.Max(6f, Body.Velocity.Y * 0.05f) : 6f)) return false; // the floor is nearer: that jump comes from there
            int push = MathF.Sign(input.MoveX);
            if (push == wallSide && Body.Velocity.Y < 0f)
            {
                // this jump takes him over the top of it anyway: a second press on the way must not throw him back
                float rise = Body.Velocity.Y * Body.Velocity.Y / (2f * Data.Gravity) + Data.Mantle.Reach;
                if (!WallAt(map, wallSide, -rise)) return false;
            }
            if (!DoubleJump || !airJumpReady) return true;
            return push == -wallSide || push == wallSide && Body.Velocity.Y > 0f;
        }

        /// <summary>Up and away from the wall.</summary>
        private void WallJump(int away)
        {
            Current = State.Normal;
            Facing = away;
            KickedOff = -away;
            wallTimer = 0f;
            RefreshAir();
            Body.Velocity.X = away * Data.WallJumpVelocity[0];
            Jump(-Data.WallJumpVelocity[1]);
            wallJumpLockTimer = Data.WallJumpLock;
            wallJumpAway = away;
            if (sprites.Has("wallJump")) PlayMove("wallJump");
        }

        /// <summary>Floor, wall or a pogo: the air dash and the second jump are his again.</summary>
        private void RefreshAir() { airDashesLeft = Data.AirDashes; airJumpReady = true; }

        private void Jump(float velocityY, bool inAir = false)
        {
            leapt = true;
            Body.Velocity.Y = velocityY;
            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
            jumpCutDone = false;
            jumpedFromRun = MathF.Abs(Body.Velocity.X) > 60f;
            PlayMove(inAir && sprites.Has("airJump") ? "airJump" : jumpedFromRun && sprites.Has("jumpRun") ? "jumpRun" : "jump");
            if (inAir) GameEvents.RaisePlayerAirJumped(); else GameEvents.RaisePlayerJumped();
        }

        private void OnLanded(float fallHeight)
        {
            if (Current != State.Normal) return;
            if (fallHeight >= Data.HardLandingHeight && sprites.Has("landHard"))
            {
                PlayMove("landHard");
                landStunTimer = Data.HardLandingStun;
            }
            else if (sprites.Has("land")) PlayMove("land");
        }

        private void Run(float moveX, float control, float dt)
        {
            if (wallJumpLockTimer > 0f) return; // carried by the wall jump
            float target = moveX * Data.RunSpeed * control;
            float accel = Body.Grounded ? (moveX != 0f ? Data.GroundAccel : Data.GroundDecel) : Data.AirAccel;
            if (Body.Grounded && moveX == 0f && moveAnim == "runStop" && Data.SkidDecel > 0f) accel = Data.SkidDecel; // slide a little while skidding
            Body.Velocity.X = Approach(Body.Velocity.X, target, accel * dt);
            if (moveX != 0f && Current == State.Normal && wallJumpAway == 0) Facing = MathF.Sign(moveX) > 0 ? 1 : -1;
        }

        /// <summary>Which attack a buffered press means right now (combo step, up-slash, air or down-air).</summary>
        private AttackData ChooseAttack()
        {
            if (bufferedAttack == "heavy") return Usable("heavy");

            if (bufferedUp && Usable(Data.UpAttack) is { } up) return up;
            if (!Body.Grounded)
            {
                if (bufferedDown && Usable(Data.DownAirAttack) is { } down) return down;
                if (Usable(Data.AirAttack) is { } air) return air;
            }

            var combo = Data.LightCombo;
            if (combo == null || combo.Count == 0) return Usable("light");
            if (comboTimer <= 0f) ComboStep = 0;
            for (int tries = 0; tries < combo.Count; tries++)
            {
                var a = Usable(combo[ComboStep % combo.Count]);
                if (a != null) return a;
                ComboStep = (ComboStep + 1) % combo.Count; // skin has no art for this step: skip it
            }
            return null;
        }

        /// <summary>The attack, if it exists and the current skin has art and a hitbox for it.</summary>
        private AttackData Usable(string id)
        {
            if (string.IsNullOrEmpty(id) || !Data.Attacks.TryGetValue(id, out var a)) return null;
            if (a.Hitbox == null || !sprites.Has(a.Anim)) return null;
            return a;
        }

        private void TryStartBufferedAttack()
        {
            if (bufferedAttack == null) return;
            var attack = ChooseAttack();
            if (attack == null) { bufferedAttack = null; return; }
            if (!Body.Grounded && !attack.AllowedInAir) return;

            bool isCombo = Data.LightCombo != null && Data.LightCombo.Contains(attack.Id);
            if (isCombo) ComboStep = (ComboStep + 1) % Data.LightCombo.Count;

            bufferedAttack = null;
            moveAnim = null;
            Attack = new AttackInstance(attack, this);
            Current = State.Attack;
            Body.Velocity.X += Facing * attack.Lunge;
            Animator.Play(sprites.Get(attack.Anim), restart: true);
            GameEvents.RaisePlayerAttackStarted(attack.Id);
        }

        private void UpdateAttack(GameInput input, IEnumerable<IHittable> targets, TileMap map, float dt)
        {
            // A dash cuts off any attack at any moment, so you can always dodge
            if (WantsDash)
            {
                EndAttack();
                StartDash(input.MoveX);
                return;
            }
            if (WantsWallJump(input, map)) // so does a kick off a wall
            {
                EndAttack();
                WallJump(-wallSide);
                return;
            }
            Run(input.MoveX, Attack.Data.MoveControl, dt);

            if (Attack.IsActiveOnFrame(Animator.Frame))
            {
                int hits = Attack.Resolve(Body.Feet, Facing, targets, map, Body.Box);
                if (Attack.Blocked) Body.Velocity.X = -Facing * Data.BlockedRecoil; // his blade bounces off a shield
                if (hits > 0 && Attack.Data.Pogo > 0f)
                {
                    // Down-air pogo: bounce off what you hit
                    Body.Velocity.Y = -Attack.Data.Pogo;
                    jumpCutDone = true;
                    leapt = true;
                    RefreshAir();
                }
            }

            // never before the swing has had its chance to hit, whatever cancelAt says
            bool canCancel = Animator.Progress >= Attack.Data.CancelAt && Animator.Frame > Attack.Data.ActiveFrames[0];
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
            comboTimer = Data.ComboWindow; // a press soon after continues the chain
        }

        private bool WantsDash => dashBufferTimer > 0f && dashCooldownTimer <= 0f && (Body.Grounded || airDashesLeft > 0);

        private void StartDash(float moveX)
        {
            dashBufferTimer = 0f;
            bufferedAttack = null; // a swing queued before the dodge is dropped
            if (moveX != 0f) Facing = moveX > 0 ? 1 : -1;
            wallJumpAway = 0;
            if (!Body.Grounded) airDashesLeft--;
            leapt = true;
            Current = State.Dash;
            moveAnim = null;
            dashTimer = Data.DashTime;
            dashExtra = 0f;
            dashCooldownTimer = Data.DashCooldown;
            Body.Velocity = new Vector2(Facing * Data.DashSpeed, 0f);
            bool canCut = dashCutTimer <= 0f && !(SoulAway && Soul.Data.BlocksAttacks);
            dashCut = canCut && Data.DashAttack != null && Data.Attacks.TryGetValue(Data.DashAttack, out var cut) && cut.Damage > 0 ? new AttackInstance(cut, this) : null;
            Animator.Play(sprites.Get("dash"), restart: true);
            GameEvents.RaisePlayerDashed();
        }

        /// <summary>E: let the soul go. Works on the ground, in the air and on a wall.</summary>
        private bool TrySoulCast(GameInput input)
        {
            if (!input.SoulPressed || Soul == null || !Soul.Ready) return false;
            Current = State.SoulCast;
            soulSpawned = false;
            moveAnim = null;
            Animator.Play(sprites.Get(Soul.Data.CastAnim), restart: true);
            return true;
        }

        private void UpdateSoulCast(float dt)
        {
            if (Body.Grounded) Run(0f, 0f, dt); // in the air he keeps flying the way he was
            if (!soulSpawned && Animator.Frame >= Soul.Data.ReleaseFrame)
            {
                soulSpawned = true;
                var o = Soul.Data.SpawnOffset;
                Soul.Release(Body.Feet + new Vector2(Facing * o[0], o[1]), Facing);
                GameEvents.RaiseSoulReleased();
            }
            // in the air the kneeling ends as soon as the soul is out, and he can steer again
            if (Animator.Finished || soulSpawned && !Body.Grounded && Animator.Frame >= Soul.Data.ReleaseFrame + 2) Current = State.Normal;
        }

        private void UpdateDash(IEnumerable<IHittable> targets, TileMap map, float dt)
        {
            dashTimer -= dt;
            Body.Velocity.Y = 0f;
            if (dashCut != null && dashCut.Resolve(Body.Feet, Facing, targets, map, Body.Box) > 0) dashCutTimer = Data.DashCutCooldown;
            // Never stop inside an enemy: keep phasing through (even a boss) until clear, within a limit
            if (dashTimer <= 0f && dashExtra < Data.DashPhaseExtra && OverlapsEnemy(targets))
            {
                dashExtra += dt;
                return;
            }
            if (dashTimer <= 0f)
            {
                invulnTimer = MathF.Max(invulnTimer, Data.DashAfterInvulnerability);
                Current = State.Normal;
                Body.Velocity.X = Facing * Data.RunSpeed;
            }
        }

        private bool OverlapsEnemy(IEnumerable<IHittable> targets)
        {
            var box = Body.Box;
            foreach (var t in targets) if (t.CanBeHit && t.Hurtbox.Intersects(box)) return true;
            return false;
        }

        // ------------------------------------------------------------------ animation

        private void PlayMove(string name)
        {
            if (!sprites.Has(name)) { moveAnim = null; return; }
            moveAnim = name;
            Animator.Play(sprites.Get(name), restart: true);
        }

        private void UpdateAnimation(GameInput input)
        {
            if (Current != State.Normal) { moveAnim = null; return; } // attack/dash/hurt/wall chose their own

            bool grounded = Body.Grounded;
            float speedX = MathF.Abs(Body.Velocity.X);
            bool wantsMove = input.MoveX != 0f && landStunTimer <= 0f;

            // about to slide down a wall: no fall pose for the few frames before it
            bool toWall = !grounded && Body.WallContact != 0 && MathF.Sign(input.MoveX) == Body.WallContact;

            // A one-shot movement animation keeps playing until it ends or something more important happens
            if (moveAnim != null)
            {
                bool airMove = moveAnim is "jump" or "jumpRun" or "wallJump" or "airJump";
                // a low hop, or a jump that ends at a ceiling: the legs still finish coming up, instead of flipping to the fall at once
                if (moveAnim is "jump" or "jumpRun" or "airJump" && !grounded && !Animator.Finished && Body.Velocity.Y < 160f) return;
                bool interrupted = airMove
                    ? grounded || Body.Velocity.Y > (toWall ? 1f : -60f)                     // reached the apex or landed
                    : !grounded                                              // ground moves end when leaving the ground
                      || (moveAnim is "land" or "runStop") && wantsMove      // moving cancels a landing/skid
                      || moveAnim == "runStart" && !wantsMove;
                if (airMove && !grounded && Animator.Finished && Body.Velocity.Y < (toWall ? 1f : -60f)) return; // hold last rising frame
                if (!interrupted && !Animator.Finished) return;
                if (moveAnim == "turn") drawFacing = 0;
                moveAnim = null;
            }

            string previous = Animator.Current?.Name;
            if (!grounded)
            {
                if (Body.Velocity.Y < (toWall ? 1f : -60f)) Animator.Play(sprites.Get(jumpedFromRun && sprites.Has("jumpRun") ? "jumpRun" : "jump"));
                else if (Body.Velocity.Y < 90f && sprites.Has("apex")) Animator.Play(sprites.Get("apex"));
                else Animator.Play(sprites.Get("fall"));
                return;
            }

            if (wantsMove && speedX > 10f)
            {
                // Starting from standing: a short push-off before the run loop
                if (previous is "idle" or "land" or "runStop" && sprites.Has("runStart")) { PlayMove("runStart"); return; }
                Animator.Play(sprites.Get("run"));
            }
            else if (speedX > 90f && previous == "run" && sprites.Has("runStop"))
                PlayMove("runStop"); // let go while running: skid to a stop
            else if (speedX > 10f && previous == "run")
                Animator.Play(sprites.Get("run"));
            else
                Animator.Play(sprites.Get("idle"));
        }

        /// <summary>Where the feet are drawn: his body, moved a little so that sword and coat stay out of a wall next to him.</summary>
        public Vector2 ArtFeet => Current == State.Mantle && Data.Mantle.Hang > 0f ? MantleFeet : Body.Feet + new Vector2(artNudge, artLift);
        private float artNudge;
        private State lastState;

        /// <summary>
        /// The mantle is drawn from where he ends up standing, so that his hand and knee stay on the edge. He catches it from
        /// wherever he was: that difference melts away in the first third.
        /// </summary>
        private Vector2 MantleFeet
        {
            get
            {
                float k = Math.Clamp(mantleTimer / (Data.Mantle.Time * 0.33f), 0f, 1f), left = 1f - k * k * (3f - 2f * k);
                return mantleTo + new Vector2(0f, mantleFrom.Y - mantleTo.Y - Data.Mantle.Hang) * left;
            }
        }
        private const float MaxArtNudge = 20f;

        private float ArtNudge(TileMap map)
        {
            var anim = Animator.Current;
            if (Body.Grounded && Current != State.Dash || anim == null || Current is not (State.Normal or State.Dash)) return 0f;
            var (front, back) = anim.ReachOf(Animator.Frame);
            float right = Facing > 0 ? front : back, left = Facing > 0 ? back : front;
            float inRight = right - Free(1, right), inLeft = left - Free(-1, left);
            if (inRight > 0f == inLeft > 0f) return 0f; // free, or squeezed from both sides
            return inRight > 0f ? -MathF.Min(inRight, MaxArtNudge) : MathF.Min(inLeft, MaxArtNudge);

            // free pixels between the feet and the nearest wall: stone from his chest down past his belt. The side of a ledge
            // he just stepped off is no wall yet
            float Free(int side, float reach)
            {
                float free = reach;
                for (int ty = TileMap.ToTile(Body.Feet.Y - Body.Height + 0.1f); ty <= TileMap.ToTile(Body.Feet.Y - Body.Height * 0.5f); ty++)
                    for (int tx = TileMap.ToTile(Body.Feet.X), n = 0; n < 6; n++, tx += side)
                        if (map.Get(tx, ty) == TileKind.Solid)
                        {
                            // ledges and blocks he jumps past are no wall: only stone that goes on above and below him
                            if (map.Get(tx, ty - 2) != TileKind.Solid || map.Get(tx, ty + 2) != TileKind.Solid) break;
                            free = MathF.Min(free, side > 0 ? tx * TileMap.TileSize - Body.Feet.X : Body.Feet.X - (tx + 1) * TileMap.TileSize);
                            break;
                        }
                return free;
            }
        }

        public void Draw(PixelRenderer r)
        {
            if (Look(out int facing, out var tint)) r.DrawSprite(Animator, ArtFeet, facing, tint);
        }

        /// <summary>Draws the painted rig, smooth, at window resolution (call between FlushCanvas and EndPainted).</summary>
        public void DrawRig(PixelRenderer r)
        {
            if (Rig != null && Look(out int facing, out var tint)) Rig.Draw(r, Body.Feet, facing, tint);
        }

        /// <summary>Which way to draw him and in what colour; false while he blinks out after a hit.</summary>
        private bool Look(out int facing, out Stride.Core.Mathematics.Color tint)
        {
            facing = moveAnim == "turn" && drawFacing != 0 ? drawFacing : Facing;
            tint = Current == State.Dash ? new Stride.Core.Mathematics.Color(255, 230, 180) : Stride.Core.Mathematics.Color.White;
            if (SoulAway && Current != State.SoulCast && Current != State.Dash) tint = new Stride.Core.Mathematics.Color(120, 150, 165, 165); // a hollow, see-through shell
            // Blink while invulnerable after a hit
            return !(blinks && invulnTimer > 0f && Current != State.Hurt && (int)(invulnTimer * 14f) % 2 == 0);
        }

        private static float Approach(float value, float target, float maxDelta)
        {
            if (value < target) return MathF.Min(value + maxDelta, target);
            return MathF.Max(value - maxDelta, target);
        }
    }
}
