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
        /// <summary>Parts that stick out of the hurtbox and can be struck as well (the Seraph's arm).</summary>
        IReadOnlyList<Aabb> Limbs => Array.Empty<Aabb>();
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

        /// <summary>
        /// Can a blow from this body land there? Only where the hitbox and the target overlap, and some part of that is
        /// not behind stone (seen from the body's middle or shoulders). Wooden ledges don't stop a blade.
        /// </summary>
        internal static bool Reaches(TileMap map, in Aabb body, in Aabb box, in Aabb target)
        {
            float x0 = MathF.Max(box.Left, target.Left) + 1f, x1 = MathF.Min(box.Right, target.Right) - 1f;
            float y0 = MathF.Max(box.Top, target.Top) + 1f, y1 = MathF.Min(box.Bottom, target.Bottom) - 1f;
            var middle = body.Center;
            var shoulders = new Vector2(middle.X, body.Top + 4f);
            for (int i = 0; i <= 2; i++)
            for (int j = 0; j <= 2; j++)
            {
                var spot = new Vector2(MathUtil.Lerp(x0, x1, i / 2f), MathUtil.Lerp(y0, y1, j / 2f));
                if (!map.StoneBetween(middle, spot) || !map.StoneBetween(shoulders, spot)) return true;
            }
            return false;
        }

        /// <summary>Tests the hitbox against targets and applies hits. Returns how many were hit.</summary>
        /// <param name="stone">The map, when stone should stop this attack (with the attacker's body); null = it goes through.</param>
        public int Resolve(Vector2 feet, int facing, IEnumerable<IHittable> targets, TileMap stone = null, Aabb body = default)
        {
            var box = HitboxAt(feet, facing);
            int count = 0;
            bool killed = false;
            Blocked = false;
            var feel = FeelData.Current;
            foreach (var t in targets)
            {
                if (!t.CanBeHit || alreadyHit.Contains(t)) continue;
                bool Lands(in Aabb p) => box.Intersects(p) && (stone == null || Reaches(stone, body, box, p));
                var part = t.Hurtbox;
                bool lands = Lands(part);
                if (!lands) foreach (var limb in t.Limbs) if (Lands(limb)) { part = limb; lands = true; break; }
                if (!lands) continue;
                alreadyHit.Add(t);
                var point = (box.Center + part.Center) * 0.5f;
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
