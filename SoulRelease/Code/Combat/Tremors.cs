using System;
using System.Collections.Generic;
using SoulRelease.Data;
using SoulRelease.Game;
using SoulRelease.Physics2D;
using SoulRelease.Presentation;
using Stride.Core.Mathematics;

namespace SoulRelease.Combat
{
    /// <summary>
    /// What the Husks' blows do to the ground: waves of broken floor that run along it (jump over them), and stones
    /// shaken loose overhead (dust trickles down first where one will fall). Numbers in enemies.json "husk".
    /// </summary>
    public sealed class Tremors
    {
        private const float T = TileMap.TileSize;

        private sealed class Wave { public Vector2 At; public float Dir, Speed, Height, Left, Age, Carry; public object Owner; }
        private sealed class Stone { public float X, Y, Floor, Wait, Speed, Turn, Spin; public SpriteAnim Art; public object Owner; public int Row; }

        private sealed class Slab { public Vector2 At; public float Age, Height; public int Look; public bool Flip; }
        private sealed class Chip { public Vector2 At, Vel; public float Floor, Age, Life; public int Look; public bool Flip; }

        private const float SlabLife = 0.34f;

        private readonly List<Slab> slabs = new(); // pieces of floor a wave has thrust up, sinking back
        private readonly List<Chip> chips = new(); // splinters of a stone that has burst
        private readonly List<Wave> waves = new();
        private readonly List<Stone> stones = new();
        private readonly Particles dust = new() { Max = 700 };
        private readonly SpriteAnim[] rocks;
        private readonly SpriteAnim splinters, floorSlabs;

        /// <summary>The bosses' room, if the map has one: stones fall only in here. null = the whole map is the arena.</summary>
        public Aabb? Arena { get; set; }

        /// <summary>Is someone standing (or jumping) at this spot in the arena?</summary>
        public bool InArena(Vector2 feet) => Arena is not { } a || feet.X > a.Left && feet.X < a.Right && feet.Y > a.Top && feet.Y <= a.Bottom + 1f;

        public int Waves => waves.Count;
        public int Stones => stones.Count;
        /// <summary>For tests: where stones are about to fall or falling.</summary>
        public IEnumerable<Vector2> StoneSpots { get { foreach (var s in stones) yield return new Vector2(s.X, s.Floor); } }

        public float HighestStone { get { float y = float.MaxValue; foreach (var s in stones) y = MathF.Min(y, s.Y); return y; } }

        public Tremors(SpriteLibrary library)
        {
            // drawn by tools/make_rocks.py, already turned: 12 frames are one tumble
            SpriteAnim Art(string folder) => library.LoadSet(new SpriteSetData { Folder = "effects", Facing = 1, Pivot = new[] { 0f, 0f }, Animations = { [folder] = new AnimData { Folder = folder } } }).Get(folder);
            rocks = new[] { Art("rock_1"), Art("rock_2"), Art("rock_3") };
            splinters = Art("rock_chips"); floorSlabs = Art("floor_slabs");
        }

        public void Clear() { waves.Clear(); stones.Clear(); slabs.Clear(); chips.Clear(); dust.Clear(); }

        /// <summary>A wave that starts at this spot on the floor and runs that way until a wall, an edge or the end of its strength.</summary>
        public void Send(Vector2 from, int dir, float speed, float height, float reach, object owner) =>
            waves.Add(new Wave { At = from, Dir = dir, Speed = speed, Height = height, Left = reach, Owner = owner });

        /// <summary>A stone that falls onto whatever floor or platform is under that height there. False when there is no room for one, or that is not in the arena.</summary>
        public bool Drop(TileMap map, float x, float height, float wait, object owner)
        {
            int tx = TileMap.ToTile(x), row = TileMap.ToTile(height);
            if (map.Get(tx, row) == TileKind.Solid || x < map.Interior.Left + 8f || x > map.Interior.Right - 8f) return false;
            if (!InArena(new Vector2(x, height))) return false;
            int top = row, floor = row, roof = Arena is { } a ? TileMap.ToTile(a.Top) : 0; // never from above the arena's ceiling
            while (top > roof && map.Get(tx, top - 1) != TileKind.Solid) top--;
            // the first floor at or under that height; a platform farther up doesn't catch it, it has already come loose under that
            while (floor < map.Height && map.Get(tx, floor) == TileKind.Empty) floor++;
            for (int y = row - 1; y >= top; y--) if (map.Get(tx, y) == TileKind.OneWay) { top = y + 1; break; }
            if (floor >= map.Height || map.Get(tx, floor) == TileKind.Acid || (floor - top) * T < 48f) return false;
            stones.Add(new Stone
            {
                X = x, Y = top * T + 6f, Floor = floor * T, Row = floor, Wait = wait, Art = rocks[dust.Random.Next(rocks.Length)],
                Turn = dust.Range(0f, 12f), Spin = dust.Range(9f, 15f) * (dust.Random.Next(2) * 2 - 1), Owner = owner,
            });
            return true;
        }

        public void Update(TileMap map, IHittable hero, float dt)
        {
            for (int i = waves.Count - 1; i >= 0; i--)
            {
                var w = waves[i];
                float step = w.Speed * dt;
                w.Age += dt; w.Left -= step; w.At.X += w.Dir * step;
                int tx = TileMap.ToTile(w.At.X + w.Dir * 6f), row = TileMap.ToTile(w.At.Y + 2f);
                for (w.Carry += step; w.Carry >= 7f; w.Carry -= 7f)
                    slabs.Add(new Slab { At = new Vector2(w.At.X - w.Dir * (w.Carry - 7f), w.At.Y), Height = w.Height * dust.Range(0.85f, 1.35f), Look = dust.Random.Next(floorSlabs.Frames.Length), Flip = w.Dir < 0f });
                if (w.Left <= 0f || map.Get(tx, row - 1) == TileKind.Solid || map.Get(tx, row) is TileKind.Empty or TileKind.Acid) { Puff(w.At, 6, 55f); waves.RemoveAt(i); continue; }
                if (dust.Range(0f, 1f) < 0.8f) dust.Emit(w.At - new Vector2(0f, 2f), new Vector2(-w.Dir * dust.Range(5f, 40f), -dust.Range(20f, 80f)), dust.Range(0.25f, 0.5f), Wreckage.DustPale, Wreckage.DustDim, 60f, dust.Range(4f, 9f), Look.Puff);
                Strike(hero, new Aabb(w.At.X - 8f, w.At.Y - w.Height, 16f, w.Height), "husk_wave", w.Owner, w.At.X - w.Dir * 20f);
            }
            foreach (var s in slabs) s.Age += dt;
            slabs.RemoveAll(s => s.Age >= SlabLife);
            foreach (var c in chips)
            {
                c.Age += dt; c.Vel.Y += 700f * dt; c.At += c.Vel * dt;
                if (c.At.Y > c.Floor && c.Vel.Y > 0f) { c.At.Y = c.Floor; c.Vel = new Vector2(c.Vel.X * 0.4f, c.Vel.Y > 90f ? -c.Vel.Y * 0.28f : 0f); }
            }
            chips.RemoveAll(c => c.Age >= c.Life);
            for (int i = stones.Count - 1; i >= 0; i--)
            {
                var s = stones[i];
                if ((s.Wait -= dt) > 0f)
                {
                    // the warning: dust from above, and the spot on the floor
                    if (dust.Range(0f, 1f) < 0.6f) dust.Emit(new Vector2(s.X + dust.Range(-7f, 7f), s.Y), new Vector2(0f, dust.Range(30f, 110f)), 0.8f, Wreckage.DustPale, Wreckage.DustDim, 260f, dust.Range(1.4f, 3f));
                    if (dust.Range(0f, 1f) < 0.25f) dust.Emit(new Vector2(s.X + dust.Range(-10f, 10f), s.Floor - 1f), new Vector2(dust.Range(-10f, 10f), -12f), 0.4f, Wreckage.DustPale, Wreckage.DustDim, 0f, dust.Range(3f, 6f), Look.Puff);
                    continue;
                }
                s.Speed = MathF.Min(s.Speed + 900f * dt, 420f); s.Y += s.Speed * dt; s.Turn += s.Spin * dt;
                bool hit = Strike(hero, new Aabb(s.X - 9f, s.Y - 9f, 18f, 18f), "husk_stone", s.Owner, s.X);
                // what it was falling onto may be gone by now
                bool gone = map.Get(TileMap.ToTile(s.X), s.Row) == TileKind.Empty;
                if (!hit && (gone ? s.Y < map.PixelHeight : s.Y < s.Floor - 8f)) continue;
                for (int k = 0; k < 9; k++)
                    chips.Add(new Chip { At = new Vector2(s.X + dust.Range(-7f, 7f), s.Y + dust.Range(-6f, 4f)), Vel = new Vector2(dust.Range(-120f, 120f), -dust.Range(40f, 190f)), Floor = (gone ? s.Y + 400f : s.Floor) - 3f, Life = dust.Range(0.6f, 1.1f), Look = dust.Random.Next(splinters.Frames.Length), Flip = dust.Random.Next(2) == 0 });
                Puff(new Vector2(s.X, s.Y + 6f), 6, 50f);
                GameEvents.RaiseBossSound("stone_fall", new Vector2(s.X, s.Y));
                stones.RemoveAt(i);
            }
            dust.Update(dt);
        }

        private static bool Strike(IHittable hero, in Aabb box, string id, object owner, float from)
        {
            if (!hero.CanBeHit || !box.Intersects(hero.Hurtbox)) return false;
            float dir = hero.Hurtbox.Center.X < from ? -1f : 1f;
            var hit = new HitInfo(owner, hero, id, 1, (box.Center + hero.Hurtbox.Center) * 0.5f);
            hero.TakeHit(hit, new Vector2(dir * 170f, -80f));
            GameEvents.RaiseHit(hit);
            return true;
        }

        private void Puff(Vector2 at, int count, float speed)
        {
            for (int i = 0; i < count; i++)
                dust.Emit(at + new Vector2(dust.Range(-6f, 6f), dust.Range(-4f, 2f)), new Vector2(dust.Range(-speed, speed), -dust.Range(0f, speed * 0.7f)), dust.Range(0.35f, 0.8f), Wreckage.DustPale, Wreckage.DustDim, -12f, dust.Range(5f, 11f), Look.Puff);
        }

        public void Draw(PixelRenderer r)
        {
            foreach (var s in slabs)
            {
                // up at once, a moment there, then back into the floor; only what is above the floor is drawn
                float k = s.Age < 0.06f ? s.Age / 0.06f : 1f - MathF.Pow(Math.Max(0f, (s.Age - 0.14f) / (SlabLife - 0.14f)), 2f);
                var tex = floorSlabs.Frames[s.Look];
                float tall = MathF.Round(MathF.Min(s.Height * k + 3f, tex.Height)); // 3: the empty rows at the top of the pictures
                r.DrawChunk(tex, new RectangleF(0f, 0f, tex.Width, tall), new Vector2(MathF.Round(s.At.X), s.At.Y - tall / 2f), 0f, Color.White, s.Flip);
            }
            foreach (var s in stones)
            {
                if (s.Wait > 0f) continue;
                int n = s.Art.Frames.Length;
                Whole(s.Art.Frames[(((int)MathF.Floor(s.Turn) % n) + n) % n], new Vector2(s.X, s.Y), false);
            }
            foreach (var c in chips)
                if (c.Life - c.Age > 0.25f || (int)(c.Age * 30f) % 2 == 0) Whole(splinters.Frames[c.Look], c.At, c.Flip); // blinks out
            void Whole(Stride.Graphics.Texture tex, Vector2 at, bool flip) => r.DrawChunk(tex, new RectangleF(0f, 0f, tex.Width, tex.Height), new Vector2(MathF.Round(at.X), MathF.Round(at.Y)), 0f, Color.White, flip);
            dust.Draw(r, shines: false);
        }
    }
}
