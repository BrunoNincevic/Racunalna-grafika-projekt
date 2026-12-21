using System;
using SoulRelease.Data;
using Stride.Core.Mathematics;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// Tiny square particles (hit sparks, slash streaks, dust). Every look comes from feel.json "particles";
    /// a kind missing there simply emits nothing. Runs on gameplay time, so sparks freeze during hit-stop.
    /// </summary>
    public sealed class FeelParticles
    {
        private struct P
        {
            public Vector2 Pos, Vel;
            public float Life, Age, Size, Gravity, Drag, Length, Angle, Thickness;
            public Color Color;
        }

        private readonly P[] items = new P[2048];
        private int count;
        private readonly Random rng = new();

        public int Count => count;

        public void Clear() => count = 0;

        /// <summary>A burst of one kind at a point, flying around a direction (radians, 0 = right, +y = down).</summary>
        public void Burst(ParticleKind kind, Vector2 at, float direction, int countOverride = -1)
        {
            if (kind == null) return;
            int max = Math.Min(items.Length, FeelData.Current.Particles.Max);
            int n = countOverride >= 0 ? countOverride : kind.Count;
            float spread = kind.Spread * MathF.PI / 180f;
            for (int i = 0; i < n && count < max; i++)
            {
                float angle = direction + (float)(rng.NextDouble() - 0.5) * spread;
                float speed = Range(kind.Speed);
                var c = kind.Colors is { Length: > 0 } ? kind.Colors[rng.Next(kind.Colors.Length)] : new[] { 255, 255, 255 };
                items[count++] = new P
                {
                    Pos = at,
                    Vel = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * speed,
                    Life = MathF.Max(0.01f, Range(kind.Life)),
                    Size = MathF.Round(Range(kind.Size)),
                    Gravity = kind.Gravity,
                    Drag = kind.Drag,
                    Length = kind.Length,
                    Thickness = MathF.Max(1f, kind.Thickness),
                    Angle = angle,
                    Color = new Color((byte)c[0], (byte)c[1], (byte)c[2]),
                };
            }
        }

        private float Range(float[] r) =>
            r is not { Length: > 0 } ? 1f : r.Length == 1 ? r[0] : r[0] + (float)rng.NextDouble() * (r[1] - r[0]);

        public void Update(float dt)
        {
            if (dt <= 0f) return;
            for (int i = 0; i < count; i++)
            {
                ref var p = ref items[i];
                p.Age += dt;
                if (p.Age >= p.Life) { items[i--] = items[--count]; continue; }
                p.Vel.Y += p.Gravity * dt;
                p.Vel *= MathF.Pow(MathF.Max(0.0001f, p.Drag), dt * 10f);
                p.Pos += p.Vel * dt;
            }
        }

        public void Draw(PixelRenderer r)
        {
            for (int i = 0; i < count; i++)
            {
                ref var p = ref items[i];
                float left = 1f - p.Age / p.Life;
                // fade out, premultiplied
                byte a = (byte)(255 * MathF.Min(1f, left * 1.6f));
                var c = new Color((byte)(p.Color.R * a / 255), (byte)(p.Color.G * a / 255), (byte)(p.Color.B * a / 255), a);
                if (p.Length > 0f)
                {
                    // a cut line: shrinks from both ends as it fades
                    float len = p.Length * left;
                    var d = new Vector2(MathF.Cos(p.Angle), MathF.Sin(p.Angle));
                    int steps = Math.Max(1, (int)len);
                    for (int s = 0; s <= steps; s++)
                    {
                        var q = p.Pos + d * (s - steps / 2f);
                        r.FillRect(MathF.Floor(q.X), MathF.Floor(q.Y), p.Thickness, p.Thickness, c);
                    }
                    continue;
                }
                float size = MathF.Max(1f, MathF.Round(p.Size * MathF.Min(1f, left * 1.5f)));
                r.FillRect(MathF.Floor(p.Pos.X - size / 2), MathF.Floor(p.Pos.Y - size / 2), size, size, c);
            }
        }
    }
}
