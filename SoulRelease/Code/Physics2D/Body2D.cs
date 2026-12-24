using System;
using Stride.Core.Mathematics;

namespace SoulRelease.Physics2D
{
    /// <summary>
    /// A moving box. Position is the FEET point (bottom centre), which is also where sprites are anchored,
    /// so the art and the collision box can change independently.
    /// </summary>
    public sealed class Body2D
    {
        public Vector2 Feet;
        public Vector2 Velocity;
        public float Width;
        public float Height;

        public bool Grounded { get; internal set; }
        public bool OnOneWay { get; internal set; }
        public int WallContact { get; internal set; } // -1 left, +1 right, 0 none

        /// <summary>While above zero, one-way platforms are ignored (dropping down through them).</summary>
        public float DropThroughTimer;

        /// <summary>Flying bodies ignore gravity and one-way platforms.</summary>
        public bool Flying;

        public Body2D(float width, float height) { Width = width; Height = height; }

        public Aabb Box => new Aabb(Feet.X - Width * 0.5f, Feet.Y - Height, Width, Height);
    }

    public static class Physics
    {
        private const float MaxSubstep = 6f; // pixels, smaller than a tile so nothing tunnels
        private const float Skin = 0.01f;

        /// <summary>Moves the body by its velocity, colliding with the tile map. X first, then Y.</summary>
        public static void Move(Body2D b, TileMap map, float dt)
        {
            if (dt <= 0f) return;
            if (b.DropThroughTimer > 0f) b.DropThroughTimer -= dt;

            bool wasGrounded = b.Grounded;
            b.Grounded = false;
            b.OnOneWay = false;
            b.WallContact = 0;

            Vector2 delta = b.Velocity * dt;
            int steps = Math.Max(1, (int)MathF.Ceiling(MathF.Max(MathF.Abs(delta.X), MathF.Abs(delta.Y)) / MaxSubstep));
            Vector2 step = delta / steps;

            for (int i = 0; i < steps; i++)
            {
                if (step.X != 0f) StepX(b, map, step.X);
                if (step.Y != 0f) StepY(b, map, step.Y);
                else if (wasGrounded) StepY(b, map, Skin * 2f); // keep ground contact while standing
            }
        }

        /// <summary>True when the body is inside stone.</summary>
        public static bool InStone(Body2D b, TileMap map, Vector2 offset = default, float slack = 0.1f) // touching is not overlapping
        {
            float x = b.Feet.X + offset.X, y = b.Feet.Y + offset.Y, half = b.Width * 0.5f;
            for (int ty = TileMap.ToTile(y - b.Height + slack); ty <= TileMap.ToTile(y - slack); ty++)
            for (int tx = TileMap.ToTile(x - half + slack); tx <= TileMap.ToTile(x + half - slack); tx++)
                if (map.Get(tx, ty) == TileKind.Solid) return true;
            return false;
        }

        /// <summary>Shoves the body sideways, but never into stone. Returns how far it really went.</summary>
        public static float Push(Body2D b, TileMap map, float dx)
        {
            float from = b.Feet.X;
            for (float left = MathF.Abs(dx); left > 0f; left -= 1f)
            {
                float step = MathF.Sign(dx) * MathF.Min(left, 1f);
                // exact here: a body left even a hair inside a wall would stand on the wall's tiles in mid-air (StepY)
                if (InStone(b, map, new Vector2(step, 0f), Skin * 0.5f)) break;
                b.Feet.X += step;
            }
            return b.Feet.X - from;
        }

        /// <summary>A body that ended up inside stone anyway is put at the nearest free place beside or above it.</summary>
        public static void Unstick(Body2D b, TileMap map)
        {
            if (!InStone(b, map)) return;
            for (float d = 1f; d <= 160f; d++)
                foreach (var way in new[] { new Vector2(d, 0f), new Vector2(-d, 0f), new Vector2(0f, -d) })
                {
                    float y = b.Feet.Y + way.Y;
                    if (y - b.Height < 0f || InStone(b, map, way)) continue; // above the map there is only open sky
                    b.Feet += way;
                    return;
                }
        }

        private static void StepX(Body2D b, TileMap map, float dx)
        {
            float newX = b.Feet.X + dx;
            int ty0 = TileMap.ToTile(b.Feet.Y - b.Height + Skin);
            int ty1 = TileMap.ToTile(b.Feet.Y - Skin);
            float half = b.Width * 0.5f;

            if (dx > 0f)
            {
                int tx = TileMap.ToTile(newX + half);
                for (int ty = ty0; ty <= ty1; ty++)
                {
                    if (map.Get(tx, ty) == TileKind.Solid)
                    {
                        newX = tx * TileMap.TileSize - half;
                        b.Velocity.X = 0f;
                        b.WallContact = 1;
                        break;
                    }
                }
            }
            else
            {
                int tx = TileMap.ToTile(newX - half);
                for (int ty = ty0; ty <= ty1; ty++)
                {
                    if (map.Get(tx, ty) == TileKind.Solid)
                    {
                        newX = (tx + 1) * TileMap.TileSize + half;
                        b.Velocity.X = 0f;
                        b.WallContact = -1;
                        break;
                    }
                }
            }
            b.Feet.X = newX;
        }

        private static void StepY(Body2D b, TileMap map, float dy)
        {
            float newY = b.Feet.Y + dy;
            float half = b.Width * 0.5f;
            int tx0 = TileMap.ToTile(b.Feet.X - half + Skin);
            int tx1 = TileMap.ToTile(b.Feet.X + half - Skin);

            if (dy > 0f)
            {
                int ty = TileMap.ToTile(newY);
                float tileTop = ty * TileMap.TileSize;
                for (int tx = tx0; tx <= tx1; tx++)
                {
                    var kind = map.Get(tx, ty);
                    bool landOnOneWay = kind == TileKind.OneWay && !b.Flying && b.DropThroughTimer <= 0f
                                        && b.Feet.Y <= tileTop + Skin * 4f;
                    if (kind == TileKind.Solid || landOnOneWay)
                    {
                        newY = tileTop;
                        b.Velocity.Y = 0f;
                        b.Grounded = true;
                        b.OnOneWay = kind == TileKind.OneWay;
                        break;
                    }
                }
            }
            else
            {
                int ty = TileMap.ToTile(newY - b.Height);
                for (int tx = tx0; tx <= tx1; tx++)
                {
                    if (map.Get(tx, ty) == TileKind.Solid)
                    {
                        newY = (ty + 1) * TileMap.TileSize + b.Height;
                        b.Velocity.Y = 0f;
                        break;
                    }
                }
            }
            b.Feet.Y = newY;
        }
    }
}
