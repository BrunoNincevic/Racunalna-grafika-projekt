using System;
using System.IO;
using SoulRelease.Data;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;
using Stride.Graphics;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// A map's look. Paints placeholder art in code for the map's theme (graveyard: night sky, ruined
    /// cathedral; crypt: arches and coffin niches in green gloom), and swaps in real PNGs wherever
    /// maps.json names them (background, solidTile, solidTopTile, ledgeTile).
    /// </summary>
    public sealed class ArenaArt : IDisposable
    {
        private readonly Texture background;          // one flat picture (maps.json "background"), or...
        private readonly ParallaxBackground parallax; // ...layers at different distances
        private readonly WorldArt world;              // a big scrolling map paints everything itself
        private readonly Texture stone;
        private readonly Texture stoneTop;
        private readonly Texture ledge;

        /// <summary>Colour of the fog over the floor: sick green in the crypt, moonlit blue outside.</summary>
        public Vector3 FogColor { get; }

        public ArenaArt(GraphicsDevice device, MapData data = null, SpriteLibrary library = null)
        {
            FogColor = data?.Theme == "crypt" ? new Vector3(0.30f, 0.40f, 0.34f) : new Vector3(0.42f, 0.46f, 0.60f);
            if (data?.World != null)
            {
                world = new WorldArt(device, GameData.Load<WorldArtData>(data.World), WorldArtData.LoadMap(data));
                FogColor = world.FogColor;
                return;
            }
            paintCrypt = data?.Theme == "crypt";
            background = Png(library, data?.Background);
            if (background == null) parallax = LayersFromFiles(library, data) ?? new ParallaxBackground(device, data?.Theme);
            stone = Png(library, data?.SolidTile) ?? Make(device, 16, 16, (x, y) => PaintStone(x, y, false));
            stoneTop = Png(library, data?.SolidTopTile) ?? Png(library, data?.SolidTile) ?? Make(device, 16, 16, (x, y) => PaintStone(x, y, true));
            ledge = Png(library, data?.LedgeTile) ?? Make(device, 16, 16, PaintLedge);
            paintCrypt = false;
        }

        private static Texture Png(SpriteLibrary library, string relative)
        {
            if (library == null || string.IsNullOrEmpty(relative)) return null;
            var path = GameData.PathOf(relative);
            return File.Exists(path) ? library.LoadTexture(path) : null;
        }

        private static ParallaxBackground LayersFromFiles(SpriteLibrary library, MapData data)
        {
            if (data?.Layers == null || data.Layers.Count == 0) return null;
            var art = new System.Collections.Generic.List<(Texture, float, float, bool)>();
            foreach (var l in data.Layers) if (Png(library, l.Image) is { } tex) art.Add((tex, l.Depth, l.Drift, l.Front));
            return art.Count == 0 ? null : new ParallaxBackground(art);
        }

        /// <summary>Adds the map's own lights (moon, windows, candles) where they are drawn this frame.</summary>
        public void CollectLights(PixelRenderer r) { parallax?.CollectLights(r.SceneLights); world?.CollectLights(r); }

        /// <summary>Slides the background layers as the hero moves.</summary>
        public void Update(Vector2 focus, float dt) { parallax?.Update(focus, dt); world?.Update(dt); }

        /// <summary>The big painted map, if this is one (bosses can break it up).</summary>
        public WorldArt World => world;

        /// <summary>Which part of the map the menu shows (top left corner, world pixels).</summary>
        public Vector2 MenuView => world?.MenuView ?? Vector2.Zero;

        /// <summary>Dark weeds and rubble in front of everything, only over the floor strip.</summary>
        public void DrawFront(PixelRenderer r) { parallax?.Draw(r, front: true); }

        public void Draw(PixelRenderer r, TileMap map)
        {
            if (world != null) { world.Draw(r); return; }
            // A half-size background (e.g. 320x180) is drawn at double size, pixels kept square
            if (parallax != null) parallax.Draw(r, front: false);
            else if (background.Width * 2 <= PixelRenderer.Width) r.DrawStretched(background, 0, 0, PixelRenderer.Width, PixelRenderer.Height, Color.White);
            else r.Draw(background, 0, 0, Color.White);
            const int ts = TileMap.TileSize;
            for (int ty = 0; ty < map.Height; ty++)
            for (int tx = 0; tx < map.Width; tx++)
            {
                switch (map.Get(tx, ty))
                {
                    case TileKind.Solid:
                        bool open = map.Get(tx, ty - 1) != TileKind.Solid;
                        r.Draw(open ? stoneTop : stone, tx * ts, ty * ts, Color.White);
                        break;
                    case TileKind.OneWay:
                        r.Draw(ledge, tx * ts, ty * ts, Color.White);
                        break;
                }
            }
        }

        // ------------------------------------------------------------------ painting helpers

        private readonly System.Collections.Generic.List<Texture> owned = new(); // painted here (PNGs belong to the library)

        private Texture Make(GraphicsDevice device, int w, int h, Func<int, int, Color> paint)
        {
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = paint(x, y);
            var tex = Texture.New2D(device, w, h, PixelFormat.R8G8B8A8_UNorm, px);
            owned.Add(tex);
            return tex;
        }

        private static float Hash(int x, int y)
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) / (float)uint.MaxValue;
        }

        private static Color Lerp(Color a, Color b, float t) => Color.Lerp(a, b, Math.Clamp(t, 0f, 1f));

        private static bool paintCrypt; // set while painting the crypt's placeholder tiles

        private static Color PaintStone(int x, int y, bool top)
        {
            if (paintCrypt) return PaintCryptStone(x, y, top);
            // Two staggered bricks per tile
            bool mortar = y == 7 || y == 15 || (y < 7 ? x == 0 : x == 8);
            float n = Hash(x, y);
            var c = mortar ? new Color(22, 20, 26) : Lerp(new Color(52, 48, 58), new Color(66, 60, 70), n);
            if (!mortar && (y == 0 || y == 8)) c = Lerp(c, new Color(84, 78, 88), 0.5f);
            if (top && y < 3)
            {
                // Moss / grave dirt on exposed tops
                bool moss = y == 0 || n > 0.45f;
                if (moss) c = Lerp(new Color(44, 52, 38), new Color(62, 70, 48), n);
            }
            return c;
        }

        private static Color PaintLedge(int x, int y)
        {
            float n = Hash(x + 31, y + 5);
            if (y < 4)
            {
                if (y == 0) return new Color(98, 86, 78);
                if (y == 3) return new Color(30, 26, 32);
                return Lerp(new Color(70, 62, 64), new Color(80, 72, 72), n);
            }
            // Thin support struts under the ledge
            if ((x == 2 || x == 13) && y < 9) return new Color(40, 34, 40);
            return Color.Transparent;
        }

        // ------------------------------------------------------------------ crypt theme (placeholder)

        private static Color PaintCryptStone(int x, int y, bool top)
        {
            bool mortar = y == 7 || y == 15 || (y < 7 ? x == 4 : x == 12);
            float n = Hash(x + 13, y + 29);
            var c = mortar ? new Color(12, 16, 14) : Lerp(new Color(38, 46, 42), new Color(50, 58, 52), n);
            if (!mortar && (y == 0 || y == 8)) c = Lerp(c, new Color(66, 76, 66), 0.5f);
            if (top && y < 4 && (y == 0 || n > 0.35f)) c = Lerp(new Color(40, 70, 40), new Color(64, 96, 52), n); // thick moss
            return c;
        }

        public void Dispose()
        {
            foreach (var tex in owned) tex.Dispose();
            owned.Clear();
            parallax?.Dispose();
            world?.Dispose();
        }
    }
}
