using System;
using SoulRelease.Data;
using SoulRelease.Physics2D;
using SoulRelease.Player;
using Stride.Core.Mathematics;

namespace SoulRelease.Enemies
{
    /// <summary>
    /// The released soul: whoever is near it and sees it leaves the hero alone, goes there and strikes at it, each with
    /// its own blows. It can't be hurt. (The Censer Nun and the Bone Priest have nothing to strike with: they only come.)
    /// </summary>
    public sealed partial class EnemyActor
    {
        /// <summary>A soul no higher than this over its feet is near enough to strike at from the floor.</summary>
        private const float SoulReach = 110f;

        private bool drawn; // has seen this soul: stays after it until it goes home, or this one loses interest

        /// <summary>Near enough to notice the soul, and no stone in between.</summary>
        private bool SeesSoul(TileMap map, Vector2 soul)
        {
            if (Data.Brain is "wallcrawler" or "dummy") return false;
            if (Data.Seraph != null) return true; // there is only her own hall
            var off = soul - Body.Box.Center;
            float wide = Data.Boss ? 420f : 300f, high = Data.Boss ? 260f : 200f; // those who need no eyes for the hero
            if (Data.NeedsSight || Data.Brain == "crawler")
            {
                wide = Data.SightRange[0];
                high = (Data.SightRange.Length > 1 ? Data.SightRange[1] : 80f) + 40f; // it shines
                if (Data.NeedsSight && !Aggro && off.X * Facing < 0f) wide = Data.SightBehind;
            }
            return MathF.Abs(off.X) <= wide && MathF.Abs(off.Y) <= high && InView(map, soul);
        }

        /// <summary>One that can jump (the Ghoul; the Ravager's sword is long enough) goes up for the soul in the middle of its swing, so that the claws come through it.</summary>
        private void LeapAtSoul(TileMap map, Target target, AttackData a)
        {
            if (!Data.CanJump || Data.Boss || Data.Ravager != null || Body.Flying || !Body.Grounded || a.Hitbox == null || Animator.Frame < a.ActiveFrames[0] - 2) return;
            float rise = Body.Feet.Y + a.Hitbox.Y + a.Hitbox.H * 0.5f - target.Center.Y;
            if (rise < 8f) return;
            lunged = true; // instead of the lunge
            float up = MathF.Min(MathF.Sqrt(2f * Data.Gravity * rise), Data.JumpVelocity), dx = target.Center.X - Body.Feet.X;
            Body.Velocity.Y = -up;
            // it comes down where there is floor: past an edge it only goes straight up
            Body.Velocity.X = EdgeAhead(map, Facing, 30f) || WallAhead(map, Facing, 12f) ? 0f : Math.Clamp(dx - Facing * 16f, -30f, 30f) / (up / Data.Gravity);
        }

        private Target PickTarget(EnemyContext ctx, float dt)
        {
            lureTimer -= dt;
            bool luring = ctx.Soul != null && ctx.Soul.IsLuring && lureTimer > 0f && Current is not (State.Dead or State.Spawning);
            if (!luring) drawn = false;
            else if (!drawn && SeesSoul(ctx.Map, ctx.Soul.Position))
            {
                drawn = true;
                dashCooldown = 0f; // the Ravager rushes at it right away
                if (Data.Boss) huskTimer = MathF.Min(huskTimer, 0.3f); // so little time: Gormaul doesn't waste it on walking
            }
            Lured = drawn;
            if (!Lured) return new Target(ctx.Player.Body.Feet, ctx.Player.Body.Box.Center, ctx.Player.Alive, false);

            // it hovers: for someone it can be reached from it counts as standing on the same floor
            var soul = ctx.Soul.Position;
            float up = Body.Feet.Y - soul.Y;
            return new Target(new Vector2(soul.X, up > -10f && up < SoulReach ? Body.Feet.Y : soul.Y + 26f), soul, true, true);
        }
    }
}
