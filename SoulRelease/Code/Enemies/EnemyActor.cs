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
        /// <summary>Everyone alive, so climbers can spread out instead of queueing at one spot (null in some tests).</summary>
        public List<EnemyActor> Enemies;
        /// <summary>Can the hero get to where someone here stands or would land? (null: everywhere)</summary>
        public Func<Vector2, bool> HeroCanGo;
        /// <summary>Is this place in the picture? (null: no camera)</summary>
        public Func<Vector2, bool> OnScreen;
        /// <summary>Called up this frame, by whom: the game puts them in the fight once everybody has moved.</summary>
        public readonly List<(string Id, Vector2 Feet, EnemyActor Master)> Summoned = new();

        private readonly Dictionary<(float, float, float, float, float, bool), NavGraph> navs = new();
        private TileMap navMap;
        private int navVersion;
        /// <summary>Path graph for walkers with this jump (built once per map and kind of jumper).</summary>
        public NavGraph NavFor(float jumpVelocity, float gravity, float leapSpeed, float bodyHeight = 32f, float bodyWidth = 20f, bool hero = false)
        {
            if (navMap != Map || navVersion != Map.Version) { navs.Clear(); navMap = Map; navVersion = Map.Version; }
            var key = (jumpVelocity, gravity, leapSpeed, bodyHeight, bodyWidth, hero);
            if (!navs.TryGetValue(key, out var g)) navs[key] = g = new NavGraph(Map, jumpVelocity, gravity, leapSpeed, bodyHeight, bodyWidth, hero);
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
    ///   "chaser" - Ghoul, Husks: runs at the player, jumps up / drops down platforms, melee attack (the Husks' other moves: EnemyActor.Husk.cs)
    ///   "shieldbearer" - holds its shield up, waits, strikes, backs off (EnemyActor.Shield.cs)
    ///   "flier"  - Wraith: floats to a spot near the player, swoops through them, vanishes and comes back elsewhere (EnemyActor.Wraith.cs)
    ///   "caster" - Bone Caster: keeps its distance and fires projectiles
    ///   "crawler" - Grave Crawler: patrols its floor edge to edge; chases only while it can see you; pulls you in by the leg (EnemyActor.Grab.cs)
    ///   "seraph" - the Hollow Seraph, boss of the abbey (EnemyActor.Seraph.cs, with its room in SeraphFight.cs)
    ///   "spitter" - Spitting Skull: hovers beside and above you and spits; stone stops it (EnemyActor.Skull.cs)
    ///   "ravager" - Ravager: runs you down, backs off from your swings, strikes after them (EnemyActor.Ravager.cs)
    ///   "healer" - Censer Nun: keeps away from you; everyone near her heals (EnemyActor.Support.cs)
    ///   "summoner" - Bone Priest: keeps away from you and raises the dead (EnemyActor.Support.cs)
    ///   "wallcrawler" - Tomb Mite: circles the ledge it lives on (paces the ground); ignores you
    /// </summary>
    public sealed partial class EnemyActor : IHittable
    {
        public enum State { Spawning, Idle, Chase, Attack, Climb, Hurt, Dead }

        public readonly EnemyData Data;
        public readonly Body2D Body;
        public readonly Animator Animator = new();
        public State Current { get; private set; } = State.Spawning;
        public int Facing { get; set; } = -1;
        public int Health { get; internal set; }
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
        private int routeTaste = Random.Shared.Next(); // which climbing spots it fancies; new after every landing
        private NavGraph.Segment goal; // the platform it believes its target is on
        private float goalTimer;
        private bool lunged, struck;
        private bool splashed;
        /// <summary>Where a heavy blow has just come down on the floor (for one step).</summary>
        public Vector2? SlamAt { get; private set; }
        private float wanderTimer, wanderFor = 3f;
        private bool wasGrounded = true;
        private float stuckBelowTimer; // how long the target has stayed out of reach above us

        // crawler
        public bool Aggro { get; private set; }
        private float lostTimer, spotMark, lostMark;
        private int patrolDir = 1;
        private float blockedTimer; // how long another enemy has stood in its way
        private bool waiting; // standing as close as it can get to a target out of reach
        private bool nearLeft, nearRight; // another enemy is touching it on that side (set by Separate)
        private float turnTimer;

        // wallcrawler (mite): a point on the surface, the surface normal (away from stone), direction around
        private Vector2 surf;   // where it is on the tile grid
        private Vector2 cling;  // the same spot on the drawn surface
        private Int2 normal = new(0, -1);
        private int around = 1;
        private bool paceOnly, wallInit;
        /// <summary>For tests: the current path move.</summary>
        public string NavDebug => navMove == null ? "direct" : $"{navMove.Kind} to floor {navMove.To.Floor} [{navMove.To.X0}-{navMove.To.X1}] from x {navMove.FromMin:0}-{navMove.FromMax:0} land {navMove.LandX:0}";

        /// <summary>True while this enemy is chasing the released soul instead of the hero.</summary>
        public bool Lured { get; private set; }

        /// <summary>It always knows where the hero is (Wraith, bosses), or has seen him and is after him now.</summary>
        private bool KnowsHero => Data.Brain is not ("wallcrawler" or "dummy") && (Aggro || !Data.NeedsSight && Data.Brain != "crawler");

        /// <summary>Called when the hero releases the soul: chase it for a while, if it is near and sees it (EnemyActor.Soul.cs).</summary>
        public void Lure(SoulData soul, float maxSeconds = float.MaxValue)
        {
            float t = Data.LureTime ?? (Data.Boss ? soul.BossLureTime : soul.LureTime);
            lureTimer = MathF.Min(t, maxSeconds);
            drawn = false;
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

        public Aabb Hurtbox => Data.Seraph != null ? SeraphBox : Data.Hurtbox != null ? Aabb.FromFeet(Body.Feet, Data.Hurtbox, Facing) : Body.Box;
        public bool CanBeHit => Current != State.Dead && Current != State.Spawning && !hidden && !Staged;
        public bool Alive => Current != State.Dead;
        /// <summary>The corpse is fading away (it turns to ash, see WorldEffects).</summary>
        public bool Crumbling => Current == State.Dead && Animator.Finished && timer > Data.CorpseTime - FadeTime;
        private float FadeTime => MathF.Min(Data.Boss ? 0.9f : 0.5f, Data.CorpseTime); // a huge corpse takes longer to fall apart
        /// <summary>0..1: how far a dying spirit has dissolved. Its death art melts away from the hem up, from frame 4 on.</summary>
        public float Dissolved => Current != State.Dead || !Data.Flying || Data.DeathLandFrame > 0 || Animator.Frame < 4 ? 0f : Math.Clamp(Animator.Progress * 1.2f - 0.2f, 0.05f, 1f);

        public void TakeHit(in HitInfo hit, Vector2 knockback)
        {
            var feel = FeelData.Current;
            Health -= hit.Damage;
            hopping = false;
            veilTimer = 0f; // a blow finds it in the dark: it shows again
            if (Data.NeedsSight || Data.Brain == "crawler") { Alert(); calls = true; }
            if (Data.Ravager != null) RavagerHit();
            flashTimer = feel.EnemyFlash.Time;
            if (Data.Shield != null && Attack != null) SwingDone(); // hit in its own swing: a moment to hit it again
            Body.Velocity += knockback * Data.KnockbackScale * feel.EnemyKnockback.Scale * (Health <= 0 ? feel.EnemyKnockback.KillScale : 1f);
            if (Data.Seraph == null && hit.Attacker is PlayerController p && Current != State.Attack) Facing = p.Body.Feet.X < Body.Feet.X ? -1 : 1;

            if (Health <= 0)
            {
                Current = State.Dead;
                Attack = null;
                timer = 0f;
                Body.Flying = false; // fliers drop to the ground when they die
                Animator.Play(sprites.Get("death"), restart: true);
                GameEvents.RaiseEnemyDied(this);
            }
            else if (!Data.Boss && !Poised && (Data.KnockbackScale > 0.4f || hit.Damage >= 3))
            {
                // Light enemies flinch; heavy ones only flinch from heavy blows (and keep swinging otherwise).
                Current = State.Hurt;
                attackCooldown = MathF.Max(attackCooldown, 0.35f); // a moment before it strikes back
                Attack = null;
                Animator.Play(sprites.Get("hurt"), restart: true);
            }
        }

        public void Update(EnemyContext ctx, float dt)
        {
            if (dt <= 0f || Staged) return;
            SlamAt = null;
            flashTimer -= dt;
            attackCooldown -= dt;
            jumpCooldown -= dt;
            openTimer -= dt;
            dashCooldown -= dt;
            if (Current != State.Attack) Holding = dashing = false;
            UpdateVeil(dt);
            if (rise != null && (riseTime += dt) > MathF.Max(rise.Get("back").Duration, rise.Get("front").Duration) && Current != State.Spawning) rise = null;

            // Pick a target: the soul while lured, otherwise the hero
            var target = PickTarget(ctx, dt);

            if (Data.Seraph != null && Current != State.Dead) { UpdateSeraph(target, dt); return; }

            float moveX = 0f;
            switch (Current)
            {
                case State.Spawning:
                    timer -= dt;
                    if (timer <= 0f) Current = Data.Brain == "dummy" ? State.Idle : State.Chase;
                    if (timer <= 0f && Master != null) Alert(); // the priest saw him for it
                    if (Data.Brain == "wallcrawler") UpdateWallCrawler(ctx.Map, 0f); // settle onto its surface
                    break;

                case State.Idle:
                    Facing = target.Feet.X < Body.Feet.X ? -1 : 1;
                    Animator.Play(sprites.Get("idle"));
                    break;

                case State.Chase:
                    switch (Data.Brain)
                    {
                        case "flier": UpdateFlier(ctx, target, dt); break;
                        case "caster": moveX = UpdateCaster(ctx, target, dt); break;
                        case "shieldbearer": moveX = UpdateShieldbearer(ctx, target, ctx.Player, dt); break;
                        case "crawler": moveX = UpdateCrawler(ctx, target, dt); break;
                        case "wallcrawler": UpdateWallCrawler(ctx.Map, dt); break;
                        case "spitter": UpdateSpitter(ctx.Map, target, dt); break;
                        case "ravager": moveX = UpdateRavager(ctx, target, dt); break;
                        case "healer": moveX = UpdateHealer(ctx, target, dt); break;
                        case "summoner": moveX = UpdateSummoner(ctx, target, dt); break;
                        default: moveX = UpdateChaser(ctx, target, dt); break;
                    }
                    break;

                case State.Attack:
                    if (Data.Summon != null && Attack != null) UpdateSummon(ctx, target, dt);
                    else if (Holding) UpdateHold(ctx, dt);
                    else if (dashing) UpdateDash(ctx, target, dt);
                    else if (huskMove != null && (huskMove == Data.Husk.Charge || huskMove == Data.Husk.Leap)) UpdateHuskMove(ctx, target, dt);
                    else UpdateAttack(ctx, target);
                    break;

                case State.Climb: UpdateClimb(dt); break;

                case State.Hurt:
                    if (Animator.Finished || evading && Animator.Time > 0.09f) Current = Data.Brain == "dummy" ? State.Idle : State.Chase;
                    break;

                case State.Dead:
                    // art that ends as a heap on the floor waits in the air for the floor
                    if (Data.DeathLandFrame > 0 && !Body.Grounded && Animator.Frame >= Data.DeathLandFrame - 1) Animator.Hold(Animator.Current, Data.DeathLandFrame - 1);
                    if (Animator.Finished) timer += dt;
                    if (timer > Data.CorpseTime) Remove = true;
                    break;
            }

            spotMark -= dt; lostMark -= dt;
            if (Data.Brain != "wallcrawler" || Current == State.Dead) Move(ctx, moveX, dt);
            LeaveSmoke(ctx, dt);
            Gait(dt);
            Animator.Update(dt);
        }

        // ------------------------------------------------------------------ brains

        /// <summary>Sideways speed of a path jump (a leap, faster than walking).</summary>
        private float LeapSpeed => Data.LeapSpeed > 0f ? Data.LeapSpeed : Data.MoveSpeed * 1.7f;

        private float UpdateChaser(EnemyContext ctx, Target target, float dt)
        {
            if (!target.Valid) { Animator.Play(sprites.Get("idle")); return 0f; }

            if (Data.NeedsSight && Data.Ravager == null && Data.Shield == null && !Notices(ctx.Map, target, dt) && Body.Grounded) return Wander(ctx.Map, dt);

            float dx = target.Feet.X - Body.Feet.X;
            float dy = target.Feet.Y - Body.Feet.Y; // > 0: player is below
            bool landed = Body.Grounded && !wasGrounded;
            wasGrounded = Body.Grounded;

            if (Body.Grounded || navMove != null) hopping = false;
            else if (hopping && Body.WallContact == 0)
            {
                Body.Velocity.X = Facing * hopSpeed;
                Animator.Play(sprites.Get(Body.Velocity.Y < 0f && sprites.Has("jump") ? "jump" : sprites.Has("fall") ? "fall" : "run"));
                return Facing;
            }

            // In the air (jumping or falling): steer to where the current move lands, else keep going
            if (!Body.Grounded)
            {
                if (BeginClimb(ctx.Map)) return 0f;
                float airX = navMove != null ? navMove.LandX - Body.Feet.X : dx;
                float m = MathF.Abs(airX) > 4f ? MathF.Sign(airX) : 0f;
                if (navMove != null && navMove.Kind == NavGraph.Move.Jump)
                {
                    // a leap: carry straight to the landing spot, slowing as it gets close. Onto a solid top it stays
                    // beside it until its feet are above it, or it would bang its head on the underside
                    var to = navMove.To; float brake = 6f; // slows down near where it lands, but gets beside a solid top at full speed
                    if (!to.OneWay && Body.Feet.Y > to.FeetY - 2f)
                    {
                        float half = Body.Width * 0.5f + 1f, x = Body.Feet.X;
                        if (x <= to.Left - half + 2f && navMove.LandX > x) { airX = MathF.Min(navMove.LandX, to.Left - half) - x; brake = 30f; }
                        else if (x >= to.Right + half - 2f && navMove.LandX < x) { airX = MathF.Max(navMove.LandX, to.Right + half) - x; brake = 30f; }
                    }
                    Body.Velocity.X = MathF.Sign(airX) * MathF.Min(navMove.Speed > 0f ? navMove.Speed : LeapSpeed, MathF.Abs(airX) * brake);
                    if (m != 0f) Facing = (int)m;
                    Animator.Play(sprites.Get(Body.Velocity.Y < 0f && sprites.Has("jump") ? "jump" : sprites.Has("fall") ? "fall" : "run"));
                    return 0f;
                }
                if (navMove == null && m != 0f && AcidAhead(ctx.Map, (int)m, 10f)) m = 0f; // knocked about over a pool: don't steer into it
                if (m != 0f && (MathF.Abs(airX) > 12f || navMove == null)) Facing = (int)m; // a little past the spot: no turning round for that
                Animator.Play(sprites.Get(Body.Velocity.Y < 0f && sprites.Has("jump") ? "jump" : sprites.Has("fall") ? "fall" : "run"));
                return m;
            }
            if (landed) { navMove = null; repathTimer = 0f; routeTaste = Random.Shared.Next(); if (sprites.Has("land")) { Animator.Play(sprites.Get("land"), restart: true); } }

            if (Data.Husk != null && BeginHuskMove(ctx, target, dt)) return 0f;

            bool sameLevel = MathF.Abs(dy) < 24f;
            // At full run: strike without breaking stride
            if (sameLevel && attackCooldown <= 0f && Data.RunAttack != null && sprites.Has(Data.RunAttack.Anim) && MathF.Abs(dx) <= Data.RunAttackRange && MathF.Abs(dx) > Data.AttackRange * 0.8f
                && Body.Velocity.X * dx > 0f && MathF.Abs(Body.Velocity.X) > Data.MoveSpeed * 0.7f && InView(ctx.Map, target.Center))
            {
                Facing = dx < 0 ? -1 : 1;
                StartAttack(Data.RunAttack);
                return 0f;
            }
            if (sameLevel && MathF.Abs(dx) <= Data.AttackRange && attackCooldown <= 0f && Data.Attack != null && InView(ctx.Map, target.Center))
            {
                Facing = dx < 0 ? -1 : 1;
                StartAttack();
                if (Data.Attack.LungeFrame < 0) Body.Velocity.X = Facing * Data.Attack.Lunge;
                return 0f;
            }

            if (Data.Husk != null && attackCooldown <= 0f && BlowReaches(ctx, target))
            {
                Facing = dx < 0 ? -1 : 1;
                StartAttack();
                return 0f;
            }

            // On a ledge over its head: the blow goes up there, through the ledge if need be
            if (Data.AttackAbove > 0f && dy <= -24f && dy > -Data.AttackAbove && MathF.Abs(dx) <= Data.AttackRange * 0.8f && attackCooldown <= 0f && Data.Attack != null)
            {
                Facing = dx < 0 ? -1 : 1;
                StartAttack();
                return 0f;
            }

            // Find the way: which platform are we on, which is the target on, what's the next move?
            var nav = ctx.NavFor(Data.NavJump, Data.Gravity, LeapSpeed, Body.Height, Body.Width);
            var mine = nav.SegmentAt(Body.Feet, true, Body.Width * 0.5f);
            // standing right on a floor line counts as standing there, even with its middle past the edge
            bool standing = MathF.Abs(target.Feet.Y - MathF.Round(target.Feet.Y / TileMap.TileSize) * TileMap.TileSize) < 1.5f;
            var theirs = Goal(nav.SegmentAt(target.Feet, standing, 9f), dt);
            repathTimer -= dt;
            if (repathTimer <= 0f || navMove == null)
            {
                navMove = nav.NextMove(mine, theirs, Body.Feet.X, target.Feet.X, Data.MoveSpeed, (l, first) => RouteExtra(ctx, l, first));
                repathTimer = 0.3f;
                // Can't get up there, but its blow can: go and stand underneath
                for (float down = TileMap.TileSize * 2; navMove == null && theirs != mine && down < Data.AttackAbove; down += TileMap.TileSize)
                    if (nav.SegmentAt(new Vector2(target.Feet.X, (MathF.Round(target.Feet.Y / TileMap.TileSize) * TileMap.TileSize) + down), true, 9f) is { } under)
                    {
                        if (under != mine) navMove = nav.NextMove(mine, under, Body.Feet.X, target.Feet.X, Data.MoveSpeed, (l, first) => RouteExtra(ctx, l, first));
                        break;
                    }
            }

            float moveX;
            bool backing = false;
            // Target hanging above this platform where we can't get (e.g. a ledge too tight to stand on)?
            stuckBelowTimer = navMove == null && theirs == mine && dy < -40f ? stuckBelowTimer + dt : 0f;
            if (navMove == null && mine != null && (theirs != mine || stuckBelowTimer > 0.6f) && Body.Grounded)
            {
                // No way to reach the target from here (too high, or a Husk that can't jump): come as close as
                // this platform allows and wait there, facing it, until it comes down or a way opens up.
                // Starts walking only when the spot is well away, so it doesn't shuffle as the target moves.
                float half = Body.Width * 0.5f + 2f;
                float spot = Math.Clamp(target.Feet.X, MathF.Min(mine.Left + half, mine.Right - half), MathF.Max(mine.Left + half, mine.Right - half));
                float off = spot - Body.Feet.X;
                if (MathF.Abs(off) > 14f) waiting = false; else if (MathF.Abs(off) < 4f) waiting = true;
                moveX = waiting || Cramped(ctx.Map) || EdgeAhead(ctx.Map, MathF.Sign(off) >= 0 ? 1 : -1) ? 0f : MathF.Sign(off);
                if (moveX == 0f && MathF.Abs(dx) > 2f) Facing = dx < 0 ? -1 : 1;
            }
            else if (navMove == null || mine == null)
            {
                // Same platform (or no known way): run straight at it
                float gap = MathF.Abs(dx);
                moveX = gap > Data.AttackRange * 0.7f ? MathF.Sign(dx) : 0f;
                if (Data.Standoff > 0f && sameLevel && mine != null && !target.IsSoul)
                {
                    // Right after a strike: step back out of reach until it is ready again
                    if (attackCooldown > 0f && gap < Data.Standoff + 8f)
                    {
                        int away = dx < 0f ? 1 : -1;
                        backing = gap < Data.Standoff - 6f && !EdgeAhead(ctx.Map, away, 6f) && !WallAhead(ctx.Map, away, 4f);
                        moveX = backing ? away * Data.StalkSpeed : 0f;
                    }
                }
                if (mine != null && theirs == mine && sameLevel && !target.IsSoul && !backing && moveX != 0f && BeginHop(ctx.Map, dx, dt)) return MathF.Sign(dx);
                if (mine == null && Body.WallContact != 0 && moveX != 0f && Data.CanJump && jumpCooldown <= 0f)
                {
                    Body.Velocity.Y = -Data.JumpVelocity; // unknown spot: hop over the obstacle
                    jumpCooldown = 0.6f;
                }
            }
            else
            {
                float x = Body.Feet.X;
                // Already past the take-off spot on the way to where the move lands? Then just keep going,
                // never turn back (turning back here made ghouls shuffle left-right at ledge ends).
                bool past = (x > navMove.FromMax + 2f && navMove.LandX > navMove.FromMax) || (x < navMove.FromMin - 2f && navMove.LandX < navMove.FromMin);
                // under a solid top it can't jump onto: that is not "past", it has to go back out to the take-off spot
                if (navMove.Kind == NavGraph.Move.Jump && !navMove.To.OneWay && x > navMove.To.Left - Body.Width * 0.5f && x < navMove.To.Right + Body.Width * 0.5f) past = false;
                // too far past the take-off spot to still jump: go back for it, or it walks off the edge and climbs up again,
                // or turns round and round under the spot where it would land
                bool nearTakeOff = MathF.Abs(x - (navMove.FromMin + navMove.FromMax) / 2f) < 40f;
                if (navMove.Kind == NavGraph.Move.Jump && !nearTakeOff && Body.WallContact != MathF.Sign(navMove.LandX - x)) past = false;
                if (past && navMove.Kind != NavGraph.Move.DropThrough)
                {
                    moveX = MathF.Sign(navMove.LandX - x);
                    if (navMove.Kind == NavGraph.Move.Jump && jumpCooldown <= 0f && (nearTakeOff || Body.WallContact == MathF.Sign(navMove.LandX - x))) // or it ran into the step itself
                    {
                        Body.Velocity.Y = -TakeOff(nav, mine, navMove);
                        jumpCooldown = 0.5f;
                        if (sprites.Has("jump")) Animator.Play(sprites.Get("jump"), restart: true);
                    }
                    // only just landed and can't jump yet: wait here, don't run on under the solid top or off the edge
                    else if (navMove.Kind == NavGraph.Move.Jump && !navMove.To.OneWay && jumpCooldown > 0f) moveX = 0f;
                }
                else if (x < navMove.FromMin - 2f) moveX = 1f;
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
                                Body.Velocity.Y = -TakeOff(nav, mine, navMove);
                                jumpCooldown = 0.5f;
                                if (sprites.Has("jump")) Animator.Play(sprites.Get("jump"), restart: true);
                            }
                            moveX = MathF.Sign(navMove.LandX - x);
                            break;
                    }
                }
            }

            // On its way to a move, another enemy stands in the way (often a Husk waiting right at the take-off spot):
            // hop over it instead of pushing it along. Enemies only shove each other when level, so a short hop clears it.
            bool shoved = navMove != null && moveX != 0f && Body.Grounded && Data.CanJump && Near(moveX < 0f ? -1 : 1);
            blockedTimer = shoved ? blockedTimer + dt : 0f;
            if (blockedTimer > 0.25f && jumpCooldown <= 0f && !AcidAhead(ctx.Map, moveX < 0f ? -1 : 1, 70f))
            {
                Body.Velocity.Y = -Data.JumpVelocity * 0.8f;
                jumpCooldown = 0.5f;
                blockedTimer = 0f;
                if (sprites.Has("jump")) Animator.Play(sprites.Get("jump"), restart: true);
            }

            if (moveX != 0f && !backing) Facing = moveX < 0 ? -1 : 1;
            else Facing = dx < 0 ? -1 : 1;
            if (Animator.Current?.Name == "land" && !Animator.Finished && moveX == 0f) return 0f;
            bool strolls = MathF.Abs(moveX) < 0.9f && sprites.Has("walk") || !sprites.Has("run");
            Animator.Play(sprites.Get(moveX == 0f ? "idle" : strolls ? "walk" : "run"));
            return moveX;
        }

        /// <summary>Makes it notice the hero right away (it was hit).</summary>
        public void Alert() { Aggro = true; Hunting = false; lostTimer = 0f; }

        /// <summary>
        /// Does it know where the target is? It has to see him first: inside its sight box, nearer at its back than
        /// ahead, no stone between. Then it keeps after him until it has lost sight of him for a while.
        /// </summary>
        private bool Notices(TileMap map, Target target, float dt)
        {
            if (Lured) return true;
            float dx = target.Feet.X - Body.Feet.X, dy = MathF.Abs(target.Feet.Y - Body.Feet.Y);
            float sx = Data.SightRange[0], sy = Data.SightRange.Length > 1 ? Data.SightRange[1] : 80f;
            bool under = Data.SightDown > 0f && target.Feet.Y > Body.Feet.Y + 24f; // looking down from a platform it sees farther
            if (under) sy = MathF.Max(sy, Data.SightDown);
            float patience = Data.LoseAggroTime + (under && navMove != null ? 3f : 0f); // already on its way down to him: the edge of the floor may hide him
            float reach = Aggro ? sx * Data.AggroSight : dx * Facing >= 0f ? sx : Data.SightBehind;
            if (MathF.Abs(dx) <= reach && dy <= (Aggro ? sy * Data.AggroSight : sy) && InView(map, target.Center))
            {
                if (!Aggro) { spotMark = 0.7f; calls = true; GameEvents.RaiseEnemySpotted(this); }
                Alert();
            }
            else if (Hunting) lostTimer = 0.01f; // knows where to go, but doesn't see him: no shooting yet
            else if (Aggro && (lostTimer += dt) > patience && (Body.Grounded || Body.Flying))
            {
                Aggro = false; lostMark = 0.9f; patrolDir = Facing; navMove = null; wanderTimer = 0.8f;
            }
            return Aggro;
        }

        /// <summary>Nobody in sight: shuffles up and down its platform, stopping now and then.</summary>
        private float Wander(TileMap map, float dt)
        {
            wasGrounded = true;
            wanderTimer -= dt;
            if (wanderTimer < -wanderFor) { wanderTimer = 0.7f + (float)Random.Shared.NextDouble() * 1.2f; wanderFor = 2f + (float)Random.Shared.NextDouble() * 3f; if (Random.Shared.Next(3) == 0) patrolDir = -patrolDir; }
            if (wanderTimer > 0f || Cramped(map)) { Animator.Play(sprites.Get("idle")); return 0f; }
            if (Data.Shield != null && !Room(map, patrolDir) || EdgeAhead(map, patrolDir, 4f) || WallAhead(map, patrolDir, 3f) || Near(patrolDir) && !Near(-patrolDir))
            {
                patrolDir = -patrolDir;
                wanderTimer = 0.5f; // stops before it turns back
                return 0f;
            }
            Facing = patrolDir;
            Animator.Play(sprites.Get(sprites.Has("walk") ? "walk" : "run"));
            return patrolDir * Data.PatrolSpeed;
        }

        /// <summary>The platform the target is on, but only after it has been there a moment (a hop over a ledge changes nothing).</summary>
        private NavGraph.Segment Goal(NavGraph.Segment now, float dt)
        {
            if (now == goal) { goalTimer = 0f; return goal; }
            goalTimer += dt;
            if (goal == null || goalTimer > 0.2f) { goal = now; goalTimer = 0f; repathTimer = 0f; }
            return goal;
        }

        /// <summary>
        /// Seconds this one adds to a move when it picks its way: everyone has a taste of their own, spots that
        /// another enemy is heading for are less attractive, and the move it already chose stays chosen.
        /// </summary>
        private float RouteExtra(EnemyContext ctx, NavGraph.Link l, bool first)
        {
            uint h = (uint)(routeTaste ^ l.Id * 0x5bd1e995);
            h ^= h >> 15; h *= 0x85ebca6b; h ^= h >> 13;
            float extra = (h & 1023) / 1023f * 0.9f + FarLeap(l);
            if (!first) return extra;
            if (l == navMove) return extra - Math.Min(extra, 0.3f);
            if (ctx.Enemies != null)
                foreach (var e in ctx.Enemies)
                    if (e != this && e.Alive && e.navMove is { } m && m.To.Floor == l.To.Floor && m.To.X0 == l.To.X0 && MathF.Abs(m.FromMin - l.FromMin) < 28f) extra += 0.6f;
            return extra;
        }

        /// <summary>Wraith: drift to a hover spot beside the player, then swoop straight through them.</summary>
        private void UpdateFlier(EnemyContext ctx, Target t, float dt)
        {
            Animator.Play(sprites.Get("idle"));
            if (!t.Valid) { Body.Velocity *= MathF.Pow(0.1f, dt); return; }

            var target = t.Center;
            if (veilTimer > 0f) { DriftUnseen(target, dt); return; }
            if (!t.IsSoul && Dodges(ctx, dt)) return;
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

        private bool inSight; // impatient, and he can see it

        /// <summary>Bone Caster: wanders until it sees the hero, then walks to stay at a comfortable range and fires bolts while it has him in view.</summary>
        private float UpdateCaster(EnemyContext ctx, Target target, float dt)
        {
            var map = ctx.Map;
            if (!target.Valid) { Animator.Play(sprites.Get("idle")); return 0f; }
            if (Data.NeedsSight)
            {
                bool knew = Aggro;
                if (!Notices(map, target, dt) && Body.Grounded) return Wander(map, dt);
                if (Aggro && !knew) attackCooldown = MathF.Max(attackCooldown, 0.6f); // a moment between seeing him and the first bolt
            }
            float dx = target.Feet.X - Body.Feet.X;
            float dist = MathF.Abs(dx);
            Facing = dx < 0 ? -1 : 1;

            // one that has lost its patience shoots from wherever he can see it too, not only from as far as it notices him by itself
            bool open = InView(map, target.Center);
            bool far = Hunting && open && ctx.OnScreen != null && ctx.OnScreen(Body.Box.Center);
            if (far) { huntTime = 0f; if (!inSight) attackCooldown = MathF.Max(attackCooldown, 0.4f); }
            inSight = far;
            if (attackCooldown <= 0f && Body.Grounded && Data.Attack != null && (far || dist < Data.KeepDistance[1] + 80f && (!Data.NeedsSight || (lostTimer <= 0f || target.IsSoul) && open)))
            {
                StartAttack();
                return 0f;
            }

            float moveX = 0f;
            if (dist < Data.KeepDistance[0]) moveX = Body.Grounded && EdgeAhead(map, -MathF.Sign(dx), 3f) ? 0f : -MathF.Sign(dx); // too close: back off, but not over an edge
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

        /// <summary>
        /// Grave Crawler: no legs, no jumping. It patrols its floor from edge to edge. When the hero is inside
        /// its sight box (wide, but short up and down) it gives chase, and will slide off edges to follow
        /// downwards. Out of sight for a while, it gives up. Its "attack" reaches for his leg and pulls him in
        /// (EnemyActor.Grab.cs); touching it is harmless.
        /// </summary>
        private float UpdateCrawler(EnemyContext ctx, Target target, float dt)
        {
            var map = ctx.Map;
            if (!Body.Grounded && Hunting) return UpdateChaser(ctx, target, dt); // dropping down a ledge on its way to him
            if (!Body.Grounded) { Animator.Play(sprites.Get(sprites.Has("fall") ? "fall" : "idle")); return 0f; }

            float dx = target.Feet.X - Body.Feet.X;
            float dy = target.Feet.Y - Body.Feet.Y; // > 0: target is below
            float sx = Data.SightRange[0], sy = Data.SightRange.Length > 1 ? Data.SightRange[1] : 40f;
            bool sees = target.Valid && MathF.Abs(dx) <= sx && MathF.Abs(dy) <= sy && (Lured || InView(map, target.Center)); // the soul calls through stone
            bool stillTracking = target.Valid && MathF.Abs(dx) <= sx * 1.25f && dy > -sy * 1.6f && dy < sy * 3f;

            if (sees)
            {
                if (!Aggro) { spotMark = 0.7f; calls = true; GameEvents.RaiseEnemySpotted(this); }
                if (Hunting) navMove = null;
                Alert();
            }
            else if (Hunting) return UpdateChaser(ctx, target, dt); // lost its patience or heard the others: finds its way to him, as far as crawling gets it
            else if (Aggro)
            {
                lostTimer = stillTracking ? lostTimer + dt * 0.5f : lostTimer + dt;
                if (lostTimer > Data.LoseAggroTime) { Aggro = false; lostMark = 0.9f; patrolDir = Facing; }
            }

            float moveX;
            if (Aggro)
            {
                bool sameLevel = MathF.Abs(dy) < 20f;
                if (sameLevel && MathF.Abs(dx) <= Data.AttackRange && attackCooldown <= 0f && Data.Attack != null)
                {
                    Facing = dx < 0 ? -1 : 1;
                    StartAttack();
                    return 0f;
                }
                // no use lying on top of him: it stops within reach, and while its hand rests a little farther away
                float stop = attackCooldown > 0.5f ? 40f : Data.AttackRange * 0.7f;
                moveX = MathF.Abs(dx) > stop ? MathF.Sign(dx) : 0f;
                if (MathF.Abs(dx) > 6f) Facing = dx < 0f ? -1 : 1;
                if (moveX != 0f)
                {
                    // Slide off an edge only to follow the hero down; never off into nothing above them
                    if (EdgeAhead(map, Facing) && dy < 12f) moveX = 0f;
                    if (WallAhead(map, Facing, 2f) || Near(Facing)) moveX = 0f; // the one in front is in the way: wait
                }
            }
            else
            {
                // Nowhere to go (the top of a low pillar): lie still until it sees the hero
                if (Cramped(map)) { Animator.Play(sprites.Get("idle")); return 0f; }

                // Patrol: crawl to the end of the floor, turn round, repeat
                if (Body.WallContact == patrolDir || EdgeAhead(map, patrolDir)) patrolDir = -patrolDir;
                // Bumped into another one: both turn round. With no room behind, wait until it has crawled away.
                turnTimer -= dt;
                bool blocked = Near(patrolDir);
                if (blocked && turnTimer <= 0f && !Near(-patrolDir) && Body.WallContact != -patrolDir && !EdgeAhead(map, -patrolDir, 10f))
                {
                    patrolDir = -patrolDir;
                    turnTimer = 0.4f;
                    blocked = false;
                }
                Facing = patrolDir;
                moveX = blocked ? 0f : patrolDir * Data.PatrolSpeed;
            }

            Animator.Play(sprites.Get(moveX != 0f ? (sprites.Has("walk") ? "walk" : "run") : "idle"));
            return moveX;
        }

        private bool Near(int dir) => dir < 0 ? nearLeft : nearRight;

        /// <summary>An edge or a wall close by on both sides: no room to patrol, it would only turn round on the spot.</summary>
        private bool Cramped(TileMap map)
        {
            const float room = 12f;
            return Stops(-1) && Stops(1);
            bool Stops(int dir) => EdgeAhead(map, dir, room) || WallAhead(map, dir, room);
        }

        private bool WallAhead(TileMap map, int dir, float reach)
        {
            int tx = TileMap.ToTile(Body.Feet.X + dir * (Body.Width * 0.5f + reach));
            for (int ty = TileMap.ToTile(Body.Feet.Y - Body.Height + 1f); ty <= TileMap.ToTile(Body.Feet.Y - 1f); ty++)
                if (map.Get(tx, ty) == TileKind.Solid) return true;
            return false;
        }

        /// <summary>No stone on the straight line from here to the point (wooden ledges don't hide anything).</summary>
        private bool InView(TileMap map, Vector2 point) => !map.StoneBetween(Body.Box.Center, point);

        /// <summary>True when the floor ends just ahead of the front of the body.</summary>
        private bool EdgeAhead(TileMap map, int dir, float reach = 2f)
        {
            float fx = Body.Feet.X + dir * (Body.Width * 0.5f + reach);
            int tx = TileMap.ToTile(fx), ty = TileMap.ToTile(Body.Feet.Y + 1f);
            return map.Get(tx, ty) is TileKind.Empty or TileKind.Acid;
        }

        /// <summary>True when stepping off this way would end in acid, anywhere within this many pixels of the body's front.</summary>
        private bool AcidAhead(TileMap map, int dir, float reach = 4f)
        {
            if (!map.HasAcid || dir == 0) return false;
            int row = TileMap.ToTile(Body.Feet.Y - 1f), last = TileMap.ToTile(Body.Feet.X + dir * (Body.Width * 0.5f + reach));
            for (int x = TileMap.ToTile(Body.Feet.X + dir * Body.Width * 0.5f); dir > 0 ? x <= last : x >= last; x += dir)
            {
                if (map.Get(x, row) == TileKind.Solid) return false; // a wall in between
                if (map.AcidBelow(x, row)) return true;
            }
            return false;
        }

        /// <summary>Fell into acid: it dies there and counts as killed, so a wave never waits for it.</summary>
        private void Dissolve()
        {
            Health = 0;
            Current = State.Dead;
            Attack = null;
            timer = 0f;
            Body.Velocity.X = 0f;
            Animator.Play(sprites.Get("death"), restart: true);
            GameEvents.RaiseAcidTouched(this, Body.Feet);
            GameEvents.RaiseEnemyDied(this);
        }

        /// <summary>
        /// Tomb Mite: clings to stone and wood. On a ledge or floating block it crawls all the way round
        /// it (top, end, underside, other end). On ground joined to the arena walls it just paces left and
        /// right. It never notices the hero.
        /// </summary>
        private void UpdateWallCrawler(TileMap map, float dt)
        {
            if (!wallInit)
            {
                wallInit = true;
                surf = new Vector2(Body.Feet.X, MathF.Round(Body.Feet.Y / TileMap.TileSize) * TileMap.TileSize);
                normal = new Int2(0, -1);
                around = Facing >= 0 ? 1 : -1;
                paceOnly = IsGround(map, TileMap.ToTile(surf.X), TileMap.ToTile(surf.Y + 1f));
            }

            float remaining = Data.MoveSpeed * dt;
            if (normal.Y == 0 && TryThinLedge(map, out _)) remaining *= TileMap.TileSize / TileMap.LedgeThickness; // the end of a thin ledge is short
            const float T = TileMap.TileSize;
            for (int guard = 0; guard < 8 && remaining > 0f; guard++)
            {
                var t = Tangent;
                // distance to the next tile corner along the tangent
                float c = t.X != 0 ? surf.X : surf.Y;
                int sgn = t.X != 0 ? t.X : t.Y;
                float next = sgn > 0 ? MathF.Floor(c / T) * T + T : MathF.Ceiling(c / T) * T - T;
                float d = MathF.Abs(next - c);
                if (remaining < d) { surf += new Vector2(t.X, t.Y) * remaining; break; }
                surf += new Vector2(t.X, t.Y) * d;
                surf = new Vector2(MathF.Round(surf.X), MathF.Round(surf.Y));
                remaining -= d;

                // At a corner: carry on, turn the inside corner, or wrap round the outside one
                var aheadOpen = surf + new Vector2(t.X, t.Y) * (T / 2) + new Vector2(normal.X, normal.Y) * (T / 2);
                var aheadStone = surf + new Vector2(t.X, t.Y) * (T / 2) - new Vector2(normal.X, normal.Y) * (T / 2);
                bool wall = Clingable(map, aheadOpen), floor = Clingable(map, aheadStone);
                if (wall || !floor)
                {
                    if (paceOnly) around = -around;                         // ground walker: turn back
                    else if (wall) normal = new Int2(-t.X, -t.Y);           // inside corner: climb the wall ahead
                    else normal = t;                                        // outside corner: go round it
                }
            }

            // The body sits on the surface, centred a little way out along the normal
            float h = Body.Height;
            cling = surf;
            if (TryThinLedge(map, out float top)) cling.Y = top + (surf.Y - top) * TileMap.LedgeThickness / TileMap.TileSize;
            Body.Feet = cling + new Vector2(normal.X, normal.Y) * (h * 0.5f) + new Vector2(0, h * 0.5f);
            Body.Velocity = Vector2.Zero;
            Facing = around;
            if (Current == State.Chase) Animator.Play(sprites.Get(sprites.Has("walk") ? "walk" : "idle"));
        }

        /// <summary>
        /// Clinging to a one-way ledge? Its tile is 16 px tall but only the top few are drawn wood, so the path
        /// round it is squeezed to that thickness (otherwise the mite hangs in the air below it).
        /// </summary>
        private bool TryThinLedge(TileMap map, out float top)
        {
            var t = Tangent;
            foreach (float s in new[] { 0.01f, -0.01f }) // at a corner: the tile ahead, else the one behind
            {
                var p = surf + new Vector2(t.X, t.Y) * s - new Vector2(normal.X, normal.Y) * (TileMap.TileSize / 2f);
                int tx = TileMap.ToTile(p.X), ty = TileMap.ToTile(p.Y);
                if (map.Get(tx, ty) != TileKind.OneWay) continue;
                top = ty * TileMap.TileSize;
                return true;
            }
            top = 0f;
            return false;
        }

        private Int2 Tangent => new(-normal.Y * around, normal.X * around);

        private static bool Clingable(TileMap map, Vector2 p) =>
            map.Get(TileMap.ToTile(p.X), TileMap.ToTile(p.Y)) is TileKind.Solid or TileKind.OneWay;

        /// <summary>True when the stone under this tile joins up with the arena's outer walls (big ground).</summary>
        private static bool IsGround(TileMap map, int tx, int ty)
        {
            var seen = new HashSet<(int, int)>();
            var stack = new Stack<(int, int)>();
            stack.Push((tx, ty));
            while (stack.Count > 0)
            {
                var (x, y) = stack.Pop();
                if (x < 0 || y < 0 || x >= map.Width || y >= map.Height) return true;
                if (map.Get(x, y) is not (TileKind.Solid or TileKind.OneWay) || !seen.Add((x, y))) continue;
                if (x == 0 || x == map.Width - 1 || y == map.Height - 1 || seen.Count > 160) return true;
                stack.Push((x + 1, y)); stack.Push((x - 1, y)); stack.Push((x, y + 1)); stack.Push((x, y - 1));
            }
            return false;
        }

        private readonly struct Int2
        {
            public readonly int X, Y;
            public Int2(int x, int y) { X = x; Y = y; }
        }

        private void StartAttack(AttackData attack = null)
        {
            attack ??= Data.Attack;
            Current = State.Attack;
            huskMove = null;
            Attack = new AttackInstance(attack, this);
            GameEvents.RaiseEnemyAttackStarted(this);
            fired = false;
            lunged = struck = bitten = countering = false;
            Animator.Play(sprites.Get(attack.Anim), restart: true);
        }

        private void UpdateAttack(EnemyContext ctx, Target target)
        {
            if (Attack == null) { Current = State.Chase; return; }
            var a = Attack.Data;
            bool active = Attack.IsActiveOnFrame(Animator.Frame);
            if (active && !struck)
            {
                struck = true;
                if (a.Sound != null) GameEvents.RaiseBossSound(a.Sound, Body.Feet);
                if (a.Damage >= 2 && Body.Grounded && a.Hitbox != null) SlamAt = Body.Feet + new Vector2(Facing * (a.Hitbox.X + a.Hitbox.W * 0.7f), 0f);
                if (Data.Husk != null) HuskBlow(ctx, target);
            }

            if (Data.Brain == "flier" && active) Body.Velocity = swoopDir * a.Lunge;

            if (target.IsSoul && !lunged) LeapAtSoul(ctx.Map, target, a);

            if (a.LungeFrame >= 0 && !lunged && Animator.Frame >= a.LungeFrame && Body.Grounded)
            {
                lunged = true;
                if (!EdgeAhead(ctx.Map, Facing, 12f)) Body.Velocity.X = Facing * (countering ? CounterLunge(target, a) : a.Lunge); // never throws itself off a ledge
            }

            if (!string.IsNullOrEmpty(a.Projectile))
            {
                if (!fired && Animator.Frame >= a.FireFrame)
                {
                    fired = true;
                    var muzzle = Body.Feet + new Vector2(Facing * a.Muzzle[0], a.Muzzle[1]);
                    ctx.Projectiles.Fire(a.Projectile, muzzle, target.Center - muzzle, this);
                }
            }
            else if (active && Data.Grab != null)
            {
                TryGrab(ctx);
                if (Holding) return;
            }
            else if (active && a.Hitbox != null)
            {
                Attack.Resolve(Body.Feet, Facing, new IHittable[] { ctx.Player });
            }

            if (Animator.Finished)
            {
                Attack = null;
                attackCooldown = bitten ? Data.Grab.Cooldown : Data.AttackCooldown;
                if (huskMove != null && !Data.Boss) attackCooldown *= 0.3f; // the wave is out: ready for him when he comes close
                Current = State.Chase;
                if (Data.Shield != null) SwingDone();
                if (Data.Ravager != null) RavagerSwung(a, target);
                if (Data.Veil != null) Vanish();
            }
        }

        // ------------------------------------------------------------------ movement

        /// <summary>Alive and able to pass through stone.</summary>
        private bool Ghost => Data.ThroughStone && Body.Flying;

        /// <summary>Puts it somewhere else, where it fades in like a newcomer (it had got into a place the hero can't reach).</summary>
        public void Relocate(Vector2 feet)
        {
            Body.Feet = feet;
            Body.Velocity = Vector2.Zero;
            navMove = null; Attack = null; Aggro = Hunting = false; homeSet = false; Holding = dashing = false;
            Current = State.Spawning;
            timer = Data.SpawnTime;
        }

        /// <summary>Would the next step that way take it over an edge and down to where the hero can't follow (a crack too narrow for him)?</summary>
        private bool LeavesHim(EnemyContext ctx, int dir)
        {
            if (ctx.HeroCanGo == null || !EdgeAhead(ctx.Map, dir, 3f)) return false;
            float x = (TileMap.ToTile(Body.Feet.X + dir * (Body.Width * 0.5f + 3f)) + 0.5f) * TileMap.TileSize;
            return !ctx.HeroCanGo(new Vector2(x, Body.Feet.Y + 4f));
        }

        private void Move(EnemyContext ctx, float moveX, float dt)
        {
            var map = ctx.Map;
            if (Current == State.Climb) return; // UpdateClimb moves it
            if (Body.Flying)
            {
                bobTime += dt;
                if (Current != State.Chase && (Current != State.Attack || Data.Brain == "spitter")) Body.Velocity *= MathF.Pow(0.02f, dt); // knockback fades
            }
            else
            {
                // Never walks into acid by itself (a planned leap across it is something else)
                if (navMove == null && moveX != 0f && Body.Grounded && (AcidAhead(map, MathF.Sign(moveX)) || LeavesHim(ctx, MathF.Sign(moveX))))
                {
                    moveX = 0f;
                    if (Current == State.Chase) Body.Velocity.X = 0f;
                }
                if (dashing && dashPhase == 1) { Physics.Move(Body, map, dt); return; } // straight on, over gaps too
                bool leaping = !Body.Grounded && navMove != null && navMove.Kind == NavGraph.Move.Jump;
                if (Current == State.Chase && !leaping)
                {
                    float target = moveX * Data.MoveSpeed;
                    float accel = Body.Grounded || navMove != null ? Data.Accel : Data.Accel * 0.5f;
                    Body.Velocity.X = Approach(Body.Velocity.X, target, accel * dt);
                }
                else if (Current == State.Attack && Attack != null && Attack.Data.CarryRun && Animator.Frame < Attack.Data.LungeFrame && !EdgeAhead(map, Facing, 6f))
                {
                    Body.Velocity.X = Facing * Data.MoveSpeed; // still running while the claw goes up
                }
                else if (Body.Grounded)
                {
                    Body.Velocity.X = Approach(Body.Velocity.X, 0f, 900f * dt); // friction
                }
                Body.Velocity.Y = MathF.Min(Body.Velocity.Y + Data.Gravity * dt, 420f);
            }
            if (Ghost)
            {
                // through stone, but never out of the arena
                var inside = map.Interior;
                float half = Body.Width * 0.5f;
                Body.Feet += Body.Velocity * dt;
                Body.Feet.X = Math.Clamp(Body.Feet.X, inside.Left + half, inside.Right - half);
                Body.Feet.Y = Math.Clamp(Body.Feet.Y, inside.Top + Body.Height, inside.Bottom);
                return;
            }
            if (Data.ThroughStone && Physics.InStone(Body, map)) return; // died inside a wall: fades where it is
            Physics.Move(Body, map, dt);
            if (!Body.Flying && !splashed && map.InAcid(Body.Box, 4f))
            {
                splashed = true;
                if (Alive) Dissolve(); else GameEvents.RaiseAcidTouched(this, Body.Feet); // killed in the air, falls in
            }
        }

        /// <summary>These two can't walk through each other: a boss is in everyone's way, and crawlers turn round when they meet.</summary>
        private static bool InTheWay(EnemyActor a, EnemyActor b) => a.Data.Boss || b.Data.Boss || a.Data.Brain == "crawler" && b.Data.Brain == "crawler";

        /// <summary>One is walking past the other (or leaping over it). Side by side at the same speed is not passing: they would look like one.</summary>
        private static bool Passing(EnemyActor a, EnemyActor b) => !a.Body.Grounded || !b.Body.Grounded || MathF.Abs(a.Body.Velocity.X - b.Body.Velocity.X) > 25f;

        /// <summary>
        /// Keeps enemies from stacking on one spot, and tells them who is in their way. While they walk they pass each other;
        /// those who stand or run side by side draw apart until each can be seen. Never pushes anyone into a wall.
        /// </summary>
        public static void Separate(List<EnemyActor> list, TileMap map, float dt)
        {
            foreach (var e in list) e.nearLeft = e.nearRight = false;
            for (int i = 0; i < list.Count; i++)
            for (int j = i + 1; j < list.Count; j++)
            {
                var a = list[i]; var b = list[j];
                if (!a.Alive || !b.Alive || a.Rising || b.Rising || a.Body.Flying != b.Body.Flying) continue;
                if (a.Data.Brain == "wallcrawler" || b.Data.Brain == "wallcrawler") continue;
                float dx = b.Body.Feet.X - a.Body.Feet.X;
                bool solid = InTheWay(a, b) || a.Body.Flying;
                // whoever walks past another (or lies at his feet: a crawler) never drags him along
                if (!solid && (Passing(a, b) || a.Data.Brain == "crawler" || b.Data.Brain == "crawler")) continue;
                float minGap = (a.Body.Width + b.Body.Width) * (solid ? 0.45f : 0.4f);
                if (MathF.Abs(b.Body.Feet.Y - a.Body.Feet.Y) > 20f) continue;
                if (solid && MathF.Abs(dx) < (a.Body.Width + b.Body.Width) * 0.5f + 1f)
                {
                    if (dx >= 0f) { a.nearRight = true; b.nearLeft = true; }
                    else { a.nearLeft = true; b.nearRight = true; }
                }
                if (MathF.Abs(dx) >= minGap) continue;
                float push = (minGap - MathF.Abs(dx)) * 8f;
                if (!solid) push = MathF.Min(push, 22f); // a slow step aside, no shoving
                push *= dt * (dx >= 0f ? 1f : -1f);
                // whoever has a wall behind him stays, and the other one moves for both
                float restA = -push - Shove(a, map, -push);
                float restB = push - Shove(b, map, push);
                if (restA != 0f) Shove(b, map, -restA);
                if (restB != 0f) Shove(a, map, -restB);
            }
            foreach (var e in list)
                if (e.Alive && e.Data.Brain != "wallcrawler" && !e.Ghost) Physics.Unstick(e.Body, map);
        }

        private static float Shove(EnemyActor e, TileMap map, float dx)
        {
            // a crowd never shoves anyone off his feet into acid
            if (map.HasAcid && !e.Ghost && e.Body.Grounded)
            {
                float x = e.Body.Feet.X + dx, half = e.Body.Width * 0.5f - 1f;
                int row = TileMap.ToTile(e.Body.Feet.Y + 1f);
                if (map.AcidBelow(TileMap.ToTile(x - half), row) && map.AcidBelow(TileMap.ToTile(x + half), row)) return 0f;
            }
            if (!e.Ghost) return Physics.Push(e.Body, map, dx);
            e.Body.Feet.X += dx; // Move keeps it inside the arena
            return dx;
        }

        // ------------------------------------------------------------------ drawing

        /// <summary>0-1: how white the hit flash makes it right now (full at first, then fading; feel.json "enemyFlash").</summary>
        private float FlashAmount
        {
            get
            {
                var f = FeelData.Current.EnemyFlash;
                if (flashTimer <= 0f || f.Time <= 0f) return 0f;
                float t = flashTimer / f.Time; // 1 -> 0
                float fade = Math.Clamp(t / MathF.Max(0.01f, 1f - f.Hold), 0f, 1f);
                return fade * f.Strength;
            }
        }

        /// <summary>A wallcrawler: the point it holds on to and how far it is turned.</summary>
        public (Vector2 At, float Angle) Clinging => (cling, MathF.Atan2(normal.X, -normal.Y));

        public void Draw(PixelRenderer r)
        {
            if (Offstage || veil >= 1f) return;
            if (Data.Seraph != null && Current != State.Dead) { DrawSeraph(r); return; }
            DrawRise(r, "back");
            DrawHealing(r, "back");
            if (Rising) { DrawRise(r, "body"); DrawRise(r, "front"); return; }
            var tint = Color.White;
            if (Current == State.Spawning)
            {
                // Rise out of the dark: fade in from black
                float t = 1f - Math.Clamp(timer / Data.SpawnTime, 0f, 1f);
                byte a = (byte)(255 * t);
                byte c = (byte)(a * t);
                tint = new Color(c, c, c, a); // premultiplied alpha
            }
            else if (Lured) tint = new Color(255, 225, 160); // entranced by the soul
            else if (Crumbling)
            {
                byte a = (byte)(255 * Math.Clamp((Data.CorpseTime - timer) / FadeTime, 0f, 1f));
                tint = new Color(a, a, a, a);
            }
            if (veil > 0f)
            {
                float s = Seen;
                tint = new Color((byte)(tint.R * s), (byte)(tint.G * s), (byte)(tint.B * s), (byte)(tint.A * s));
            }
            DrawDash(r);
            if (Data.Brain == "wallcrawler" && Current != State.Dead)
            {
                var (at, angle) = Clinging;
                r.DrawRotated(Animator.Current, Animator.Frame, at, angle, tint, flip: Facing != Animator.Current.Facing, white: FlashAmount);
            }
            else if (BehindWall is { } edge) r.DrawSpriteBehind(Animator.Current, Animator.Frame, Body.Feet, Facing, tint, edge);
            else r.DrawSprite(Animator, Body.Feet, Facing, tint, FlashAmount);
            DrawHealing(r, "front");
            DrawRise(r, "front");

            // Grave Crawler: "!" when it spots you, "?" when it loses you
            if (Alive && (spotMark > 0f || lostMark > 0f))
            {
                var top = Hurtbox;
                r.Text(spotMark > 0f ? "!" : "?", top.Center.X - 1, top.Top - 12, spotMark > 0f ? new Color(255, 210, 90) : new Color(170, 170, 190));
            }
            // Small health bar once damaged (bosses use the big bar at the top instead)
            if (Alive && Health < MaxHealth && !Data.Boss && veil < 0.5f)
            {
                var box = Hurtbox;
                float w = 18f, x = box.Center.X - w / 2, y = box.Top - 6;
                r.FillRect(x - 1, y - 1, w + 2, 4, new Color(10, 8, 12));
                r.FillRect(x, y, w * HealthNow / MaxHealth, 2, Healing ? new Color(70, 150, 220) : new Color(170, 40, 40));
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
