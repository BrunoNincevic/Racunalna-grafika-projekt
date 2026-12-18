using System;
using System.Collections.Generic;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// Little bones knocked out of a skeleton: they tumble through the air, bounce on the floor, come to rest
    /// and fade. Each is a few pixels painted from the patterns below (x = bone, o = its shaded side).
    /// </summary>
    public sealed class BoneDebris
    {
        // every row is one bone, seen at the angles it tumbles through
        private static readonly string[][][] Shapes =
        {
            new[] // a long bone with knobs at both ends
            {
                new[] { "x.....x", "xxxxxxx", "o.....o" },
                new[] { "xx....", ".xx...", "..xx..", "...xxo", "....oo" },
                new[] { "x.x", ".x.", ".x.", ".x.", ".x.", "o.o" },
                new[] { "....xx", "...xx.", "..xx..", "oxx...", "oo...." },
            },
            new[] // a rib
            {
                new[] { ".xxx.", "x...x", "o...." },
                new[] { "xx.", "..x", "..x", ".o." },
                new[] { "....x", "o...x", ".ooo." },
                new[] { ".x.", "x..", "x..", ".oo" },
            },
            new[] // a splinter
            {
                new[] { "xxo" }, new[] { "x.", ".o" }, new[] { "x", "x", "o" }, new[] { ".x", "o." },
            },
        };

        private static readonly Color Light = new(236, 228, 204), Shade = new(150, 138, 118);
        private const float Gravity = 620f, FadeTime = 0.5f;

        private struct Bone { public Vector2 Pos, Vel; public float Age, Life, Turn, Spin; public int Shape; public bool Rests; }

        private readonly List<Bone> bones = new();
        private readonly Random random = new();

        private float Range(float a, float b) => a + random.NextSingle() * (b - a);

        public void Clear() => bones.Clear();

        /// <param name="dir">-1 or 1: the side most of them fly to; 0 = both ways.</param>
        public void Burst(Vector2 at, Vector2 spread, float dir, int count, float force)
        {
            for (int i = 0; i < count && bones.Count < 160; i++)
                bones.Add(new Bone
                {
                    Pos = at + new Vector2(Range(-spread.X, spread.X), Range(-spread.Y, spread.Y)),
                    Vel = new Vector2(dir * Range(0f, 60f) + Range(-55f, 55f), Range(-190f, -60f)) * force,
                    Life = Range(1.5f, 2.3f), Turn = Range(0f, 4f), Spin = Range(8f, 18f) * (i % 2 == 0 ? 1f : -1f),
                    Shape = i % 5 < 2 ? 0 : i % 5 == 2 ? 1 : 2, // two long bones, a rib and two splinters in every five
                });
        }

        public void Update(TileMap map, float dt)
        {
            for (int i = bones.Count - 1; i >= 0; i--)
            {
                var b = bones[i];
                b.Age += dt;
                if (b.Age >= b.Life) { bones.RemoveAt(i); continue; }
                if (!b.Rests)
                {
                    b.Vel.Y += Gravity * dt;
                    b.Turn += b.Spin * dt;
                    float x = b.Pos.X + b.Vel.X * dt, y = b.Pos.Y + b.Vel.Y * dt;
                    if (map.Get(TileMap.ToTile(x), TileMap.ToTile(b.Pos.Y - 1f)) == TileKind.Solid) { b.Vel.X *= -0.4f; x = b.Pos.X; }
                    int ty = TileMap.ToTile(y);
                    var under = map.Get(TileMap.ToTile(x), ty);
                    float top = ty * TileMap.TileSize;
                    if (b.Vel.Y > 0f && b.Pos.Y <= top && (under == TileKind.Solid || under == TileKind.OneWay))
                    {
                        y = top;
                        if (b.Vel.Y < 70f) { b.Rests = true; b.Turn = 0f; } // lies flat
                        else { b.Vel.Y *= -0.4f; b.Vel.X *= 0.6f; b.Spin *= 0.6f; }
                    }
                    b.Pos = new Vector2(x, y);
                }
                bones[i] = b;
            }
        }

        /// <summary>In the world layer, so the soul's darkness covers them too.</summary>
        public void Draw(PixelRenderer r)
        {
            foreach (var b in bones)
            {
                var angles = Shapes[b.Shape];
                var rows = angles[((int)MathF.Floor(b.Turn) % 4 + 4) % 4];
                float fade = Math.Clamp((b.Life - b.Age) / FadeTime, 0f, 1f);
                float left = MathF.Round(b.Pos.X) - rows[0].Length / 2, top = MathF.Round(b.Pos.Y) - rows.Length;
                for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                {
                    if (rows[y][x] == '.') continue;
                    var c = rows[y][x] == 'x' ? Light : Shade;
                    r.FillRect(left + x, top + y, 1, 1, new Color((byte)(c.R * fade), (byte)(c.G * fade), (byte)(c.B * fade), (byte)(255 * fade))); // premultiplied
                }
            }
        }
    }
}
