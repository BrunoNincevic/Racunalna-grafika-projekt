using System;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;
using Stride.Graphics;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// PLACEHOLDER ART. Generates a night sky, a ruined cathedral silhouette and stone tiles in code,
    /// until the real tileset and background exist. Replace this class (not the TileMap) when they do.
    /// </summary>
    public sealed class ArenaArt : IDisposable
    {
        private readonly Texture background;
        private readonly Texture stone;
        private readonly Texture stoneTop;
        private readonly Texture ledge;

        public ArenaArt(GraphicsDevice device)
        {
            background = Make(device, PixelRenderer.Width, PixelRenderer.Height, PaintBackground);
            stone = Make(device, 16, 16, (x, y) => PaintStone(x, y, false));
            stoneTop = Make(device, 16, 16, (x, y) => PaintStone(x, y, true));
            ledge = Make(device, 16, 16, PaintLedge);
        }

        public void Draw(PixelRenderer r, TileMap map)
        {
            r.Draw(background, 0, 0, Color.White);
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

        private static Texture Make(GraphicsDevice device, int w, int h, Func<int, int, Color> paint)
        {
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = paint(x, y);
            return Texture.New2D(device, w, h, PixelFormat.R8G8B8A8_UNorm, px);
        }

        private static float Hash(int x, int y)
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) / (float)uint.MaxValue;
        }

        private static Color Lerp(Color a, Color b, float t) => Color.Lerp(a, b, Math.Clamp(t, 0f, 1f));

        private static Color PaintBackground(int x, int y)
        {
            const int H = PixelRenderer.Height;
            float t = y / (float)H;
            var c = Lerp(new Color(14, 12, 24), new Color(40, 30, 46), t);

            // Stars
            if (y < 170 && Hash(x, y) > 0.9975f) c = new Color(150, 140, 160);

            // Moon with a warm halo
            float dx = x - 470, dy = y - 70;
            float d = MathF.Sqrt(dx * dx + dy * dy);
            if (d < 70) c = Lerp(c, new Color(70, 58, 52), (70 - d) / 70f * 0.5f);
            if (d < 22) c = Lerp(new Color(226, 206, 160), new Color(190, 168, 126), Hash(x / 3, y / 3) * 0.6f + dy / 60f);

            // Far ruined cathedral: nave, two spires (one broken), rose window gap
            int ground = H - 60;
            bool cathedral =
                (x > 150 && x < 400 && y > ground - 90) ||                            // nave
                (x > 170 && x < 205 && y > ground - 170 + Math.Abs(x - 187) * 4) ||   // left spire
                (x > 170 && x < 205 && y > ground - 140) ||
                (x > 345 && x < 380 && y > ground - 120 + (x % 7)) ||                 // broken right spire
                (x > 230 && x < 330 && y > ground - 120 + Math.Abs(x - 280) * 1.2f);  // roof gable
            bool window = (x - 280) * (x - 280) + (y - (ground - 70)) * (y - (ground - 70)) < 130;
            bool arches = y > ground - 60 && y < ground - 25 && (x - 160) % 28 > 8 && (x - 160) % 28 < 18 && x > 160 && x < 395;
            if (cathedral && !window && !arches) c = Lerp(new Color(24, 20, 32), new Color(30, 24, 38), t);
            if (cathedral && window) c = new Color(60, 46, 40);

            // Near graveyard silhouettes: hills, gravestones and crosses
            float hill = ground + 18 + MathF.Sin(x * 0.02f) * 6 + MathF.Sin(x * 0.051f) * 3;
            bool stoneShape = false;
            for (int i = 0; i < 14; i++)
            {
                int gx = 20 + i * 46 + (int)(Hash(i, 7) * 20);
                int gh = 10 + (int)(Hash(i, 3) * 10);
                bool cross = Hash(i, 11) > 0.6f;
                if (cross) stoneShape |= (Math.Abs(x - gx) <= 1 && y > hill - gh - 6) || (Math.Abs(y - (hill - gh)) <= 1 && Math.Abs(x - gx) <= 4);
                else stoneShape |= Math.Abs(x - gx) <= 4 && y > hill - gh + (Math.Abs(x - gx) == 4 ? 2 : 0);
            }
            if (y > hill || stoneShape) c = Lerp(new Color(16, 13, 20), new Color(10, 8, 14), (y - hill) / 40f);

            // Low mist
            if (y > ground) c = Lerp(c, new Color(46, 40, 52), 0.25f * MathF.Sin((x + y * 3) * 0.015f) + 0.15f);
            return c;
        }

        private static Color PaintStone(int x, int y, bool top)
        {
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

        public void Dispose()
        {
            background.Dispose();
            stone.Dispose();
            stoneTop.Dispose();
            ledge.Dispose();
        }
    }
}
