using System;
using System.Collections.Generic;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// Little bones knocked out of a skeleton: they tumble through the air, bounce on the floor, come to rest
    /// and crumble to dust. Drawn with smooth shapes (SmoothShapes), so they turn freely.
    /// </summary>
    public sealed class BoneDebris
    {
        private static readonly (Shape Shape, float W, float H)[] Kinds = { (Shape.Bone, 7.5f, 3f), (Shape.Rib, 6f, 3f), (Shape.Splinter, 4f, 1.4f) };

        private static readonly Color Light = new(236, 228, 204);
        private const float Gravity = 620f, FadeTime = 0.6f, DustRate = 16f;

        private struct Bone { public Vector2 Pos, Vel; public float Age, Life, Turn, Spin, Scale; public int Shape; public bool Rests; }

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
                    Life = Range(1.5f, 2.3f), Turn = Range(0f, 6.28f), Scale = Range(0.8f, 1.15f), Spin = Range(8f, 20f) * (i % 2 == 0 ? 1f : -1f),
                    Shape = i % 5 < 2 ? 0 : i % 5 == 2 ? 1 : 2, // two long bones, a rib and two splinters in every five
                });
        }

        /// <param name="dust">Told where a flake comes off a crumbling bone.</param>
        public void Update(TileMap map, float dt, Action<Vector2> dust)
        {
            for (int i = bones.Count - 1; i >= 0; i--)
            {
                var b = bones[i];
                b.Age += dt;
                if (b.Age >= b.Life) { bones.RemoveAt(i); continue; }
                if (b.Age > b.Life - FadeTime && Range(0f, 1f) < DustRate * dt)
                {
                    float along = Range(-0.5f, 0.5f) * Kinds[b.Shape].W * b.Scale;
                    dust(b.Pos + new Vector2(MathF.Cos(b.Turn) * along, MathF.Sin(b.Turn) * along - 1.5f));
                }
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
                        if (b.Vel.Y < 70f) { b.Rests = true; b.Turn = MathF.Round(b.Turn / MathF.PI) * MathF.PI; } // lies flat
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
            if (bones.Count == 0) return;
            r.BeginSmooth();
            foreach (var b in bones)
            {
                var (shape, w, h) = Kinds[b.Shape];
                float fade = Math.Clamp((b.Life - b.Age) / FadeTime, 0f, 1f);
                r.DrawShape(shape, b.Pos - new Vector2(0f, h * b.Scale * 0.5f), w * b.Scale, h * b.Scale, b.Turn,
                    new Color((byte)(Light.R * fade), (byte)(Light.G * fade), (byte)(Light.B * fade), (byte)(255 * fade))); // premultiplied
            }
            r.EndSmooth();
        }
    }
}
