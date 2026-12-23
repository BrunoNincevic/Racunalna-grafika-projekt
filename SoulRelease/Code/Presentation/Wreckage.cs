using System;
using System.Collections.Generic;
using Stride.Core.Mathematics;
using Stride.Graphics;

namespace SoulRelease.Presentation
{
    /// <summary>What is left when a boss breaks something: dust, splinters of stone, and pieces of pictures that fly, bounce and fade.</summary>
    public sealed class Wreckage
    {
        private static readonly Color Stone = new(126, 124, 134), StoneDark = new(52, 50, 60);
        public static readonly Color DustPale = new(150, 144, 146), DustDim = new(70, 66, 74);

        private sealed class Chunk { public Texture Tex; public RectangleF Part; public Vector2 Pos, Vel; public float Angle, Spin, Life, Age; public bool Flip; }
        private readonly List<Chunk> chunks = new();
        public readonly Particles Dust = new() { Max = 900 };
        /// <summary>Height of the floor the pieces come to rest on.</summary>
        public float Floor;

        public void Update(float dt)
        {
            Dust.Update(dt);
            for (int i = chunks.Count - 1; i >= 0; i--)
            {
                var k = chunks[i];
                k.Age += dt;
                if (k.Age > k.Life) { chunks.RemoveAt(i); continue; }
                k.Vel.Y += 700f * dt; k.Pos += k.Vel * dt; k.Angle += k.Spin * dt;
                float lie = Floor - 5f;
                if (k.Pos.Y > lie && k.Vel.Y > 0f && k.Pos.Y < lie + 24f)
                {
                    k.Pos.Y = lie;
                    if (k.Vel.Y > 120f) Puff(k.Pos, 1, 25f);
                    k.Vel = new Vector2(k.Vel.X * 0.45f, -k.Vel.Y * 0.22f); k.Spin *= 0.4f;
                }
            }
        }

        public void Puff(Vector2 at, int count, float speed, float gravity = -12f, float size = 1f)
        {
            for (int i = 0; i < count; i++)
                Dust.Emit(at + new Vector2(Dust.Range(-6f, 6f), Dust.Range(-4f, 2f)), new Vector2(Dust.Range(-speed, speed), -Dust.Range(0f, speed * 0.7f)), Dust.Range(0.4f, 1f), DustPale, DustDim, gravity, Dust.Range(5f, 13f) * size, Look.Puff);
        }

        public void Debris(Vector2 at, int count)
        {
            for (int i = 0; i < count; i++)
                Dust.Emit(at + new Vector2(Dust.Range(-10f, 10f), Dust.Range(-8f, 8f)), new Vector2(Dust.Range(-150f, 150f), -Dust.Range(20f, 210f)), Dust.Range(0.4f, 0.9f), Stone, StoneDark, 620f, Dust.Range(1.4f, 4.2f));
        }

        /// <summary>Cuts a prop into pieces and sends them flying.</summary>
        public void Shatter(WorldArt.Piece p, Vector2 push, int size, float spread = 1f)
        {
            for (int y = 0; y < p.Tex.Height; y += size)
            for (int x = 0; x < p.Tex.Width; x += size)
            {
                float pw = Math.Min(size, p.Tex.Width - x), ph = Math.Min(size, p.Tex.Height - y);
                float sx = p.Flip ? p.Tex.Width - x - pw : x;
                chunks.Add(new Chunk
                {
                    Tex = p.Tex, Part = new RectangleF(sx, y, pw, ph), Flip = p.Flip,
                    Pos = p.At + new Vector2(x + pw / 2f, y + ph / 2f), Vel = push * Dust.Range(1f / spread, spread) + new Vector2(Dust.Range(-110f, 110f), Dust.Range(-130f, 60f)),
                    Spin = Dust.Range(-7f, 7f), Life = Dust.Range(1.1f, 2.2f),
                });
            }
            for (int i = 0; i < 26; i++) Puff(p.At + new Vector2(Dust.Range(0f, p.Tex.Width), Dust.Range(0f, p.Tex.Height)), 1, 40f);
        }

        /// <summary>One loose piece, drawn whole.</summary>
        public void Throw(Texture tex, Vector2 at, Vector2 vel) => chunks.Add(new Chunk
        {
            Tex = tex, Part = new RectangleF(0f, 0f, tex.Width, tex.Height), Pos = at, Vel = vel, Spin = Dust.Range(-9f, 9f), Life = Dust.Range(1.6f, 3.2f),
        });

        public void DrawChunks(PixelRenderer r)
        {
            foreach (var k in chunks)
            {
                byte a = (byte)(255 * MathUtil.Clamp((k.Life - k.Age) / 0.35f, 0f, 1f));
                r.DrawChunk(k.Tex, k.Part, k.Pos, k.Angle, new Color(a, a, a, a), k.Flip);
            }
        }

        public void DrawDust(PixelRenderer r) => Dust.Draw(r, shines: false);
    }
}
