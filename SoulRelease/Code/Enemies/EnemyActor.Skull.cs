using System;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Enemies
{
    /// <summary>
    /// The Spitting Skull ("spitter"). Drifts about where it is until it sees the hero, then hovers to one side above him and
    /// spits. Unlike the Wraith it is solid: stone stops it, hides him from it, and stops what it spits.
    /// </summary>
    public sealed partial class EnemyActor
    {
        private Vector2 home, lastSeen, hoverSpot;
        private bool homeSet;
        private float spotTimer;
        private int side;

        private void UpdateSpitter(TileMap map, Target target, float dt)
        {
            if (!homeSet) { homeSet = true; home = Body.Feet; patrolDir = Random.Shared.Next(2) == 0 ? -1 : 1; }
            Animator.Play(sprites.Get("idle"));
            var center = Body.Box.Center;
            float bob = MathF.Sin(bobTime * 2.6f) * 12f;
            bool knew = Aggro;
            if (!target.Valid || !Notices(map, target, dt))
            {
                if (knew) home = Body.Feet; // lost him: stays around here
                if (Body.WallContact == patrolDir || (Body.Feet.X - home.X) * patrolDir > 70f) patrolDir = -patrolDir;
                Facing = patrolDir;
                Body.Velocity = Approach(Body.Velocity, new Vector2(patrolDir * Data.MoveSpeed * Data.PatrolSpeed, (home.Y - Body.Feet.Y) * 0.8f + bob), Data.Accel * dt);
                return;
            }
            if (!knew && !Lured) attackCooldown = MathF.Max(attackCooldown, 0.6f); // a moment between seeing him and the first shot

            bool sees = InView(map, target.Center);
            if (sees || Lured || Hunting || lastSeen == Vector2.Zero) lastSeen = target.Center;
            Facing = target.Center.X < center.X ? -1 : 1;
            spotTimer -= dt;
            if (!sees) { hoverSpot = lastSeen; spotTimer = 0f; } // back to where it last saw him
            else if (spotTimer <= 0f || Vector2.Distance(hoverSpot, target.Center) > Data.KeepDistance[1] + 40f) { hoverSpot = PickHover(map, target.Center, center); spotTimer = 0.5f; }

            var way = hoverSpot - center;
            float far = way.Length();
            if (far > 1f) way *= Data.MoveSpeed * MathF.Min(1f, far / 30f) / far;
            way.Y += bob;
            Body.Velocity = Approach(Body.Velocity, way, Data.Accel * dt);

            if (attackCooldown <= 0f && sees && !target.IsSoul && Data.Attack != null && Vector2.Distance(center, target.Center) < Data.KeepDistance[1] + 60f)
            {
                StartAttack();
                if (Random.Shared.Next(3) == 0) side = -side; // and then sometimes over to his other side
                spotTimer = 0f;
            }
        }

        /// <summary>A free place beside and above him from which it can see him, on the side it is on if there is one.</summary>
        private Vector2 PickHover(TileMap map, Vector2 hero, Vector2 center)
        {
            if (side == 0) side = center.X < hero.X ? -1 : 1;
            float near = Data.KeepDistance[0], wide = Data.KeepDistance[1], up = -Data.HoverOffset[1];
            foreach (int s in new[] { side, -side })
            foreach (var (dx, dy) in new[] { ((near + wide) / 2f, up), (near, up * 1.3f), (wide, up * 0.5f), (near, up * 0.4f), (near * 0.5f, up * 1.6f) })
            {
                var spot = hero + new Vector2(s * dx, -dy);
                var feet = spot + new Vector2(0f, Body.Height * 0.5f);
                if (Physics.InStone(Body, map, feet - Body.Feet) || map.StoneBetween(spot, hero)) continue;
                side = s;
                return spot;
            }
            return hero + new Vector2(side * near * 0.5f, -up * 0.5f);
        }
    }
}
