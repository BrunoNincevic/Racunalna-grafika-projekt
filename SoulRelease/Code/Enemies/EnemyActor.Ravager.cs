using System;
using SoulRelease.Data;
using SoulRelease.Game;
using SoulRelease.Physics2D;
using SoulRelease.Player;
using SoulRelease.Presentation;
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
        /// <summary>How often it leaps out of the way when he swings at it from close by (0-1), and seconds between two such leaps.</summary>
        public float Dodge { get; set; } = 0.7f;
        public float DodgeRest { get; set; } = 1.4f;
        /// <summary>How often it answers a swing that can't reach it with a sweep that lands right after it (0-1).</summary>
        public float Counter { get; set; } = 0.4f;
        /// <summary>Distance it keeps while it looks for an opening, and the seconds it looks [least, most].</summary>
        public float Spacing { get; set; } = 84f;
        public float[] Wait { get; set; } = { 0.2f, 0.6f };
        /// <summary>Seconds it steps back after a swing [least, most].</summary>
        public float[] BackOff { get; set; } = { 0.3f, 0.7f };
        /// <summary>A hero swinging nearer than this makes it step back, and go for him as soon as the swing is over.</summary>
        public float Wary { get; set; } = 84f;
        /// <summary>His swing counts as over once he hasn't swung for this many seconds.</summary>
        public float Calm { get; set; } = 0.22f;
        /// <summary>A hero who keeps swinging for this many seconds in a row gets his answer for sure: a sweep between two swings, or the heavy blow right through them if it is cornered (from this far away).</summary>
        public float Patience { get; set; } = 1.4f;
        public float PatienceRange { get; set; } = 88f;
        /// <summary>His swings can hold it off for this many seconds in all; then it doesn't wait any longer either.</summary>
        public float Nerve { get; set; } = 1.1f;
        /// <summary>Speed of a step back, as a part of moveSpeed.</summary>
        public float Retreat { get; set; } = 0.8f;
        /// <summary>After this many hits in a row it leaps away (0 = never), at this speed.</summary>
        public int EvadeAfter { get; set; } = 2;
        public float EvadeSpeed { get; set; } = 240f;
        /// <summary>The dash that brings it to him, over gaps too (null = none).</summary>
        public RavagerDash Dash { get; set; }
    }

    /// <summary>The Ravager's dash (enemies.json "dash" in "ravager").</summary>
    public sealed class RavagerDash
    {
        /// <summary>Only when the hero is this far away [nearest, farthest].</summary>
        public float[] Range { get; set; } = { 95f, 230f };
        public float Speed { get; set; } = 430f;
        /// <summary>Seconds it crouches first: the warning.</summary>
        public float WindUp { get; set; } = 0.3f;
        /// <summary>How far short of him it stops.</summary>
        public float Stop { get; set; } = 48f;
        /// <summary>What it does to a hero who is still in the way: jump, get away or dash through it (null = nothing).</summary>
        public AttackData Blow { get; set; }
        /// <summary>Seconds between two dashes.</summary>
        public float Cooldown { get; set; } = 5f;
    }

    /// <summary>
    /// The Ravager: the Shieldbearer's idea without a shield, and in more of a hurry. It runs the hero down, stops just out
    /// of his reach, backs away from his swings and strikes when they are over.
    /// </summary>
    public sealed partial class EnemyActor
    {
        private bool sawSwing;      // he swung at it, it is waiting for the end of that
        private float annoyed;      // how long he has kept swinging
        private float heldOff;      // how long his swings have kept it away since its last blow
        private int hitsInRow;
        private float sinceHit = 9f;
        private bool evading;
        private bool beaten;        // two hits in a row while it wasn't striking: with its back to a wall it breaks out at once
        private bool threatened;    // he is swinging at it, not at somebody else behind him
        private float dodgeRest;
        private bool countering;    // this sweep answers one of his swings: it steps in as far as it has to
        private Combat.AttackInstance lastSwing; // his last one it has seen begin

        /// <summary>Is he swinging this way? Somebody who shows it his back is no danger.</summary>
        private bool SwingsAt(PlayerController hero) =>
            hero.Current == PlayerController.State.Attack && hero.Attack != null && hero.Facing * (Body.Feet.X - hero.Body.Feet.X) > -8f;

        /// <summary>Nearer than this his sword would reach it.</summary>
        private float HisReach(PlayerController hero)
        {
            float reach = 74f;
            if (hero.Attack?.Data.Hitbox is { } box) reach = MathF.Max(reach, box.X + box.W);
            return reach + Body.Width * 0.5f + 8f;
        }

        private bool dashing;
        private int dashPhase;      // 0 = crouching, 1 = on its way
        private Combat.AttackInstance dashBlow; // this dash's, so it hits him once
        private float dashTime, dashCooldown = 1f, dashEnd, dashStart;
        /// <summary>Rushing at him right now.</summary>
        public bool Dashing => dashing && dashPhase == 1;

        /// <summary>In the middle of a heavy blow, or a priest calling the dead (or about to, the first time): hits hurt it but don't stop it.</summary>
        private bool Poised => Data.Summon != null && (Current == State.Attack || called == 0) || Data.Ravager?.Heavy != null && Current == State.Attack && Attack?.Data == Data.Ravager.Heavy;

        public string Mind => $"{Current} {(Current == State.Attack ? dashing ? "dash" : Attack?.Data.Id : evading ? "evade" : navMove != null || !Body.Grounded ? "path" : plan.ToString())}";
        private float UpdateRavager(EnemyContext ctx, Target target, float dt)
        {
            var v = Data.Ravager;
            var map = ctx.Map;
            var hero = ctx.Player;
            sinceHit += dt; sinceJump += dt; dodgeRest -= dt;
            if (!target.Valid) { Animator.Play(sprites.Get("idle")); return 0f; }
            if (!Body.Grounded) return UpdateChaser(ctx, target, dt); // in the middle of a jump or a fall
            if (!Notices(map, target, dt)) { plan = Plan.Watch; planTimer = 0.15f; evading = false; return Wander(map, dt); }

            float dx = target.Feet.X - Body.Feet.X, gap = MathF.Abs(dx);
            int toward = dx < 0f ? -1 : 1;
            bool swinging = SwingsAt(hero);
            if (!swinging && BeginDash(map, target)) return 0f; // never into his blade
            float high = MathF.Abs(target.Feet.Y - Body.Feet.Y);
            // a step or a gap between them: over that first, unless he is in reach. It waits a moment for its dash, if that brings it over
            bool level = high < 24f && gap <= Data.AttackRange || high < 4f && FloorTo(map, target.Feet.X)
                || dashCooldown < 1.2f && v.Dash != null && DashSpot(map, target) != null;
            if (target.IsSoul && level && gap <= Data.AttackRange && attackCooldown <= 0f && InView(map, target.Center))
            {
                // the soul doesn't fight back: no stepping about, just blow after blow
                Facing = toward;
                Strike(gap <= v.HeavyRange && Random.Shared.NextDouble() < v.HeavyChance);
                return 0f;
            }
            if (target.IsSoul || !level || gap > v.Engage || !InView(map, target.Center))
            {
                evading = false; // far enough: or it would leap away again every time it comes back
                return UpdateChaser(ctx, target, dt); // not in front of him yet: finds its way there
            }

            navMove = null;
            wasGrounded = true;
            Facing = toward;
            planTimer -= dt;
            float danger = HisReach(hero);
            bool swings = swinging && gap < MathF.Max(v.Wary, danger);
            bool starts = swings && !threatened;
            threatened = swings;
            bool room = Footing(map, -toward);
            calm = swings ? 0f : calm + dt;
            bool flurry = calm < v.Calm;
            annoyed = swinging ? annoyed + dt : MathF.Max(0f, annoyed - dt * 0.4f);
            if (flurry) heldOff += dt;
            bool leaving = hero.Body.Velocity.X * toward > 40f; // no stepping back from someone who runs away
            if (starts && !evading && gap < danger && room && dodgeRest <= 0f && Random.Shared.NextDouble() < v.Dodge)
            {
                // sees the blow coming: out of the way in one leap, and back as soon as it is over
                evading = true; sawSwing = true; planTimer = 0.24f; dodgeRest = v.DodgeRest;
            }
            // Between two of his swings there is just room for a sweep: begun out of his reach as he starts one, it lands when that is over
            bool fresh = swinging && hero.Attack != lastSwing;
            lastSwing = hero.Attack;
            bool enough = annoyed > v.Patience || heldOff > v.Nerve; // he just keeps swinging
            if (!evading && fresh && attackCooldown <= 0f && gap >= danger - 8f && gap <= danger + 14f && !EdgeAhead(map, toward, 40f) && (enough || Random.Shared.NextDouble() < v.Counter))
            {
                annoyed = 0f; Strike(heavy: false); countering = true; return 0f;
            }
            if (!evading && enough && attackCooldown <= 0f && !(room && gap < danger))
            {
                if (!room && gap <= v.PatienceRange) { annoyed = 0f; Strike(heavy: true); return 0f; } // nowhere to go: the heavy blow right through it
                if (gap > danger + 6f && Footing(map, toward)) { Animator.Play(sprites.Get("run")); return toward * 0.6f; } // close enough for the next one
            }
            float move = 0f;

            if (evading)
            {
                // two hits taken, or a blow seen coming: away from him in one leap
                if (!room && swinging && gap <= danger && (attackCooldown <= 0f || beaten)) { evading = beaten = false; Strike(heavy: true); countering = true; return 0f; } // its back is to a wall: right through his blows
                if (planTimer <= 0f || !room) { evading = false; plan = Plan.Watch; planTimer = Between(v.Wait); }
                else { Body.Velocity.X = -toward * v.EvadeSpeed; Animator.Play(sprites.Get("walk")); return -toward * v.EvadeSpeed / Data.MoveSpeed; }
            }

            switch (plan)
            {
                case Plan.Watch:
                    if (flurry) { sawSwing = true; move = gap < danger + 4f ? -toward * v.Retreat : 0f; } // just out of his reach, no farther
                    else if (sawSwing) { sawSwing = false; GoIn(); }             // his swing is over: now
                    else if (gap <= Data.AttackRange && attackCooldown <= 0f) GoIn(); // he has come within reach himself
                    else if (gap < v.Spacing - 16f && !leaving) move = -toward * v.Retreat;
                    else if (gap > v.Spacing + 24f) move = toward;
                    bool cornered = move == -toward * v.Retreat && !room;
                    if (cornered && attackCooldown <= 0f && gap <= Data.AttackRange) { Strike(heavy: true); return 0f; }
                    if (!flurry && planTimer <= 0f && attackCooldown <= 0f) GoIn();
                    break;

                case Plan.GoIn:
                    if (flurry && gap > Data.AttackRange * 0.7f) { plan = Plan.Watch; break; } // he is swinging again: not into that
                    if (gap <= Data.AttackRange + (leaving ? 0f : 10f) && attackCooldown <= 0f) // the lunge covers the rest
                    {
                        Strike(gap <= v.HeavyRange && Random.Shared.NextDouble() < v.HeavyChance);
                        return 0f;
                    }
                    move = gap > Data.AttackRange * 0.7f ? toward : 0f;
                    if (planTimer <= 0f) { plan = Plan.Watch; planTimer = Between(v.Wait); }
                    break;

                case Plan.BackOff:
                    move = -toward * v.Retreat;
                    if (planTimer <= 0f || gap >= v.Spacing || !room || leaving && !flurry) { plan = Plan.Watch; planTimer = Between(v.Wait); }
                    break;
            }
            if (move != 0f && !Footing(map, MathF.Sign(move))) move = 0f;
            Animator.Play(sprites.Get(move == 0f ? "idle" : MathF.Abs(move) < 0.9f && sprites.Has("walk") ? "walk" : "run"));
            return move;

            void GoIn() { plan = Plan.GoIn; planTimer = 1.6f; }
            void Strike(bool heavy) { heldOff = 0f; StartAttack(heavy && v.Heavy != null ? v.Heavy : Data.Attack); }
        }

        /// <summary>As fast as it takes to be within reach of him when the blow lands, whatever the distance.</summary>
        private float CounterLunge(Target target, AttackData blow) =>
            Math.Clamp((MathF.Abs(target.Feet.X - Body.Feet.X) - blow.Hitbox.W + 4f) / 0.12f + 60f, blow.Lunge, 420f);

        // ------------------------------------------------------------------ the dash

        /// <summary>Where a dash at him would end: on floor of the same height, just short of him, with nothing solid on the way.</summary>
        private float? DashSpot(TileMap map, Target target)
        {
            var d = Data.Ravager.Dash;
            float dx = target.Feet.X - Body.Feet.X, gap = MathF.Abs(dx), half = Body.Width * 0.5f;
            if (gap < d.Range[0] || gap > d.Range[1] || MathF.Abs(target.Feet.Y - Body.Feet.Y) > 12f || !InView(map, target.Center)) return null;
            int dir = dx < 0f ? -1 : 1, under = TileMap.ToTile(Body.Feet.Y + 1f);
            // as far short of him as it likes; if there is no floor there (he stands near the edge of a gap) closer to him, or else farther away
            for (float more = 0f; more <= d.Stop - 26f; more += 4f) if (At(gap - d.Stop + more) is { } near) return near;
            for (float far = gap - d.Stop; far >= d.Range[0] - d.Stop; far -= 6f) if (At(far) is { } spot) return spot;
            return null;

            float? At(float far)
            {
                float x = Body.Feet.X + dir * far;
                if (!Floor(x - half + 1f) || !Floor(x + half - 1f)) return null;
                for (int c = TileMap.ToTile(MathF.Min(x, Body.Feet.X) - half + 1f); c <= TileMap.ToTile(MathF.Max(x, Body.Feet.X) + half - 1f); c++)
                    for (int r = TileMap.ToTile(Body.Feet.Y - Body.Height + 1f); r < under; r++)
                        if (map.Get(c, r) == TileKind.Solid) return null;
                return x;
            }
            bool Floor(float x) => map.Get(TileMap.ToTile(x), under) is TileKind.Solid or TileKind.OneWay;
        }

        private bool BeginDash(TileMap map, Target target)
        {
            if (Data.Ravager.Dash == null || dashCooldown > 0f || attackCooldown > 0f || evading || DashSpot(map, target) == null) return false;
            Facing = target.Feet.X < Body.Feet.X ? -1 : 1;
            Current = State.Attack;
            Attack = null;
            huskMove = null;
            dashing = true;
            dashPhase = 0;
            dashTime = 0f;
            heldOff = 0f;
            GameEvents.RaiseEnemyAttackStarted(this);
            return true;
        }

        private void UpdateDash(EnemyContext ctx, Target target, float dt)
        {
            var d = Data.Ravager.Dash;
            dashTime += dt;
            if (dashPhase == 0)
            {
                Animator.Hold(sprites.Get(Data.Attack.Anim), dashTime < d.WindUp * 0.35f ? 1 : 2); // the sword goes back, it crouches
                Body.Velocity.X = 0f;
                if (dashTime < d.WindUp) return;
                // at where he is now; if he has got out of the way it doesn't go at all
                if (SwingsAt(ctx.Player) && !target.IsSoul) { End(0.8f); return; } // he is ready for it: not now
                if (!target.Valid || (target.Feet.X - Body.Feet.X) * Facing < 0f || DashSpot(ctx.Map, target) is not { } spot) { End(1.5f); return; }
                dashEnd = spot;
                dashStart = Body.Feet.X;
                dashPhase = 1;
                dashBlow = d.Blow == null ? null : new Combat.AttackInstance(d.Blow, this);
                Body.Feet.Y -= 1f; // clear of the floor's edge on the other side of a gap
                dashTime = 0f;
                GameEvents.RaiseBossSound("ravager_dash", Body.Feet);
            }
            Animator.Hold(sprites.Get("run"), 4); // one long stride
            Body.Velocity = new Vector2(Facing * d.Speed, 0f);
            dashBlow?.Resolve(Body.Feet, Facing, new Combat.IHittable[] { ctx.Player }, ctx.Map, Body.Box);
            float left = (dashEnd - Body.Feet.X) * Facing;
            if (left < d.Speed * dt) Body.Velocity.X = Facing * MathF.Max(0f, left) / dt; // exactly there
            if (left > 0.5f && dashTime < 0.8f && Body.WallContact != Facing) return;
            Body.Velocity.X = 0f;
            End(d.Cooldown);
            // out of the dash straight into a sweep, if he is still there
            float dx = target.Feet.X - Body.Feet.X;
            if (target.Valid && MathF.Abs(dx) <= Data.AttackRange && MathF.Abs(target.Feet.Y - Body.Feet.Y) < 24f && InView(ctx.Map, target.Center))
            {
                Facing = dx < 0f ? -1 : 1;
                StartAttack();
            }

            void End(float rest) { dashing = false; dashCooldown = rest; Current = State.Chase; plan = Plan.Watch; planTimer = Between(Data.Ravager.Wait); }
        }

        /// <summary>Pale shapes of itself behind it while it rushes.</summary>
        private void DrawDash(PixelRenderer r)
        {
            if (!Dashing) return;
            for (int i = 3; i >= 1; i--)
            {
                if (MathF.Abs(Body.Feet.X - dashStart) < i * 15f) continue;
                float k = 0.34f - i * 0.08f;
                r.DrawSilhouette(Animator.Current, Animator.Frame, Body.Feet - new Vector2(Facing * i * 15f, 0f), Facing, new Color((byte)(110 * k), (byte)(165 * k), (byte)(170 * k), (byte)(200 * k)));
            }
        }

        /// <summary>Its swing is over: sometimes the heavy blow comes right after a sweep, otherwise it steps back.</summary>
        private void RavagerSwung(AttackData swing, Target target)
        {
            var v = Data.Ravager;
            float dx = target.Feet.X - Body.Feet.X;
            if (countering)
            {
                // struck between two of his swings: away again in one leap before the next one
                evading = true; planTimer = 0.26f; dodgeRest = v.DodgeRest; countering = false;
                return;
            }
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
            evading = true; sawSwing = true;
            beaten = Current != State.Attack;
            planTimer = 0.3f;
        }

        /// <summary>Can it simply walk there: floor all the way and nothing solid in between?</summary>
        private bool FloorTo(TileMap map, float x)
        {
            int dir = x < Body.Feet.X ? -1 : 1, under = TileMap.ToTile(Body.Feet.Y + 1f), head = TileMap.ToTile(Body.Feet.Y - Body.Height + 1f);
            // he may stand with only his heels on the edge, and so may it
            int from = TileMap.ToTile(Body.Feet.X + dir * Body.Width * 0.5f), to = TileMap.ToTile(x - dir * 9f);
            for (int c = from; dir > 0 ? c <= to : c >= to; c += dir)
            {
                if (map.Get(c, under) is not (TileKind.Solid or TileKind.OneWay)) return false;
                for (int r = head; r < under; r++) if (map.Get(c, r) == TileKind.Solid) return false;
            }
            return true;
        }

        /// <summary>Floor to step on that way, no wall, and nobody in the way.</summary>
        private bool Footing(TileMap map, int dir) => !EdgeAhead(map, dir, 4f) && !WallAhead(map, dir, 3f) && !Near(dir);
    }
}
