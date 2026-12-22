using System;
using SoulRelease.Physics2D;
using SoulRelease.Player;
using Stride.Core.Mathematics;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// What part of a big map is on screen. It follows the hero softly:
    /// - sideways it looks a little ahead, to the side he runs or faces;
    /// - up and down it waits until he lands on another height, or gets near the edge of the screen, so jumping on the
    ///   spot doesn't rock the picture; when he falls fast it looks further down;
    /// - it never shows what is outside the map. On a map as big as the screen it stands still.
    /// </summary>
    public sealed class GameCamera
    {
        /// <summary>How far it looks ahead, in pixels, and the seconds it takes to swing to the other side.</summary>
        public float LookAhead = 46f;
        public float LookTime = 0.55f;
        /// <summary>About how long it takes to catch up, sideways and up or down.</summary>
        public float FollowX = 0.16f, FollowY = 0.26f;
        /// <summary>Where the hero's feet rest on the screen (0 = top, 1 = bottom), and how far from there he may jump before it follows.</summary>
        public float FeetAt = 0.66f;
        public float JumpRoom = 92f;

        private const int W = PixelRenderer.Width, H = PixelRenderer.Height;
        private Vector2 at, speed;       // middle of the view
        private float ahead, aheadSpeed, floor, fall;
        private Vector2 min, max;

        /// <summary>While set, the view keeps between these two left edges (world pixels): a boss fight stays in its room.</summary>
        public Vector2? Room { get; set; }

        /// <summary>Top left corner of the view, in world pixels.</summary>
        public Vector2 View => new(at.X - W / 2f, at.Y - H / 2f);

        /// <summary>A new run: starts right on the hero.</summary>
        public void Start(TileMap map, PlayerController hero)
        {
            // half a tile over (the old one-screen maps are 368 high) is not worth moving for
            float w = map.PixelWidth - W < TileMap.TileSize ? W : map.PixelWidth, h = map.PixelHeight - H < TileMap.TileSize ? H : map.PixelHeight;
            min = new Vector2(W / 2f, H / 2f);
            max = new Vector2(w - W / 2f, h - H / 2f);
            floor = hero.Body.Feet.Y;
            ahead = hero.Facing * LookAhead; aheadSpeed = 0f; fall = 0f;
            speed = Vector2.Zero;
            Room = null;
            at = Goal(hero);
        }

        private Vector2 Goal(PlayerController hero)
        {
            var feet = hero.Body.Feet;
            return new Vector2(Math.Clamp(feet.X + ahead, min.X, max.X), Math.Clamp(floor + fall + (0.5f - FeetAt) * H, min.Y, max.Y));
        }

        public void Update(PlayerController hero, float dt)
        {
            if (dt <= 0f) return;
            var body = hero.Body;
            // look ahead only while he really goes that way: turning on the spot in a fight must not swing the picture
            bool runs = MathF.Abs(body.Velocity.X) > 60f && MathF.Sign(body.Velocity.X) == hero.Facing;
            if (runs) Spring(ref ahead, ref aheadSpeed, hero.Facing * LookAhead, LookTime, dt);
            else aheadSpeed = 0f;

            if (body.Grounded || body.WallContact != 0 && body.Velocity.Y > 0f) floor = body.Feet.Y;
            else floor = Math.Clamp(floor, body.Feet.Y, body.Feet.Y + JumpRoom); // falling below it, or far above it: follow
            fall = MathUtil.Lerp(fall, body.Velocity.Y > 260f ? 48f : 0f, 1f - MathF.Exp(-4f * dt));

            var goal = Goal(hero);
            if (Room is { } room) goal.X = Math.Clamp(goal.X, room.X + W / 2f, room.Y + W / 2f);
            Spring(ref at.X, ref speed.X, goal.X, Room != null ? 0.6f : FollowX, dt);
            Spring(ref at.Y, ref speed.Y, goal.Y, FollowY, dt);
            at = Vector2.Clamp(at, min, max);
        }

        /// <summary>Critically damped: starts and stops gently, never overshoots.</summary>
        private static void Spring(ref float value, ref float speed, float goal, float time, float dt)
        {
            float k = 2f / time;
            for (int i = 0; i < 2; i++)
            {
                speed += (k * k * (goal - value) - 2f * k * speed) * (dt / 2f);
                value += speed * (dt / 2f);
            }
        }
    }
}
