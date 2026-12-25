using System;
using System.Collections.Generic;
using SoulRelease.Game;
using SoulRelease.Physics2D;
using SoulRelease.Presentation;
using Stride.Core.Mathematics;

namespace SoulRelease.Combat
{
    /// <summary>How the smoke behind a Wraith behaves (enemies.json "trail").</summary>
    public sealed class TrailData
    {
        /// <summary>Seconds a puff lasts, and pixels between two of them.</summary>
        public float Life { get; set; } = 1f;
        public float Every { get; set; } = 7f;
        /// <summary>How wide a puff is when it has spread.</summary>
        public float Size { get; set; } = 22f;
        public int Damage { get; set; } = 1;
        public float Knockback { get; set; } = 90f;
    }

    /// <summary>Cold blue smoke that hangs in the air behind the Wraiths for a moment: it hurts the hero who gets into it.</summary>
    public sealed class Smoke
    {
        private const float FadeTime = 0.25f; // once its Wraith is gone or unseen
        private const float Ripe = 0.12f;     // a puff hurts only when the Wraith has left it behind
        private const float Spent = 0.75f;    // ...and no longer when this part of its life is over: it is nearly gone then

        private sealed class Puff { public Vector2 At, Drift; public float Age, Turn, Big = 1f, Fade = 1f; public bool Gone; public TrailData Data; public object Owner; }
        private readonly List<Puff> puffs = new();
        private readonly Random random = new();

        public int Count => puffs.Count;
        private float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

        public void Add(Vector2 at, TrailData data, object owner) =>
            puffs.Add(new Puff { At = at + new Vector2(Range(-4f, 4f), Range(-6f, 6f)), Drift = new Vector2(Range(-8f, 8f), Range(-14f, -2f)), Turn = Range(0f, 6f), Big = Range(0.75f, 1.35f), Data = data, Owner = owner });

        /// <summary>This one is gone or can't be seen any more: its smoke goes with it, and is harmless from now on.</summary>
        public void Vanish(object owner) { foreach (var p in puffs) if (p.Owner == owner) p.Gone = true; }
        public void Clear() => puffs.Clear();

        public static bool Hurts(float age, float life) => age > Ripe && age < life * Spent;

        public void Update(IHittable hero, float dt)
        {
            foreach (var p in puffs)
            {
                p.Age += dt; p.At += p.Drift * dt;
                if (p.Gone) { p.Fade -= dt / FadeTime; continue; }
                if (!Hurts(p.Age, p.Data.Life) || !hero.CanBeHit) continue;
                float r = p.Data.Size * 0.3f;
                var box = new Aabb(p.At.X - r, p.At.Y - r, r * 2f, r * 2f);
                if (!box.Intersects(hero.Hurtbox)) continue;
                float dir = hero.Hurtbox.Center.X < p.At.X ? -1f : 1f;
                var hit = new HitInfo(p.Owner, hero, "wraith_smoke", p.Data.Damage, (box.Center + hero.Hurtbox.Center) * 0.5f);
                hero.TakeHit(hit, new Vector2(dir * p.Data.Knockback, -p.Data.Knockback * 0.4f));
                GameEvents.RaiseHit(hit);
            }
            puffs.RemoveAll(p => p.Fade <= 0f || p.Age >= p.Data.Life);
        }

        public void Draw(PixelRenderer r)
        {
            if (puffs.Count == 0) return;
            r.BeginSmooth();
            foreach (bool heart in new[] { false, true }) // dark billows first, their pale hearts over them
                foreach (var p in puffs)
                {
                    float t = p.Age / p.Data.Life, k = MathF.Min(1f, p.Age / 0.1f) * (t < Spent ? 1f : (1f - t) / (1f - Spent)) * p.Fade;
                    float size = p.Data.Size * (0.6f + 0.4f * MathF.Min(1f, t * 2.5f)) * p.Big * (heart ? 0.95f : 1.7f);
                    var c = heart ? new Color(110, 160, 220) : new Color(44, 74, 140);
                    k *= heart ? 0.38f : 0.42f;
                    r.DrawShape(Shape.Puff, p.At, size, size * 0.9f, p.Turn + p.Age, new Color((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k), (byte)(255 * k * (heart ? 0.5f : 0.9f)))); // premultiplied
                }
            r.EndSmooth();
        }
    }
}
