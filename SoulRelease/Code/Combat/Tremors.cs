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

        private sealed class Wave { public Vector2 At; public float Dir, Speed, Height, Left, Age; public object Owner; }
        private sealed class Stone { public float X, Y, Floor, Wait, Speed, Angle, Spin; public int Look; public object Owner; public int Row; }

        private readonly List<Wave> waves = new();
        private readonly List<Stone> stones = new();
        private readonly Particles dust = new() { Max = 700 };
        private readonly SpriteAnim rocks;

        public int Waves => waves.Count;
        public int Stones => stones.Count;
        /// <summary>For tests: where stones are about to fall or falling.</summary>
        public IEnumerable<Vector2> StoneSpots { get { foreach (var s in stones) yield return new Vector2(s.X, s.Floor); } }

        public Tremors(SpriteLibrary library)
        {
            rocks = library.LoadSet(new SpriteSetData { Folder = "hall", Facing = 1, Pivot = new[] { 0f, 0f }, Animations = { ["debris"] = new AnimData { Folder = "debris" } } }).Get("debris");
        }

        public void Clear() { waves.Clear(); stones.Clear(); dust.Clear(); }

        /// <summary>A wave that starts at this spot on the floor and runs that way until a wall, an edge or the end of its strength.</summary>
        public void Send(Vector2 from, int dir, float speed, float height, float reach, object owner) =>
            waves.Add(new Wave { At = from, Dir = dir, Speed = speed, Height = height, Left = reach, Owner = owner });

        /// <summary>A stone that falls onto whatever floor or platform is under that height there. False when there is no room for one.</summary>
        public bool Drop(TileMap map, float x, float height, float wait, object owner)
        {
            int tx = TileMap.ToTile(x), row = TileMap.ToTile(height);
            if (map.Get(tx, row) == TileKind.Solid || x < map.Interior.Left + 8f || x > map.Interior.Right - 8f) return false;
            int top = row, floor = row;
            while (top > 0 && row - top < 14 && map.Get(tx, top - 1) != TileKind.Solid) top--;
            // the first floor at or under that height; a platform farther up doesn't catch it, it has already come loose under that
            while (floor < map.Height && map.Get(tx, floor) == TileKind.Empty) floor++;
            for (int y = row - 1; y >= top; y--) if (map.Get(tx, y) == TileKind.OneWay) { top = y + 1; break; }
            if (floor >= map.Height || map.Get(tx, floor) == TileKind.Acid || (floor - top) * T < 48f) return false;
            stones.Add(new Stone
            {
                X = x, Y = top * T + 6f, Floor = floor * T, Row = floor, Wait = wait, Look = rocks.Frames.Length - 1 - dust.Random.Next(3),
                Angle = dust.Range(0f, 6f), Spin = dust.Range(-5f, 5f), Owner = owner,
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
                if (w.Left <= 0f || map.Get(tx, row - 1) == TileKind.Solid || map.Get(tx, row) is TileKind.Empty or TileKind.Acid) { Puff(w.At, 6, 55f); waves.RemoveAt(i); continue; }
                if (dust.Range(0f, 1f) < 0.8f) dust.Emit(w.At - new Vector2(0f, 2f), new Vector2(-w.Dir * dust.Range(5f, 40f), -dust.Range(20f, 80f)), dust.Range(0.25f, 0.5f), Wreckage.DustPale, Wreckage.DustDim, 60f, dust.Range(4f, 9f), Look.Puff);
                Strike(hero, new Aabb(w.At.X - 8f, w.At.Y - w.Height, 16f, w.Height), "husk_wave", w.Owner, w.At.X - w.Dir * 20f);
            }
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
                s.Speed = MathF.Min(s.Speed + 900f * dt, 420f); s.Y += s.Speed * dt; s.Angle += s.Spin * dt;
                bool hit = Strike(hero, new Aabb(s.X - 9f, s.Y - 9f, 18f, 18f), "husk_stone", s.Owner, s.X);
                // what it was falling onto may be gone by now
                bool gone = map.Get(TileMap.ToTile(s.X), s.Row) == TileKind.Empty;
                if (!hit && (gone ? s.Y < map.PixelHeight : s.Y < s.Floor - 8f)) continue;
                for (int k = 0; k < 12; k++) dust.Emit(new Vector2(s.X, s.Y), new Vector2(dust.Range(-130f, 130f), -dust.Range(20f, 170f)), dust.Range(0.35f, 0.7f), new Color(126, 124, 134), new Color(52, 50, 60), 620f, dust.Range(1.6f, 4.4f));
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
            foreach (var w in waves)
                for (int i = -5; i <= 5; i++)
                {
                    // a crest of broken floor
                    float k = MathF.Cos(i / 6f * MathF.PI / 2f) * MathF.Min(1f, w.Age * 9f), tall = w.Height * k * 1.25f * (0.72f + 0.28f * MathF.Sin(w.At.X * 0.4f + i * 2.1f));
                    float x = w.At.X + i * 3f - w.Dir * MathF.Abs(i);
                    r.FillRect(x, w.At.Y - tall, 3, tall, i % 2 == 0 ? new Color(92, 90, 104) : new Color(66, 64, 76));
                    r.FillRect(x, w.At.Y - tall, 3, 2, new Color(168, 164, 172));
                }
            foreach (var s in stones)
            {
                if (s.Wait > 0f) continue;
                var tex = rocks.Frames[s.Look];
                r.DrawChunk(tex, new RectangleF(0f, 0f, tex.Width, tex.Height), new Vector2(s.X, s.Y), s.Angle, new Color(214, 210, 222));
            }
            dust.Draw(r, shines: false);
        }
    }
}
