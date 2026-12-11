using System.Collections.Generic;
using SoulRelease.Data;
using SoulRelease.Game;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Combat
{
    /// <summary>Anything a hitbox can hit: enemies, the player, later breakable props.</summary>
    public interface IHittable
    {
        Aabb Hurtbox { get; }
        bool CanBeHit { get; }
        void TakeHit(in HitInfo hit, Vector2 knockback);
    }

    /// <summary>
    /// One swing in progress. Remembers who it already hit so a hitbox that stays live for several
    /// frames only hits each target once.
    /// </summary>
    public sealed class AttackInstance
    {
        public readonly AttackData Data;
        public readonly object Owner;
        private readonly HashSet<IHittable> alreadyHit = new();

        public AttackInstance(AttackData data, object owner) { Data = data; Owner = owner; }

        public bool IsActiveOnFrame(int frame) => frame >= Data.ActiveFrames[0] && frame <= Data.ActiveFrames[1];

        public Aabb HitboxAt(Vector2 feet, int facing) => Aabb.FromFeet(feet, Data.Hitbox, facing);

        /// <summary>Tests the hitbox against targets and applies hits. Returns how many were hit.</summary>
        public int Resolve(Vector2 feet, int facing, IEnumerable<IHittable> targets)
        {
            var box = HitboxAt(feet, facing);
            int count = 0;
            foreach (var t in targets)
            {
                if (!t.CanBeHit || alreadyHit.Contains(t) || !box.Intersects(t.Hurtbox)) continue;
                alreadyHit.Add(t);
                var point = (box.Center + t.Hurtbox.Center) * 0.5f;
                var hit = new HitInfo(Owner, t, Data.Id, Data.Damage, point);
                t.TakeHit(hit, new Vector2(facing * Data.Knockback, -Data.Knockback * 0.35f));
                GameEvents.RaiseHit(hit);
                count++;
            }
            if (count > 0) GameClock.Hitstop(Data.Hitstop);
            return count;
        }
    }
}
