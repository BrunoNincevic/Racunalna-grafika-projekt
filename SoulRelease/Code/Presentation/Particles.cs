using System;
using System.Collections.Generic;
using Stride.Core.Mathematics;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// Tiny 1 or 2 pixel particles (sparks, embers, dust). Each one flies, falls, slows down and fades from one colour
    /// to another. Draw them in the glow layer for light that shines in the dark, or in the world for dust.
    /// </summary>
    public sealed class Particles
    {
        private struct Particle
        {
            public Vector2 Pos, Vel;
            public float Age, Life, Gravity;
            public Color From, To;
            public int Size;
        }

        private readonly List<Particle> list = new();
        private readonly Random random = new();
        public int Max = 600;
        /// <summary>How quickly particles slow down in the air (per second).</summary>
        public float Drag = 2.5f;

        public int Count => list.Count;
        public Random Random => random;

        public void Emit(Vector2 pos, Vector2 vel, float life, Color from, Color to, float gravity = 0f, int size = 1)
        {
            if (list.Count >= Max) return;
            list.Add(new Particle { Pos = pos, Vel = vel, Life = life, From = from, To = to, Gravity = gravity, Size = size });
        }

        /// <summary>A random number between a and b.</summary>
        public float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

        public void Update(float dt)
        {
            if (dt <= 0f) return;
            float drag = MathF.Exp(-Drag * dt);
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var p = list[i];
                p.Age += dt;
                if (p.Age >= p.Life) { list.RemoveAt(i); continue; }
                p.Vel.Y += p.Gravity * dt;
                p.Vel *= drag;
                p.Pos += p.Vel * dt;
                list[i] = p;
            }
        }

        public void Clear() => list.Clear();

        /// <param name="shines">true for the glow layer (light is added), false for solid bits drawn in the world.</param>
        public void Draw(PixelRenderer r, bool shines = true)
        {
            foreach (var p in list)
            {
                float t = p.Age / p.Life;
                var c = Color.Lerp(p.From, p.To, t);
                float fade = 1f - t * t;
                r.FillRect(p.Pos.X, p.Pos.Y, p.Size, p.Size, new Color((byte)(c.R * fade), (byte)(c.G * fade), (byte)(c.B * fade), shines ? (byte)0 : (byte)(255 * fade))); // premultiplied
            }
        }
    }
}
