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
