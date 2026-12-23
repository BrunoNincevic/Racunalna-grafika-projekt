using System;
using System.Collections.Generic;
using System.IO;
using Stride.Core.Mathematics;

namespace SoulRelease.Physics2D
{
    public enum TileKind { Empty, Solid, OneWay, Acid }

    /// <summary>
    /// The arena, loaded from a text file where each character is one 16x16 tile:
    ///   # solid stone     = one-way platform (jump up through, stand on top, Down+Jump to drop)
    ///   ~ acid: nothing stands on it, everything sinks in (what it does: player.json "acid", EnemyActor.Dissolve)
    ///   . empty           any letter = a marker (P player spawn, G/W/B/C enemy spawn points)
    /// </summary>
    public sealed class TileMap
    {
        public const int TileSize = 16;
        /// <summary>How much of a one-way ledge tile is really wood, from the top (what crawlers cling to).</summary>
        public const float LedgeThickness = 4f;

        public int Width { get; }
        public int Height { get; }
        public float PixelWidth => Width * TileSize;
        public float PixelHeight => Height * TileSize;

        /// <summary>Height of the lowest floor in pixels: the ground fog lies on it.</summary>
        public float FogFloor => Math.Max(1, Height - 2) * TileSize;

        private readonly TileKind[,] tiles;
        private readonly List<(char Id, Vector2 Feet)> markers = new();

        public IReadOnlyList<(char Id, Vector2 Feet)> Markers => markers;

        /// <summary>The floor under these columns came up to this height (pixels): the spawn places on it come along.</summary>
        public void RaiseMarkers(int x0, int x1, float bottom, float surface)
        {
            for (int i = 0; i < markers.Count; i++)
            {
                var (id, feet) = markers[i];
                if (feet.X >= x0 * TileSize && feet.X < (x1 + 1) * TileSize && feet.Y > surface && feet.Y <= bottom) markers[i] = (id, new Vector2(feet.X, surface));
            }
        }

        private TileMap(string[] rows)
        {
            Height = rows.Length;
            foreach (var r in rows) Width = Math.Max(Width, r.Length);
            tiles = new TileKind[Width, Height];

            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                char c = x < rows[y].Length ? rows[y][x] : '.';
                switch (c)
                {
                    case '#': tiles[x, y] = TileKind.Solid; break;
                    case '=': tiles[x, y] = TileKind.OneWay; break;
                    case '~': tiles[x, y] = TileKind.Acid; HasAcid = true; break;
                    case '.': case ' ': break;
                    default:
                        // Marker: feet stand on the bottom edge of the marker's tile.
                        markers.Add((c, new Vector2((x + 0.5f) * TileSize, (y + 1) * TileSize)));
                        break;
                }
            }

            // the arena's shell: rows and columns that are stone from end to end
            int left = 0, right = Width, floor = Height;
            while (left < Width && ColumnSolid(left)) left++;
            while (right > left && ColumnSolid(right - 1)) right--;
            while (floor > 0 && RowSolid(floor - 1)) floor--;
            Interior = new Aabb(left * TileSize, 0f, (right - left) * TileSize, floor * TileSize);
        }

        /// <summary>Is there any acid on this map? (Without it nobody has to look out for it.)</summary>
        public bool HasAcid { get; }

        /// <summary>Is this body at least <paramref name="depth"/> pixels deep in acid?</summary>
        public bool InAcid(in Aabb body, float depth)
        {
            if (!HasAcid) return false;
            int row = ToTile(body.Bottom - depth);
            for (int x = ToTile(body.Left + 1f); x <= ToTile(body.Right - 1f); x++) if (Get(x, row) == TileKind.Acid) return true;
            return false;
        }

        /// <summary>Would something falling down this column, from this row on, end up in acid?</summary>
        public bool AcidBelow(int tx, int ty)
        {
            if (!HasAcid) return false;
            for (; ty < Height; ty++)
                if (Get(tx, ty) is var kind and not TileKind.Empty) return kind == TileKind.Acid;
            return false;
        }

        /// <summary>The space between the outer walls and above the ground, in pixels. What goes through stone still stays in here.</summary>
        public Aabb Interior { get; }

        private bool ColumnSolid(int x) { for (int y = 0; y < Height; y++) if (tiles[x, y] != TileKind.Solid) return false; return true; }
        private bool RowSolid(int y) { for (int x = 0; x < Width; x++) if (tiles[x, y] != TileKind.Solid) return false; return true; }

        /// <summary>Stone somewhere on the straight line between two points, or at its end (wooden ledges don't count).</summary>
        public bool StoneBetween(Vector2 from, Vector2 to)
        {
            int steps = Math.Max(1, (int)((to - from).Length() / 2f));
            for (int i = 1; i <= steps; i++)
            {
                var p = Vector2.Lerp(from, to, i / (float)steps);
                if (Get(ToTile(p.X), ToTile(p.Y)) == TileKind.Solid) return true;
            }
            return false;
        }

        public static TileMap Load(string path)
        {
            var rows = new List<string>();
            foreach (var line in File.ReadAllLines(path))
            {
                if (line.StartsWith("//")) continue; // comments
                rows.Add(line.TrimEnd());
            }
            return new TileMap(rows.ToArray());
        }

        private readonly HashSet<(int, int)> ledges = new();

        /// <summary>Adds a platform (a prop you can stand on): one-way, or solid when <paramref name="solid"/> (you have to get round it to stand on it). Stone stays stone.</summary>
        public void AddLedge(int x0, int x1, int row, bool solid = false)
        {
            for (int x = Math.Max(0, x0); x <= Math.Min(Width - 1, x1); x++)
                if (row >= 0 && row < Height && tiles[x, row] == TileKind.Empty) { tiles[x, row] = solid ? TileKind.Solid : TileKind.OneWay; ledges.Add((x, row)); }
        }

        private readonly HashSet<(int, int)> noGrip = new();

        /// <summary>This stone is loose: the hero can't slide down it or kick off from it.</summary>
        public void SetNoGrip(int x, int y) => noGrip.Add((x, y));
        public bool NoGrip(int x, int y) => noGrip.Contains((x, y));

        /// <summary>Goes up whenever a tile changes during a run (a boss breaks the place up), so paths are worked out again.</summary>
        public int Version { get; private set; }

        /// <summary>Changes one tile while the game runs.</summary>
        public void Set(int x, int y, TileKind kind)
        {
            if (x < 0 || y < 0 || x >= Width || y >= Height || tiles[x, y] == kind) return;
            tiles[x, y] = kind;
            Version++;
        }

        /// <summary>Takes away the ledges (props, not stone) on these columns of a row.</summary>
        public void ClearLedge(int x0, int x1, int row)
        {
            for (int x = x0; x <= x1; x++) if (Get(x, row) == TileKind.OneWay || ledges.Contains((x, row))) Set(x, row, TileKind.Empty);
        }

        public Vector2 FindMarker(char id, Vector2 fallback)
        {
            foreach (var m in markers) if (m.Id == id) return m.Feet;
            return fallback;
        }

        /// <summary>Outside the map: the sides and floor are walls, the sky is open.</summary>
        public TileKind Get(int tx, int ty)
        {
            if (tx < 0 || tx >= Width) return TileKind.Solid;
            if (ty >= Height) return TileKind.Solid;
            if (ty < 0) return TileKind.Empty;
            return tiles[tx, ty];
        }

        public static int ToTile(float pixels) => (int)MathF.Floor(pixels / TileSize);
    }
}
