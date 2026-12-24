using System;
using SoulRelease.Physics2D;

namespace SoulRelease.Enemies
{
    /// <summary>The Ghoul's leap forward while it runs the hero down (enemies.json "hop").</summary>
    public sealed class HopData
    {
        /// <summary>Only when he is this far away [nearest, farthest].</summary>
        public float[] Range { get; set; } = { 110f, 260f };
        /// <summary>It thinks about it once in this many seconds, and does it this often (0-1).</summary>
        public float Every { get; set; } = 0.7f;
        public float Chance { get; set; } = 0.35f;
        /// <summary>Fastest speed forward, speed upward, and the seconds until the next one.</summary>
        public float Speed { get; set; } = 215f;
        public float Jump { get; set; } = 300f;
        public float Cooldown { get; set; } = 2.5f;
    }

    public sealed partial class EnemyActor
    {
        private const float HopShort = 34f; // lands this far in front of him: he sees it coming
        private bool hopping;
        private float hopSpeed, hopThink, hopRest;
        /// <summary>In the air in a leap forward right now.</summary>
        public bool Hopping => hopping && !Body.Grounded;

        /// <summary>Already running at him over level ground: sometimes a leap that covers it faster.</summary>
        private bool BeginHop(TileMap map, float dx, float dt)
        {
            if (Data.Hop is not { } h) return false;
            hopRest -= dt;
            float gap = MathF.Abs(dx);
            int dir = dx < 0f ? -1 : 1;
            if (hopRest > 0f || jumpCooldown > 0f || gap < h.Range[0] || gap > h.Range[1] || Body.Velocity.X * dir < Data.MoveSpeed * 0.8f || Near(dir)) return false;
            if ((hopThink -= dt) > 0f) return false;
            hopThink = h.Every;
            if (Random.Shared.NextDouble() >= h.Chance) return false;

            float time = 2f * h.Jump / Data.Gravity, far = MathF.Min(h.Speed * time, gap - HopShort);
            if (far < Data.MoveSpeed * time * 1.2f || !FlatWay(map, dir, far, h.Jump * h.Jump / (2f * Data.Gravity))) return false;
            hopSpeed = far / time;
            hopping = true;
            hopRest = h.Cooldown;
            jumpCooldown = 0.5f;
            Facing = dir;
            Body.Velocity.X = dir * hopSpeed;
            Body.Velocity.Y = -h.Jump;
            if (sprites.Has("jump")) Animator.Play(sprites.Get("jump"), restart: true);
            return true;
        }

        /// <summary>Floor of the same height all the way (and a little farther), and nothing over it to bump into.</summary>
        private bool FlatWay(TileMap map, int dir, float far, float high)
        {
            float half = Body.Width * 0.5f, from = Body.Feet.X - dir * half, to = Body.Feet.X + dir * (far + half + 12f);
            int under = TileMap.ToTile(Body.Feet.Y + 1f);
            for (int x = TileMap.ToTile(MathF.Min(from, to)); x <= TileMap.ToTile(MathF.Max(from, to)); x++)
            {
                if (map.Get(x, under) is not (TileKind.Solid or TileKind.OneWay)) return false;
                for (int y = TileMap.ToTile(Body.Feet.Y - Body.Height - high); y < under; y++)
                {
                    var kind = map.Get(x, y); // wood is no ceiling, only something it could land on by mistake
                    if (kind is TileKind.Solid or TileKind.Acid || kind == TileKind.OneWay && y * TileMap.TileSize > Body.Feet.Y - high - 8f) return false;
                }
            }
            return true;
        }
    }
}
