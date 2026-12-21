using System;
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
        /// <summary>True when it catches this blow on its shield: no damage, and it has already reacted.</summary>
        bool TryBlock(in HitInfo hit, AttackData attack) => false;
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

        /// <summary>The last Resolve hit a shield (whoever swings is thrown back a little).</summary>
        public bool Blocked { get; private set; }

        public AttackInstance(AttackData data, object owner) { Data = data; Owner = owner; }

        public bool IsActiveOnFrame(int frame) => frame >= Data.ActiveFrames[0] && frame <= Data.ActiveFrames[1];

        public Aabb HitboxAt(Vector2 feet, int facing) => Aabb.FromFeet(feet, Data.Hitbox, facing);

        /// <summary>Tests the hitbox against targets and applies hits. Returns how many were hit.</summary>
        public int Resolve(Vector2 feet, int facing, IEnumerable<IHittable> targets)
        {
            var box = HitboxAt(feet, facing);
            int count = 0;
            bool killed = false;
            Blocked = false;
            var feel = FeelData.Current;
            foreach (var t in targets)
            {
                if (!t.CanBeHit || alreadyHit.Contains(t) || !box.Intersects(t.Hurtbox)) continue;
                alreadyHit.Add(t);
                var point = (box.Center + t.Hurtbox.Center) * 0.5f;
                var hit = new HitInfo(Owner, t, Data.Id, Data.Damage, point);
                if (t.TryBlock(hit, Data))
                {
                    Blocked = true;
                    GameEvents.RaiseBlocked(hit);
                    GameClock.Hitstop(0.05f * feel.Hitstop.Scale);
                    continue;
                }
                t.TakeHit(hit, new Vector2(facing * Data.Knockback, -Data.Knockback * feel.EnemyKnockback.Lift));
                GameEvents.RaiseHit(hit);
                if (t is Enemies.EnemyActor { Alive: false }) killed = true;
                count++;
            }
            // hit-stop: the attack's own freeze (player.json) scaled by feel.json, a little longer on a kill
            if (count > 0)
                GameClock.Hitstop(MathF.Min(Data.Hitstop * feel.Hitstop.Scale + (killed ? feel.Hitstop.KillBonus : 0f), feel.Hitstop.Max));
            return count;
        }
    }
}
