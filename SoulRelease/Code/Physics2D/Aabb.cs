using Stride.Core.Mathematics;

namespace SoulRelease.Physics2D
{
    /// <summary>Axis-aligned box in world pixels. Y grows downward, like the screen.</summary>
    public struct Aabb
    {
        public float X, Y, W, H;

        public Aabb(float x, float y, float w, float h) { X = x; Y = y; W = w; H = h; }

        public float Left => X;
        public float Right => X + W;
        public float Top => Y;
        public float Bottom => Y + H;
        public Vector2 Center => new Vector2(X + W * 0.5f, Y + H * 0.5f);

        public bool Intersects(in Aabb o) => X < o.Right && Right > o.X && Y < o.Bottom && Bottom > o.Y;

        /// <summary>A box given relative to a feet point, mirrored when facing left.</summary>
        public static Aabb FromFeet(Vector2 feet, RectData local, int facing)
        {
            float x = facing >= 0 ? feet.X + local.X : feet.X - local.X - local.W;
            return new Aabb(x, feet.Y + local.Y, local.W, local.H);
        }
    }

    /// <summary>A rectangle as written in JSON: offset from the feet point (facing right) plus size.</summary>
    public sealed class RectData
    {
        public float X { get; set; }
        public float Y { get; set; }
        public float W { get; set; }
        public float H { get; set; }
    }
}
