using System;
using System.Collections.Generic;
using SoulRelease.Data;
using SoulRelease.Game;
using SoulRelease.Physics2D;
using SoulRelease.Presentation;
using Stride.Core.Mathematics;

namespace SoulRelease.Combat
{
    public sealed class Projectile
    {
        public ProjectileData Data;
        public SpriteSet Sprites;
        public Vector2 Position;
        public Vector2 Velocity;
        public object Owner;
        public float Age;
        public bool Dead;
        public bool Past;

        public Aabb Box => new Aabb(Position.X - Data.Size[0] / 2, Position.Y - Data.Size[1] / 2, Data.Size[0], Data.Size[1]);
    }

    /// <summary>All flying projectiles (Bone Caster bolts for now). Definitions live in projectiles.json.</summary>
    public sealed class ProjectileSystem
    {
        private readonly Dictionary<string, (ProjectileData Data, SpriteSet Sprites)> types = new();
        public readonly List<Projectile> Active = new();
        /// <summary>Shots that just burst (only those with a "hit" animation).</summary>
        private readonly List<(SpriteAnim Anim, Vector2 At, float Age)> bursts = new();
        public int TotalFired { get; private set; }
        /// <summary>Where the released soul is (null = with him): shots of those it draws follow it.</summary>
        public Vector2? Soul { get; set; }
        /// <summary>Waves in the floor and falling stones (the Husks).</summary>
        public readonly Tremors Tremors;
        /// <summary>What the Wraiths leave behind them.</summary>
        public readonly Smoke Smoke = new();

        public ProjectileSystem(ProjectileDataFile file, SpriteLibrary library)
        {
            foreach (var p in file.Projectiles) types[p.Id] = (p, library.LoadSet(p.Sprites));
            Tremors = new Tremors(library);
        }

        public void Fire(string id, Vector2 from, Vector2 direction, object owner)
        {
            if (!types.TryGetValue(id, out var t)) return;
            if (direction.LengthSquared() < 0.0001f) direction = Vector2.UnitX;
            direction.Normalize();
            TotalFired++;
            GameEvents.RaiseProjectileFired(from);
            Active.Add(new Projectile { Data = t.Data, Sprites = t.Sprites, Position = from, Velocity = direction * t.Data.Speed, Owner = owner });
        }

        public void Update(TileMap map, IHittable target, Vector2 targetCenter, float dt)
        {
            if (dt <= 0f) return;
            Tremors.Update(map, target, dt);
            Smoke.Update(target, dt);
            foreach (var p in Active)
            {
                p.Age += dt;
                if (p.Data.Homing > 0f)
                {
                    var aim = p.Owner is Enemies.EnemyActor { Lured: true } && Soul is { } soul ? soul : targetCenter;
                    float want = MathF.Atan2(aim.Y - p.Position.Y, aim.X - p.Position.X);
                    float have = MathF.Atan2(p.Velocity.Y, p.Velocity.X);
                    float diff = MathF.IEEERemainder(want - have, MathF.PI * 2);
                    if (MathF.Abs(diff) > 1.2f) p.Past = true; // it has missed him: no turning back in a big curve
                    float turn = p.Past ? 0f : Math.Clamp(diff * 3f, -1f, 1f) * MathUtil.DegreesToRadians(p.Data.Homing) * dt;
                    float a = have + turn;
                    p.Velocity = new Vector2(MathF.Cos(a), MathF.Sin(a)) * p.Data.Speed;
                }
                p.Position += p.Velocity * dt;

                if (p.Age > p.Data.Lifetime) { p.Dead = true; continue; }
                // stone stops it, or only the arena's outer walls and ground if it is magic that goes through
                bool stopped = p.Data.ThroughStone
                    ? p.Position.X < map.Interior.Left || p.Position.X > map.Interior.Right || p.Position.Y > map.Interior.Bottom
                    : map.Get(TileMap.ToTile(p.Position.X), TileMap.ToTile(p.Position.Y)) == TileKind.Solid;
                if (stopped) { p.Dead = true; GameEvents.RaiseProjectileLanded(p.Position); continue; }

                if (target.CanBeHit && p.Box.Intersects(target.Hurtbox))
                {
                    var hit = new HitInfo(p.Owner, target, p.Data.Id, p.Data.Damage, p.Position);
                    var push = p.Velocity; push.Normalize();
                    target.TakeHit(hit, new Vector2(MathF.Sign(push.X) * p.Data.Knockback, -p.Data.Knockback * 0.35f));
                    GameEvents.RaiseHit(hit);
                    GameEvents.RaiseProjectileLanded(p.Position);
                    p.Dead = true;
                }
            }
            foreach (var p in Active) if (p.Dead && p.Sprites.Has("hit")) bursts.Add((p.Sprites.Get("hit"), p.Position, 0f));
            for (int i = bursts.Count - 1; i >= 0; i--)
            {
                var b = bursts[i];
                if ((b.Age += dt) >= b.Anim.Duration) bursts.RemoveAt(i); else bursts[i] = b;
            }
            Active.RemoveAll(p => p.Dead);
        }

        public void Clear() { Active.Clear(); bursts.Clear(); Tremors.Clear(); Smoke.Clear(); }

        public void Draw(PixelRenderer r)
        {
            Tremors.Draw(r);
            Smoke.Draw(r);
            foreach (var p in Active)
            {
                var anim = p.Sprites.Get("fly");
                int frame = (int)(p.Age * anim.Fps) % anim.Frames.Length;
                r.DrawRotated(anim, frame, p.Position, MathF.Atan2(p.Velocity.Y, p.Velocity.X) + (anim.Facing < 0 ? MathF.PI : 0f), Color.White); // art that flies left is turned round
            }
            foreach (var b in bursts) r.DrawRotated(b.Anim, Math.Min((int)(b.Age * b.Anim.Fps), b.Anim.Frames.Length - 1), b.At, 0f, Color.White);
        }
    }
}
