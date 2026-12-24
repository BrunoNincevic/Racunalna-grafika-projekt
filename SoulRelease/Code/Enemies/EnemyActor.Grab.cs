using System;
using SoulRelease.Combat;
using SoulRelease.Game;
using SoulRelease.Player;
using Stride.Core.Mathematics;

namespace SoulRelease.Enemies
{
    /// <summary>What a Grave Crawler does with a hero its hand has caught (enemies.json "grab"). The reach itself is its "attack".</summary>
    public sealed class GrabData
    {
        /// <summary>Animation of the pull: the arm comes back, and from frame "bite" on it bites.</summary>
        public string Anim { get; set; } = "pull";
        public int Bite { get; set; } = 6;
        /// <summary>Seconds it pulls before it bites, and how far from it he ends up (pixels between their middles).</summary>
        public float Pull { get; set; } = 0.55f;
        public float Near { get; set; } = 26f;
        /// <summary>It crawls backwards with him at this speed meanwhile, if there is floor behind it.</summary>
        public float Back { get; set; } = 60f;
        /// <summary>Seconds before this one can grab again.</summary>
        public float Cooldown { get; set; } = 4f;
        /// <summary>Seconds after it in which nobody at all can grab the hero.</summary>
        public float Safe { get; set; } = 2.5f;
    }

    /// <summary>
    /// The Grave Crawler's only weapon: it reaches for the hero's leg, drags him in, bites once and has to let go. Touching
    /// it does nothing. Any hit on it, or on him, breaks its hold.
    /// </summary>
    public sealed partial class EnemyActor
    {
        private float pullTime, pullFrom;
        private bool bitten; // this grab has caught him: a longer rest after it
        /// <summary>It has the hero by the leg right now.</summary>
        public bool Holding { get; private set; }

        /// <summary>The hand is out: is his leg there?</summary>
        private void TryGrab(EnemyContext ctx)
        {
            var hero = ctx.Player;
            if (bitten || !Attack.HitboxAt(Body.Feet, Facing).Intersects(hero.Hurtbox) || !InView(ctx.Map, hero.Body.Box.Center) || !hero.Grab(this)) return;
            Holding = true;
            pullTime = 0f;
            pullFrom = (hero.Body.Feet.X - Body.Feet.X) * Facing;
            GameClock.Hitstop(0.06f);
            GameEvents.RaiseBossSound("grab", hero.Body.Feet);
            GameEvents.RaiseBossSound("drag", hero.Body.Feet);
        }

        private void UpdateHold(EnemyContext ctx, float dt)
        {
            var g = Data.Grab;
            var hero = ctx.Player;
            Body.Velocity.X = EdgeAhead(ctx.Map, -Facing, 6f) || WallAhead(ctx.Map, -Facing, 3f) ? 0f : -Facing * g.Back;
            pullTime += dt;
            float k = Math.Clamp(pullTime / g.Pull, 0f, 1f);
            var pull = sprites.Get(g.Anim);
            // in two tugs, with a rest between them, like the sound
            float way = k < 0.5f ? 0.55f * Smooth(k / 0.42f) : 0.55f + 0.45f * Smooth((k - 0.5f) / 0.42f);
            float at = MathUtil.Lerp(pullFrom, pullFrom > g.Near ? g.Near : pullFrom, way);
            if (!hero.Drag(this, Body.Feet.X + Facing * at) || MathF.Abs(hero.Body.Feet.Y - Body.Feet.Y) > 26f || MathF.Abs(hero.Body.Feet.X - Body.Feet.X) > 74f)
            {
                hero.LetGo(this, g.Safe); // something else has torn him away, or he fell
                EndHold();
                return;
            }
            Animator.Hold(pull, (int)(way * g.Bite * 0.99f));
            if (k < 1f) return;

            var hit = new HitInfo(this, hero, Attack.Data.Id, Attack.Data.Damage, hero.Body.Feet - new Vector2(0f, 14f));
            hero.LetGo(this, g.Safe);
            hero.TakeHit(hit, new Vector2(Facing * Attack.Data.Knockback, 0f));
            GameEvents.RaiseHit(hit);
            EndHold();

            static float Smooth(float x) { x = Math.Clamp(x, 0f, 1f); return x * x * (3f - 2f * x); }
        }

        private void EndHold()
        {
            Holding = false;
            bitten = true;
            Animator.Play(sprites.Get(Data.Grab.Anim), restart: true);
            Animator.Hold(sprites.Get(Data.Grab.Anim), Data.Grab.Bite); // the jaws; plays on from here, then it crawls again
        }
    }
}
