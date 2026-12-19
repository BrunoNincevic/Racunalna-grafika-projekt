using System;
using System.Collections.Generic;
using Stride.Core.Mathematics;
using Stride.Graphics;

namespace SoulRelease.Presentation
{
    /// <summary>What a particle looks like.</summary>
    public enum Shape
    {
        Dot,      // round with a clean edge: blood, ash, sparks
        Puff,     // a soft cloud: dust
        Bone, Rib, Splinter,
    }

    /// <summary>
    /// Smooth white shapes for particles, painted in code and tinted when drawn. Each comes in several sizes, and the
    /// one closest to its size on the screen is used, so small ones don't shimmer.
    /// </summary>
    public sealed class SmoothShapes : IDisposable
    {
        private static readonly int[] Sizes = { 8, 16, 32, 64 };
        private readonly GraphicsDevice device;
        private readonly Dictionary<(Shape, int), Texture> made = new();

        public SmoothShapes(GraphicsDevice device) => this.device = device;

        /// <param name="pixels">How wide it will be on the screen, in real pixels.</param>
        public Texture Get(Shape shape, float pixels)
        {
            int size = Sizes[^1];
            foreach (int s in Sizes) if (s >= pixels) { size = s; break; }
            if (made.TryGetValue((shape, size), out var t)) return t;
            const int fine = 4; // samples per side of a pixel: soft edges
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float cover = 0f, shine = 0f;
                for (int i = 0; i < fine * fine; i++)
                {
                    float u = (x + (i % fine + 0.5f) / fine) / size * 2f - 1f, v = (y + (i / fine + 0.5f) / fine) / size * 2f - 1f;
                    var (c, s) = Paint(shape, u, v);
                    cover += c; shine += c * s;
                }
                byte light = (byte)(255 * shine / (fine * fine));
                px[y * size + x] = new Color(light, light, light, (byte)(255 * cover / (fine * fine))); // premultiplied
            }
            return made[(shape, size)] = Texture.New2D(device, size, size, PixelFormat.R8G8B8A8_UNorm, px);
        }

        /// <summary>How much of the shape is at u, v (-1..1) and how bright it is there.</summary>
        private static (float Cover, float Shine) Paint(Shape shape, float u, float v)
        {
            float d = MathF.Sqrt(u * u + v * v);
            switch (shape)
            {
                case Shape.Dot: return (Math.Clamp((0.95f - d) / 0.25f, 0f, 1f), 1f);
                case Shape.Puff: { float a = Math.Clamp(1f - d, 0f, 1f); return (a * a * (3f - 2f * a), 1f); }
                case Shape.Bone: // drawn 2.5 times wider than high
                {
                    float x = MathF.Abs(u) * 2.5f, y = MathF.Abs(v);
                    float kx = x - 2.05f, ky = y - 0.45f;
                    bool inside = x < 2.1f && y < 0.34f || kx * kx + ky * ky < 0.185f;
                    return (inside ? 1f : 0f, v > 0.12f ? 0.72f : 1f);
                }
                case Shape.Rib: // drawn twice as wide as high: a piece of a ring
                {
                    float x = u, y = v * 0.5f - 0.72f, ring = MathF.Sqrt(x * x + y * y);
                    return (MathF.Abs(ring - 1.02f) < 0.13f * (1.15f - x * x * 0.7f) && MathF.Abs(x) < 0.92f ? 1f : 0f, ring < 1f ? 0.72f : 1f);
                }
                default: return (MathF.Abs(v) < 0.95f * (1f - u * u) ? 1f : 0f, v > 0.1f ? 0.75f : 1f);
            }
        }

        public void Dispose() { foreach (var t in made.Values) t.Dispose(); made.Clear(); }
    }
}
