using System;
using System.Collections.Generic;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Enemies
{
    /// <summary>
    /// Platform pathfinding for walking enemies. The map is cut into "segments": runs of tiles you can
    /// stand on (a stone top or a one-way ledge with room above). Segments are linked by the moves a
    /// walker can make: walk off an edge, drop through a ledge, or jump up to a higher one. An enemy asks
    /// for the next move toward the hero's segment and steers to it.
    /// </summary>
    public sealed class NavGraph
    {
        public sealed class Segment
        {
            public int Id;
            public int Floor;        // row of the tiles you stand ON; feet are at Floor * 16
            public int X0, X1;       // first and last standable column
            public bool OneWay;      // all ledge: you can jump up through it and drop down through it
            public readonly List<Link> Links = new();
            public float FeetY => Floor * TileMap.TileSize;
            public float Left => X0 * TileMap.TileSize;
            public float Right => (X1 + 1) * TileMap.TileSize;
        }

        public enum Move { WalkOff, DropThrough, Jump }

        public sealed class Link
        {
            public Move Kind;
            public Segment To;
            /// <summary>Where to stand (pixel x range) before making the move.</summary>
            public float FromMin, FromMax;
            /// <summary>Where to aim for while in the air (pixel x).</summary>
            public float LandX;
            public float Cost;
        }

        public readonly List<Segment> Segments = new();
        private readonly TileMap map;
        private readonly Segment[,] byTile; // [x, floor] -> segment standing there

        private readonly float jumpV, gravity, leapSpeed;
        private readonly int headroom; // free tiles a walker needs above its feet
        private readonly float bodyW, bodyH;

        /// <param name="jumpVelocity">Walker's jump speed (0: can't jump), with its gravity and sideways leap speed.</param>
        public NavGraph(TileMap map, float jumpVelocity, float gravity, float leapSpeed, float bodyHeight = 32f, float bodyWidth = 20f)
        {
            this.map = map;
            bodyW = bodyWidth; bodyH = bodyHeight;
            headroom = Math.Max(2, (int)MathF.Ceiling(bodyHeight / TileMap.TileSize));
            jumpV = jumpVelocity; this.gravity = gravity; this.leapSpeed = leapSpeed;
            int maxJumpTiles = jumpVelocity <= 0f ? 0 : Math.Max(0, (int)((jumpVelocity * jumpVelocity / (2f * gravity) - 8f) / TileMap.TileSize));
            byTile = new Segment[map.Width, map.Height + 1];
            BuildSegments();
            foreach (var s in Segments) BuildLinks(s, maxJumpTiles);
        }

        private bool Supports(int x, int y) => map.Get(x, y) is TileKind.Solid or TileKind.OneWay;
        private bool Free(int x, int y) => map.Get(x, y) != TileKind.Solid;
        private bool Standable(int x, int floor)
        {
            if (!Supports(x, floor)) return false;
            for (int r = 1; r <= headroom; r++) if (!Free(x, floor - r)) return false;
            return true;
        }

        private void BuildSegments()
        {
            for (int f = 1; f < map.Height; f++)
            {
                int x = 0;
                while (x < map.Width)
                {
                    if (!Standable(x, f)) { x++; continue; }
                    var s = new Segment { Id = Segments.Count, Floor = f, X0 = x, OneWay = true };
                    while (x < map.Width && Standable(x, f))
                    {
                        if (map.Get(x, f) == TileKind.Solid) s.OneWay = false;
                        byTile[x, f] = s;
                        x++;
                    }
                    s.X1 = x - 1;
                    Segments.Add(s);
                }
            }
        }

        /// <summary>First segment you land on falling straight down column x from just above row 'fromRow'.</summary>
        private Segment LandingBelow(int x, int fromRow)
        {
            if (x < 0 || x >= map.Width) return null;
            for (int f = Math.Max(1, fromRow); f < map.Height; f++)
            {
                if (map.Get(x, f - 1) == TileKind.Solid) return null; // fell into a wall
                if (byTile[x, f] != null) return byTile[x, f];
            }
            return null;
        }

        /// <summary>The segment a body falling straight down at x lands on: the first floor under any part of it.</summary>
        private Segment BodyLanding(float x, int floor)
        {
            int c0 = (int)MathF.Floor((x - bodyW / 2 + 1) / TileMap.TileSize), c1 = (int)MathF.Floor((x + bodyW / 2 - 1) / TileMap.TileSize);
            int mid = (int)(x / TileMap.TileSize);
            for (int f = floor; f < map.Height; f++)
            {
                Segment found = null; bool stops = false;
                for (int c = Math.Max(0, c0); c <= Math.Min(map.Width - 1, c1); c++)
                {
                    if (!Supports(c, f)) continue;
                    stops = true;
                    if (byTile[c, f] != null && (found == null || c == mid)) found = byTile[c, f];
                }
                if (stops) return found;
            }
            return null;
        }

        private void BuildLinks(Segment s, int maxUp)
        {
            const int T = TileMap.TileSize;
            // Walk off either end and fall
            foreach (int dir in new[] { -1, 1 })
            {
                int col = dir < 0 ? s.X0 - 1 : s.X1 + 1;
                if (col < 0 || col >= map.Width || !Free(col, s.Floor - 1) || Supports(col, s.Floor)) continue;
                float edge = dir < 0 ? s.Left : s.Right;
                // The whole body has to clear the edge before it falls, and there must be room for it beside the ledge
                float land = edge + dir * (bodyW * 0.5f + 3f);
                if (HitsStone(land, s.FeetY)) continue;
                var to = BodyLanding(land, s.Floor);
                if (to == null || to == s) continue;
                Add(s, new Link
                {
                    Kind = Move.WalkOff, To = to,
                    FromMin = edge - dir * 10f, FromMax = edge - dir * 10f,
                    LandX = land,
                    Cost = (to.Floor - s.Floor) * 0.5f + 1f,
                });
            }

            // Drop through a ledge
            if (s.OneWay)
            {
                var seen = new HashSet<Segment>();
                for (int x = s.X0; x <= s.X1; x++)
                {
                    var to = LandingBelow(x, s.Floor + 1);
                    if (to == null || !seen.Add(to)) continue;
                    // stand over the part of the ledge that is above the target
                    float min = Math.Max(s.Left, to.Left) + 6f, max = Math.Min(s.Right, to.Right) - 6f;
                    if (max - min < 12f) { float mid = (min + max) / 2f; min = mid - 6f; max = mid + 6f; }
                    Add(s, new Link { Kind = Move.DropThrough, To = to, FromMin = min, FromMax = max, LandX = (min + max) / 2f, Cost = (to.Floor - s.Floor) * 0.5f + 1.5f });
                }
            }

            // Jump up to a higher segment
            foreach (var to in Segments)
            {
                int up = s.Floor - to.Floor;
                if (up <= 0 || up > maxUp) continue;
                float cost = up * 1.2f + 2f;
                float reach = Reach(up);
                if (to.OneWay)
                {
                    // ledges can be jumped through from below: take off under it, or leap to it from the side
                    float min = Math.Max(s.Left, to.Left - reach) + 6f, max = Math.Min(s.Right, to.Right + reach) - 6f;
                    if (min > max) continue;
                    // try take-off spots and landing spots, shortest leaps first, until one flies clean
                    var tries = new List<(float take, float land)>();
                    for (float land = to.Left + 10f; land <= to.Right - 10f; land += 8f)
                    for (float take = min; take <= max; take += 8f)
                        tries.Add((take, land));
                    tries.Sort((a, b) => MathF.Abs(a.take - a.land).CompareTo(MathF.Abs(b.take - b.land)));
                    foreach (var (take, land) in tries)
                    {
                        if (!ClearPath(s, to, take, land)) continue;
                        Add(s, new Link { Kind = Move.Jump, To = to, FromMin = Math.Max(take - 6f, min), FromMax = Math.Min(take + 6f, max), LandX = land, Cost = cost });
                        break;
                    }
                }
                else
                {
                    // a solid top can't be jumped through: leap onto it from beside it, on either side. Try take-off and
                    // landing spots, shortest leaps first, until the body really fits through (a step one tile wide
                    // next to a wall only has room right at its edge)
                    foreach (int side in new[] { -1, 1 })
                    {
                        var tries = new List<(float take, float land)>();
                        for (float take = s.Left + 4f; take <= s.Right - 4f; take += 4f)
                        {
                            if (side < 0 ? take > to.Left - 4f : take < to.Right + 4f) continue; // must start beside it
                            if (HitsStone(take, s.FeetY)) continue;
                            for (float land = to.Left + 2f; land <= to.Right - 2f; land += 4f)
                                if (MathF.Abs(land - take) < reach && !HitsStone(land, to.FeetY)) tries.Add((take, land));
                        }
                        tries.Sort((a, b) => MathF.Abs(a.take - a.land).CompareTo(MathF.Abs(b.take - b.land)));
                        foreach (var (take, land) in tries)
                        {
                            if (!ClearPath(s, to, take, land)) continue;
                            Add(s, new Link { Kind = Move.Jump, To = to, FromMin = side < 0 ? take - 6f : take, FromMax = side < 0 ? take : take + 6f, LandX = land, Cost = cost });
                            break;
                        }
                    }
                }
            }
        }

        /// <summary>How far sideways (px) a jump can carry while landing 'up' tiles higher.</summary>
        private float Reach(int up)
        {
            float apex = jumpV * jumpV / (2f * gravity);
            float drop = MathF.Max(0f, apex - up * TileMap.TileSize);
            float air = jumpV / gravity + MathF.Sqrt(2f * drop / gravity);
            return leapSpeed * air * 0.85f; // keep a margin
        }

        /// <summary>No solid tile where the body passes between take-off and landing (head room included).</summary>
        private bool ClearPath(Segment s, Segment to, float fromX, float landX)
        {
            int c0 = (int)((Math.Min(fromX, landX) - 10f) / TileMap.TileSize), c1 = (int)((Math.Max(fromX, landX) + 10f) / TileMap.TileSize);
            // Fly the jump the way the enemy will (jump speed, gravity, leap speed) and check the body never
            // hits stone on the way and comes down on the target.
            float x = fromX, y = s.FeetY, vy = -jumpV;
            const float step = 1f / 60f;
            for (int i = 0; i < 240; i++)
            {
                float dx = landX - x;
                float nx = x + MathF.Sign(dx) * MathF.Min(leapSpeed, MathF.Abs(dx) * 6f) * step;
                if (!HitsStone(nx, y)) x = nx; // sliding up a wall is fine, like the real physics
                vy = MathF.Min(vy + gravity * step, 420f);
                float ny = y + vy * step;
                if (HitsStone(x, ny))
                {
                    if (vy < 0f) return false; // head hits a ceiling
                    return MathF.Abs(y - to.FeetY) < 8f && MathF.Abs(x - landX) < 14f; // landed on stone
                }
                y = ny;
                if (vy > 0f && y >= to.FeetY - 1f) return MathF.Abs(x - landX) < 14f && y <= to.FeetY + 8f;
            }
            return false;
        }

        private bool HitsStone(float x, float feetY)
        {
            int c0 = (int)MathF.Floor((x - bodyW / 2 + 1) / TileMap.TileSize), c1 = (int)MathF.Floor((x + bodyW / 2 - 1) / TileMap.TileSize);
            int r0 = (int)MathF.Floor((feetY - bodyH + 1) / TileMap.TileSize), r1 = (int)MathF.Floor((feetY - 1) / TileMap.TileSize);
            for (int c = c0; c <= c1; c++)
            for (int r = r0; r <= r1; r++)
                if (map.Get(c, r) == TileKind.Solid) return true;
            return false;
        }

        /// <summary>No solid tile in the way going straight up at x from s to 'to'.</summary>
        private bool ClearAbove(Segment s, Segment to, float x)
        {
            int col = (int)(x / TileMap.TileSize);
            for (int r = to.Floor - headroom; r < s.Floor; r++)
                if (map.Get(col, r) == TileKind.Solid) return false;
            return true;
        }

        private static void Add(Segment s, Link l)
        {
            if (l.FromMin > l.FromMax) (l.FromMin, l.FromMax) = (l.FromMax, l.FromMin);
            s.Links.Add(l);
        }

        /// <summary>The segment someone with these feet stands on, or would land on if falling now.</summary>
        /// <param name="halfWidth">Half the body: standing with its middle past an edge it is still on that platform.</param>
        public Segment SegmentAt(Vector2 feet, bool grounded, float halfWidth = 0f)
        {
            int x = Math.Clamp((int)(feet.X / TileMap.TileSize), 0, map.Width - 1);
            if (grounded)
            {
                int f = (int)MathF.Round(feet.Y / TileMap.TileSize);
                if (f >= 0 && f <= map.Height && byTile[x, Math.Min(f, map.Height)] is { } s) return s;
                if (f >= 0 && f <= map.Height && halfWidth > 0f)
                    foreach (float side in new[] { -halfWidth + 0.1f, halfWidth - 0.1f })
                        if (byTile[Math.Clamp((int)((feet.X + side) / TileMap.TileSize), 0, map.Width - 1), f] is { } held) return held;
            }
            return LandingBelow(x, (int)((feet.Y + 2f) / TileMap.TileSize));
        }

        /// <summary>The first move on the cheapest path from one segment to another (null: same segment or no way).</summary>
        /// <param name="x">Where the walker stands: of two equal ways it takes the nearer one.</param>
        public Link NextMove(Segment from, Segment to, float? x = null)
        {
            if (from == null || to == null || from == to) return null;
            var dist = new Dictionary<Segment, float> { [from] = 0f };
            var first = new Dictionary<Segment, Link>();
            var open = new PriorityQueue<Segment, float>();
            open.Enqueue(from, 0f);
            while (open.TryDequeue(out var s, out float d))
            {
                if (s == to) return first[s];
                if (d > dist[s]) continue;
                foreach (var l in s.Links)
                {
                    float nd = d + l.Cost;
                    if (s == from && x is { } at) nd += MathF.Max(0f, MathF.Max(l.FromMin - at, at - l.FromMax)) * 0.005f;
                    if (dist.TryGetValue(l.To, out float old) && old <= nd) continue;
                    dist[l.To] = nd;
                    first[l.To] = s == from ? l : first[s];
                    open.Enqueue(l.To, nd);
                }
            }
            return null;
        }
    }
}
