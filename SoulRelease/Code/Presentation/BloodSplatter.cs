using System;
using System.Collections.Generic;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// Blood: drops that fly and fall, stretched along their flight, and the stains they leave on the floor and on
    /// ledges. Drops that land close together join into one stain. Stains dry up within a few seconds.
    /// </summary>
    public sealed class BloodSplatter
    {
        private struct Drop { public Vector2 Pos, Vel; public float Size, Age; public bool Stains; public Color Fresh, Dry; }
        private sealed class Stain { public float X, Y, Width, Left, Right, Age; public Color Fresh, Dry; }

        private const float Gravity = 560f, DropLife = 1.6f, WidestStain = 13f;

        /// <summary>Seconds until a stain has dried up.</summary>
        public float StainLife = 2f;

        private readonly List<Drop> drops = new();
        private int added;
        private readonly List<Stain> stains = new();

        public void Clear() { drops.Clear(); stains.Clear(); }

        public void Add(Vector2 at, Vector2 vel, float size, Color fresh, Color dry)
        {
            if (drops.Count < 700) drops.Add(new Drop { Pos = at, Vel = vel, Size = size, Stains = added++ % 5 < 2, Fresh = fresh, Dry = dry }); // two in five leave a stain: a little blood, not a pool
        }

        public void Update(TileMap map, float dt)
        {
            for (int i = stains.Count - 1; i >= 0; i--)
                if ((stains[i].Age += dt) >= StainLife) stains.RemoveAt(i);

            float drag = MathF.Exp(-0.8f * dt);
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                var d = drops[i];
                d.Age += dt;
                d.Vel.Y += Gravity * dt;
                d.Vel.X *= drag;
                var next = d.Pos + d.Vel * dt;
                int tx = TileMap.ToTile(next.X), ty = TileMap.ToTile(next.Y);
                float top = ty * TileMap.TileSize;
                bool gone = d.Age > DropLife;
                if (!gone && d.Vel.Y > 0f && d.Pos.Y <= top && IsFloor(map, tx, ty)) { if (d.Stains) Land(map, next.X, tx, ty, d); gone = true; }
                else if (map.Get(tx, ty) == TileKind.Solid) gone = true; // into a wall
                if (gone) { drops.RemoveAt(i); continue; }
                d.Pos = next;
                drops[i] = d;
            }
        }

        private static bool IsFloor(TileMap map, int tx, int ty) => map.Get(tx, ty) != TileKind.Empty && map.Get(tx, ty - 1) != TileKind.Solid;

        private void Land(TileMap map, float x, int tx, int ty, in Drop d)
        {
            float y = ty * TileMap.TileSize;
            foreach (var s in stains)
                if (s.Y == y && s.Fresh == d.Fresh && s.Width < WidestStain && MathF.Abs(s.X - x) < s.Width * 0.5f + 1.5f)
                {
                    s.Width = MathF.Min(WidestStain, s.Width + d.Size * 0.8f); // runs together with the one already here
                    s.Age *= 0.8f;
                    return;
                }
            if (stains.Count >= 160) stains.RemoveAt(0);
            stains.Add(new Stain
            {
                X = x, Y = y, Width = 1.5f + d.Size * 1.8f, Fresh = d.Fresh, Dry = d.Dry,
                Left = (IsFloor(map, tx - 1, ty) ? tx - 1 : tx) * TileMap.TileSize, // never hangs over an edge
                Right = (IsFloor(map, tx + 1, ty) ? tx + 2 : tx + 1) * TileMap.TileSize,
            });
        }

        /// <summary>Stains lie on the floor: draw them before the fighters.</summary>
        public void DrawStains(PixelRenderer r)
        {
            if (stains.Count == 0) return;
            r.BeginSmooth();
            foreach (var s in stains)
            {
                float t = s.Age / StainLife, fade = 0.9f * (1f - t * t), spread = MathF.Min(1f, 0.5f + s.Age * 6f);
                float left = MathF.Max(s.Left, s.X - s.Width * spread * 0.5f), right = MathF.Min(s.Right, s.X + s.Width * spread * 0.5f);
                if (right - left < 0.5f) continue;
                r.DrawShape(Shape.Dot, new Vector2((left + right) * 0.5f, s.Y + 0.9f), right - left, 2.6f * (1f - t * 0.4f), 0f, Tint(Color.Lerp(s.Fresh, s.Dry, MathF.Min(1f, t * 1.5f)), fade));
            }
            r.EndSmooth();
        }

        public void DrawDrops(PixelRenderer r)
        {
            if (drops.Count == 0) return;
            r.BeginSmooth();
            foreach (var d in drops)
                r.DrawShape(Shape.Dot, d.Pos, d.Size + d.Vel.Length() * 0.014f, d.Size, MathF.Atan2(d.Vel.Y, d.Vel.X), Tint(d.Fresh, Math.Clamp((DropLife - d.Age) * 5f, 0f, 1f)));
            r.EndSmooth();
        }

        private static Color Tint(Color c, float a) => new((byte)(c.R * a), (byte)(c.G * a), (byte)(c.B * a), (byte)(255 * a)); // premultiplied
    }
}
