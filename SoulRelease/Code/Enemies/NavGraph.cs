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
    /// for the next move toward the hero's segment and steers to it. A ledge can be reached from many spots (straight
    /// up through it, or leaping in from either side): each one is its own link, costs are in seconds, and every
    /// enemy adds its own taste ("extra" in NextMove), so a group doesn't climb in single file.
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
            public int Id;
            public Move Kind;
            public Segment To;
            /// <summary>Where to stand (pixel x range) before making the move.</summary>
            public float FromMin, FromMax;
            /// <summary>Where to aim for while in the air (pixel x).</summary>
            public float LandX;
            /// <summary>Sideways speed in the air (0 = the walker's usual leap).</summary>
            public float Speed;
            /// <summary>Part of its full jump speed the walker takes off with (lower under a low ceiling).</summary>
            public float Lift = 1f;
            /// <summary>Seconds the move takes, without the walk to it.</summary>
            public float Cost;
        }

        public readonly List<Segment> Segments = new();
        private int linkCount;
        private readonly TileMap map;
        private readonly Segment[,] byTile; // [x, floor] -> segment standing there

        private readonly float jumpV, gravity, leapSpeed;
        private readonly int headroom; // free tiles a walker needs above its feet
        private readonly float bodyW, bodyH;
        private readonly bool hero;
        private readonly int steps; // so many tiles of stone it walks up like a stair

        /// <param name="hero">For where the hero can go: over a dry gap no farther than he really jumps.</param>
        /// <param name="jumpVelocity">Walker's jump speed (0: can't jump), with its gravity and sideways leap speed.</param>
        public NavGraph(TileMap map, float jumpVelocity, float gravity, float leapSpeed, float bodyHeight = 32f, float bodyWidth = 20f, bool hero = false, float stepUp = 0f)
        {
            steps = (int)(stepUp / TileMap.TileSize);
            this.map = map; this.hero = hero;
            bodyW = bodyWidth; bodyH = bodyHeight;
            headroom = Math.Max(2, (int)MathF.Ceiling(bodyHeight / TileMap.TileSize));
            jumpV = jumpVelocity; this.gravity = gravity; this.leapSpeed = leapSpeed;
            int maxJumpTiles = jumpVelocity <= 0f ? 0 : Math.Max(0, (int)((jumpVelocity * jumpVelocity / (2f * gravity) - 8f) / TileMap.TileSize));
            byTile = new Segment[map.Width, map.Height + 1];
            BuildSegments();
            foreach (var s in Segments) BuildLinks(s, maxJumpTiles);
            if (maxJumpTiles > 0) foreach (var s in Segments) AddLeaps(s, maxJumpTiles);
        }

        private bool Supports(int x, int y) => map.Get(x, y) is TileKind.Solid or TileKind.OneWay;
        private bool Free(int x, int y) => map.Get(x, y) != TileKind.Solid;
        private bool Standable(int x, int floor)
        {
            if (!Supports(x, floor) || map.Get(x, floor - 1) == TileKind.Acid) return false; // nobody walks on the bottom of a pool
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
                if (map.Get(x, f - 1) is TileKind.Solid or TileKind.Acid) return null; // fell into a wall, or into acid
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
                    if (map.Get(c, f) == TileKind.Acid) return null;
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
                for (int up = 1; up <= steps && col >= 0 && col < map.Width; up++)
                {
                    if (map.Get(col, s.Floor - up) != TileKind.Solid) break;
                    if (byTile[col, s.Floor - up] is not { } next) continue;
                    // up a step: just walk on
                    float wall = dir < 0 ? s.Left : s.Right;
                    Add(s, new Link { Kind = Move.WalkOff, To = next, FromMin = wall - dir * (bodyW * 0.5f + 2f), FromMax = wall - dir * (bodyW * 0.5f + 2f), LandX = wall + dir * 6f, Cost = 0.05f });
                    break;
                }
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
                    Cost = FallTime(to.Floor - s.Floor),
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
                    // cut in pieces, so it drops near where it is (or near the hero), not always at the middle
                    int parts = Math.Max(1, (int)((max - min) / 24f));
                    float w = (max - min) / parts;
                    for (int i = 0; i < parts; i++)
                        Add(s, new Link { Kind = Move.DropThrough, To = to, FromMin = min + i * w, FromMax = min + (i + 1) * w, LandX = min + (i + 0.5f) * w, Cost = FallTime(to.Floor - s.Floor) + 0.15f });
                }
            }

            // Jump up to a higher segment
            foreach (var to in Segments)
            {
                int up = s.Floor - to.Floor;
                if (up <= 0 || up > maxUp) continue;
                float cost = AirTime(up) + 0.1f;
                float reach = Reach(up);
                if (to.OneWay)
                {
                    // ledges can be jumped through from below: take off under it, or leap to it from the side
                    float min = Math.Max(s.Left, to.Left - reach) + 6f, max = Math.Min(s.Right, to.Right + reach) - 6f;
                    if (min > max) continue;
                    if (AddClimbs(s, to, min, max, reach, cost) || AddClimbs(s, to, min, max, reach, cost, bump: true)) continue;
                    // A tight spot: no usual climb fits.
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
                        var used = new List<float>(); // up to three take-off spots, well apart
                        foreach (bool bump in new[] { false, true }) // under a low ceiling: only if nothing flies clean
                        foreach (var (take, land) in used.Count > 0 ? new() : tries)
                        {
                            if (used.Exists(u => MathF.Abs(u - take) < 18f) || !ClearPath(s, to, take, land, bump)) continue;
                            used.Add(take);
                            // It takes off a few pixels early or late: if its head would touch stone then, jump flatter
                            float lift = 1f, early = take + side * 7f;
                            if (!ClearPath(s, to, early, land, bump))
                                foreach (float l in new[] { 0.94f, 0.88f, 0.82f })
                                    if (ClearPath(s, to, take, land, bump, 0f, l) && ClearPath(s, to, early, land, bump, 0f, l)) { lift = l; break; }
                            // some room to take off a little early, unless it would still bang its head there
                            float room = ClearPath(s, to, take + side * 6f, land, bump, 0f, lift) ? 6f : 1f;
                            Add(s, new Link { Kind = Move.Jump, To = to, FromMin = side < 0 ? take - room : take, FromMax = side < 0 ? take : take + room, LandX = land, Lift = lift, Cost = cost });
                            if (used.Count == 3) break;
                        }
                    }
                }
            }
        }

        /// <summary>How much faster than usual a walker leaps across acid or a wide gap.</summary>
        private const float LongLeap = 1.4f;
        /// <summary>The widest gap a walker leaps over, in pixels: about as far as the hero jumps. (Acid has no other way round.)</summary>
        private const float WidestGap = 128f;

        /// <summary>
        /// Leaps over a gap, to a floor up to maxUp tiles higher or 10 lower (over acid 4): from edge to edge, with a run-up
        /// when it is wide, and only where the flight comes down well inside the other floor.
        /// </summary>
        private void AddLeaps(Segment s, int maxUp)
        {
            foreach (var to in Segments)
            {
                int up = s.Floor - to.Floor;
                if (to == s || up > maxUp || up < -10) continue;
                int dir = to.X0 > s.X1 ? 1 : to.X1 < s.X0 ? -1 : 0;
                if (dir == 0) continue;
                float edge = dir > 0 ? s.Right : s.Left, near = dir > 0 ? to.Left : to.Right;
                bool acid = map.AcidBelow((int)((edge + near) / 2f / TileMap.TileSize), Math.Min(s.Floor, to.Floor));
                if (acid && up < -4) continue;
                if (!acid && !hero && MathF.Abs(near - edge) > WidestGap) continue;
                float take = edge - dir * 4f, land = near + dir * MathF.Min(22f, (to.Right - to.Left) / 2f);
                if (HitsStone(take, s.FeetY)) continue;
                bool found = false;
                foreach (float speed in acid ? new[] { leapSpeed * LongLeap } : hero ? new[] { leapSpeed } : new[] { leapSpeed, leapSpeed * LongLeap })
                foreach (float lift in new[] { 1f, 0.9f, 0.8f, 0.7f }) // a full jump, or a flatter one under a low ceiling
                {
                    if (found) break;
                    float v = jumpV * lift, rest = v * v / (2f * gravity) - up * TileMap.TileSize;
                    if (rest < 6f) break; // it has to clear the edge, not just touch it
                    float airTime = v / gravity + MathF.Sqrt(2f * rest / gravity);
                    if (MathF.Abs(near - edge) > speed * airTime) break;
                    // also from a step further back: it doesn't always stop on the exact pixel
                    if (!ClearPath(s, to, take, land, false, speed, lift) || !ClearPath(s, to, take - dir * 7f, land, false, speed, lift)) continue;
                    Add(s, new Link { Kind = Move.Jump, To = to, FromMin = take - (dir > 0 ? 5f : 0f), FromMax = take + (dir > 0 ? 0f : 5f), LandX = land, Speed = speed, Lift = lift, Cost = airTime + (acid ? 0.4f : 0.1f) });
                    found = true;
                }
            }
        }

        /// <summary>
        /// Every sensible way up onto a one-way ledge: landing spots all along it, each reached straight from below
        /// and with leaps from the left and from the right. Returns false if none of them flies clean.
        /// </summary>
        private bool AddClimbs(Segment s, Segment to, float min, float max, float reach, float cost, bool bump = false)
        {
            bool any = false;
            float first = to.Left + 10f, last = to.Right - 10f;
            int spots = Math.Max(1, (int)((last - first) / 24f) + 1);
            for (int i = 0; i < spots; i++)
            {
                float land = spots == 1 ? (first + last) / 2f : first + (last - first) * i / (spots - 1);
                foreach (float off in new[] { 0f, -32f, 32f, -64f, 64f, -96f, 96f, -120f, 120f })
                {
                    float take = land + off;
                    if (take < min || take > max || MathF.Abs(off) >= reach) continue;
                    if (HitsStone(take, s.FeetY) || !ClearPath(s, to, take, land, bump)) continue;
                    Add(s, new Link { Kind = Move.Jump, To = to, FromMin = Math.Max(take - 6f, min), FromMax = Math.Min(take + 6f, max), LandX = land, Cost = cost });
                    any = true;
                }
            }
            return any;
        }

        private float FallTime(int down) => MathF.Sqrt(2f * MathF.Max(0, down) * TileMap.TileSize / gravity) + 0.1f;

        /// <summary>Seconds from take-off to landing 'up' tiles higher.</summary>
        private float AirTime(int up)
        {
            float apex = jumpV * jumpV / (2f * gravity);
            float drop = MathF.Max(0f, apex - up * TileMap.TileSize);
            return jumpV / gravity + MathF.Sqrt(2f * drop / gravity);
        }

        /// <summary>How far sideways (px) a jump can carry while landing 'up' tiles higher.</summary>
        private float Reach(int up) => leapSpeed * AirTime(up) * 0.85f; // keep a margin

        /// <summary>No solid tile where the body passes between take-off and landing (head room included).</summary>
        /// <param name="bump">It may bang its head on a ceiling: that only ends the rise (low tunnels), as in the real physics.</param>
        private bool ClearPath(Segment s, Segment to, float fromX, float landX, bool bump = false, float speed = 0f, float lift = 1f)
        {
            if (speed <= 0f) speed = leapSpeed;
            int c0 = (int)((Math.Min(fromX, landX) - 10f) / TileMap.TileSize), c1 = (int)((Math.Max(fromX, landX) + 10f) / TileMap.TileSize);
            // Fly the jump the way the enemy will (jump speed, gravity, leap speed) and check the body never
            // hits stone on the way and comes down on the target.
            float x = fromX, y = s.FeetY, vy = -jumpV * lift;
            const float step = 1f / 60f;
            for (int i = 0; i < 240; i++)
            {
                float dx = landX - x;
                float nx = x + MathF.Sign(dx) * MathF.Min(speed, MathF.Abs(dx) * 6f) * step;
                if (!HitsStone(nx, y)) x = nx; // sliding up a wall is fine, like the real physics
                vy = MathF.Min(vy + gravity * step, 420f);
                float ny = y + vy * step;
                if (map.HasAcid && map.InAcid(new Aabb(x - bodyW / 2f, ny - bodyH, bodyW, bodyH), 0f)) return false;
                if (HitsStone(x, ny))
                {
                    if (vy < 0f && bump) { vy = 0f; continue; }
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

        private void Add(Segment s, Link l)
        {
            l.Id = linkCount++;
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
                    foreach (float side in new[] { -halfWidth - 0.5f, halfWidth + 0.5f })
                        if (byTile[Math.Clamp((int)((feet.X + side) / TileMap.TileSize), 0, map.Width - 1), f] is { } held) return held;
            }
            return LandingBelow(x, (int)((feet.Y + 2f) / TileMap.TileSize));
        }

        /// <summary>The first move on the quickest path from one segment to another (null: same segment or no way).</summary>
        /// <param name="x">Where the walker stands.</param>
        /// <param name="targetX">Where on the last segment it wants to end up.</param>
        /// <param name="walkSpeed">For the time spent walking between moves.</param>
        /// <param name="extra">Extra seconds this walker counts for a link (its taste, or someone else is using it); the
        /// bool is true for the first move of a path.</param>
        public Link NextMove(Segment from, Segment to, float? x = null, float? targetX = null, float walkSpeed = 80f, Func<Link, bool, float> extra = null)
        {
            if (from == null || to == null || from == to) return null;
            // The links are the nodes: having made a move we stand at its landing spot.
            var seen = new bool[linkCount];
            var open = new PriorityQueue<(Link At, Link First, bool Arrived), float>();
            void Leave(Segment s, float? at, float time, Link first)
            {
                foreach (var l in s.Links)
                {
                    if (seen[l.Id]) continue;
                    float walk = at is { } a ? MathF.Max(0f, MathF.Max(l.FromMin - a, a - l.FromMax)) / walkSpeed : 0f;
                    open.Enqueue((l, first ?? l, false), time + walk + l.Cost + (extra?.Invoke(l, first == null) ?? 0f));
                }
            }
            Leave(from, x, 0f, null);
            while (open.TryDequeue(out var n, out float time))
            {
                if (n.Arrived) return n.First;
                if (seen[n.At.Id]) continue;
                seen[n.At.Id] = true;
                if (n.At.To == to)
                    open.Enqueue((n.At, n.First, true), time + (targetX is { } tx ? MathF.Abs(tx - n.At.LandX) / walkSpeed : 0f));
                else if (n.At.To != from) Leave(n.At.To, n.At.LandX, time, n.First);
            }
            return null;
        }
    }
}
