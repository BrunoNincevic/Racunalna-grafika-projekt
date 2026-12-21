using System;
using System.Collections.Generic;
using Stride.Core.Mathematics;
using Stride.Graphics;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// A background made of layers at different distances. As the hero moves, far layers stay put and
    /// near ones glide a few pixels, so the flat picture reads as depth. They are drawn at window resolution and
    /// move by fractions of a pixel, slowly, so it feels calm. Layers are painted in code per theme
    /// ("graveyard", "crypt") or come from maps.json "layers" (PNGs, 736x384 with the visible 640x360 centred).
    /// </summary>
    public sealed class ParallaxBackground : IDisposable
    {
        /// <summary>Extra painted pixels on each side, so a sliding layer never shows its edge.</summary>
        public const int MarginX = 48, MarginY = 12;
        private const int W = PixelRenderer.Width, H = PixelRenderer.Height;
        /// <summary>Textures are stored this many times bigger, so pixels keep sharp edges while gliding.</summary>
        private const int Sharp = 3;
        /// <summary>About how many seconds the background takes to catch up with the hero.</summary>
        private const float Settle = 0.9f;

        private sealed class Layer
        {
            public Texture Tex;
            public int W, H;        // size in canvas pixels
            public float Depth;     // how many pixels it slides when the hero is at the edge of the map
            public float Drift;     // pixels per second it floats sideways by itself (mist, clouds), tiled
            public bool Front;      // drawn over the fight (only the bottom strip)
        }

        private readonly List<Layer> layers = new();

        /// <summary>A light painted into a layer (moon, window, candle): slides with its layer.</summary>
        private struct PaintedLight
        {
            public Vector2 Pos;     // where it is painted, in canvas pixels
            public float Depth;     // its layer's depth
            public float Radius;
            public Vector3 Color;
            public float Flicker;   // 0 = steady, 0.15 = a candle
            public bool Always;     // glows a little even with the soul held
        }
        private readonly List<PaintedLight> lights = new();

        private void Light(float x, float y, float depth, float radius, Vector3 color, float flicker = 0f, bool always = false) =>
            lights.Add(new PaintedLight { Pos = new Vector2(x, y), Depth = depth, Radius = radius, Color = color, Flicker = flicker, Always = always });

        /// <summary>The painted lights where they are drawn this frame (seen by the SoulLight shader in the dark).</summary>
        public void CollectLights(List<SceneLight> into)
        {
            for (int i = 0; i < lights.Count; i++)
            {
                var l = lights[i];
                float k = 1f;
                if (l.Flicker > 0f) k = 1f - l.Flicker * (0.5f + 0.5f * MathF.Sin(time * 9.1f + i * 2.3f) * MathF.Sin(time * 13.7f + i));
                into.Add(new SceneLight(new Vector2(l.Pos.X - camera.X * l.Depth, l.Pos.Y), l.Radius, l.Color * k, l.Always));
            }
        }
        private readonly List<Texture> owned = new();
        private readonly GraphicsDevice device;
        private Vector2 camera, cameraSpeed; // camera.X is -1..1, follows the hero softly
        private float time;

        public ParallaxBackground(GraphicsDevice device, string theme)
        {
            this.device = device;
            if (theme == "crypt") BuildCrypt(); else BuildGraveyard(skyOnly: theme == "sky");
        }

        public ParallaxBackground(IEnumerable<(Texture Tex, float Depth, float Drift, bool Front)> art)
        {
            foreach (var a in art) layers.Add(new Layer { Tex = a.Tex, W = a.Tex.Width, H = a.Tex.Height, Depth = a.Depth, Drift = a.Drift, Front = a.Front });
        }

        /// <summary>Call every frame with where the action is (the hero).</summary>
        public void Update(Vector2 focus, float dt)
        {
            time += dt;
            var target = new Vector2(Math.Clamp((focus.X - W / 2f) / (W / 2f), -1f, 1f), Math.Clamp((focus.Y - H / 2f) / (H / 2f), -1f, 1f));
            target.Y = 0f; // jumping never moves the background
            // critically damped spring: starts gently, stops gently, never overshoots
            float k = 2f / Settle;
            for (int i = 0; i < 4; i++)
            {
                cameraSpeed += (k * k * (target - camera) - 2f * k * cameraSpeed) * (dt / 4f);
                camera += cameraSpeed * (dt / 4f);
            }
        }

        public void Draw(PixelRenderer r, bool front)
        {
            if (!front) r.BeginBackdrop();
            foreach (var l in layers)
            {
                if (l.Front != front) continue;
                float x = -MarginX - camera.X * l.Depth, y = -MarginY;
                if (front) { r.DrawStretched(l.Tex, x, y, l.W, l.H, Color.White); continue; } // on the canvas, over the fight
                if (l.Drift == 0f) { r.DrawSmooth(l.Tex, x, y, l.W, l.H); continue; }
                // drifting layers repeat sideways
                float off = (x + time * l.Drift) % l.W;
                if (off > 0f) off -= l.W;
                for (; off < W; off += l.W) r.DrawSmooth(l.Tex, off, y, l.W, l.H);
            }
            if (!front) r.EndBackdrop();
        }

        // ------------------------------------------------------------------ painting helpers

        private void Add(float depth, Func<int, int, Color> paint, float drift = 0f, bool front = false)
        {
            int w = W + MarginX * 2, h = H + MarginY * 2;
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = paint(x - MarginX, y - MarginY);
            int s = front ? 1 : Sharp;
            var big = new Color[w * s * h * s];
            for (int y = 0; y < h * s; y++)
            for (int x = 0; x < w * s; x++)
                big[y * w * s + x] = px[y / s * w + x / s];
            var tex = Texture.New2D(device, w * s, h * s, PixelFormat.R8G8B8A8_UNorm, big);
            owned.Add(tex);
            layers.Add(new Layer { Tex = tex, W = w, H = h, Depth = depth, Drift = drift, Front = front });
        }

        private static float Hash(int x, int y)
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) / (float)uint.MaxValue;
        }

        private static Color Lerp(Color a, Color b, float t) => Color.Lerp(a, b, Math.Clamp(t, 0f, 1f));
        private static int Mod(int a, int m) => ((a % m) + m) % m;

        /// <summary>See-through colour (the renderer wants colour already multiplied by alpha).</summary>
        private static Color Veil(Color c, float a)
        {
            a = Math.Clamp(a, 0f, 1f);
            return new Color((byte)(c.R * a), (byte)(c.G * a), (byte)(c.B * a), (byte)(255 * a));
        }

        /// <summary>Soft drifting mist that repeats every texture width; strongest at y = centre.</summary>
        private static Func<int, int, Color> Mist(Color c, float centre, float height, float strength) => (x, y) =>
        {
            float a = (x + MarginX) / (float)(W + MarginX * 2) * MathF.PI * 2f;
            float n = 0.55f + 0.25f * MathF.Sin(a * 3f + y * 0.05f) + 0.2f * MathF.Sin(a * 7f - y * 0.09f);
            float v = 1f - MathF.Abs(y - centre) / height;
            // 4 steps, so it stays pixel art rather than a smooth blur
            return v <= 0f ? Color.Transparent : Veil(c, MathF.Floor(v * n * strength * 24f) / 24f);
        };

        // ------------------------------------------------------------------ graveyard: far = pale and hazy, near = dark

        /// <param name="skyOnly">just the sky, the moon and far mountains (big maps bring their own nearer layers).</param>
        private void BuildGraveyard(bool skyOnly = false)
        {
            const int ground = H - 60;

            // Sky (does not move)
            Add(0f, (x, y) =>
            {
                float t = MathF.Max(0f, y / (float)H);
                var c = Lerp(new Color(13, 12, 25), new Color(58, 44, 66), MathF.Pow(t, 1.4f));
                if (y < 190 && Hash(x, y) > 0.9978f) c = Lerp(c, new Color(176, 166, 186), 0.35f + Hash(y, x) * 0.65f);
                return c;
            });
            // Moon and its halo
            Add(0.4f, (x, y) =>
            {
                float dx = x - 470, dy = y - 76, d = MathF.Sqrt(dx * dx + dy * dy);
                if (d < 26)
                {
                    bool crater = (dx + 8) * (dx + 8) + (dy - 5) * (dy - 5) < 22 || (dx - 9) * (dx - 9) + (dy + 7) * (dy + 7) < 12 || (dx - 5) * (dx - 5) + (dy - 13) * (dy - 13) < 9;
                    return crater ? new Color(186, 166, 130) : Lerp(new Color(232, 214, 172), new Color(202, 180, 140), (dx + dy) / 50f + 0.3f);
                }
                return d < 84 ? Veil(new Color(150, 122, 104), (84 - d) / 58f * (84 - d) / 58f * 0.3f) : Color.Transparent;
            });
            Add(0.8f, Mist(new Color(84, 70, 96), 96, 44, 0.42f), drift: 0.8f); // thin cloud
            // Far mountains
            Add(1f, (x, y) =>
            {
                float top = 226 + MathF.Sin(x * 0.011f + 1f) * 22 + MathF.Sin(x * 0.037f) * 9 + MathF.Abs(Mod(x, 46) - 23) * 0.35f;
                return y < top ? Color.Transparent : Lerp(new Color(50, 40, 62), new Color(64, 50, 72), (y - top) / 90f);
            });
            if (skyOnly)
            {
                Light(470, 76, 0.4f, 34, new Vector3(0.78f, 0.74f, 0.66f));
                Light(470, 76, 0.4f, 125, new Vector3(0.26f, 0.29f, 0.4f));
                return;
            }
            // Ruined cathedral
            Add(2.5f, (x, y) => Cathedral(x, y, ground));
            // Its lights: the moon (the disc itself, then a wide cold glow), the rose window and the tall windows that still glow
            Light(470, 76, 0.4f, 34, new Vector3(0.78f, 0.74f, 0.66f));
            Light(470, 76, 0.4f, 125, new Vector3(0.26f, 0.29f, 0.4f));
            Light(276, ground + 14 - 84, 2.5f, 46, new Vector3(0.9f, 0.56f, 0.32f), always: true);
            for (int i = 0; i < 5; i++)
                if (Hash(i, 4) > 0.55f) Light(208 + i * 27 + 13.5f, ground + 14 - 36, 2.5f, 26, new Vector3(0.62f, 0.38f, 0.22f), always: true);
            Add(3f, Mist(new Color(88, 72, 98), ground - 14, 40, 0.5f), drift: -1.2f);
            // Dead trees and crosses on a middle hill
            Add(4.5f, (x, y) =>
            {
                float hill = ground - 4 + MathF.Sin(x * 0.016f + 2f) * 9 + MathF.Sin(x * 0.045f) * 3;
                bool on = y > hill;
                foreach (int tx in new[] { -18, 118, 438, 604 }) on |= DeadTree(x - tx, hill + 4 - y, tx);
                for (int i = 0; i < 12 && !on; i++)
                {
                    int gx = -30 + i * 60 + (int)(Hash(i, 21) * 26); int gh = 12 + (int)(Hash(i, 5) * 8);
                    on = Hash(i, 2) > 0.5f ? Cross(x - gx, hill + 3 - y, gh + 5) : Grave(x - gx, hill + 3 - y, gh, 4);
                }
                return on ? Lerp(new Color(31, 25, 40), new Color(24, 19, 31), (y - hill) / 30f) : Color.Transparent;
            });
            // Near graves
            Add(7f, (x, y) =>
            {
                float hill = ground + 20 + MathF.Sin(x * 0.02f) * 5 + MathF.Sin(x * 0.051f) * 3;
                bool on = y > hill - (Hash(x, 77) > 0.6f ? 2 : 0);
                for (int i = 0; i < 10 && !on; i++)
                {
                    int gx = -24 + i * 76 + (int)(Hash(i, 7) * 34); int gh = 18 + (int)(Hash(i, 3) * 12);
                    on = Hash(i, 11) > 0.62f ? Cross(x - gx, hill + 3 - y, gh + 8) : Grave(x - gx, hill + 3 - y, gh, 7);
                }
                return on ? Lerp(new Color(15, 12, 20), new Color(9, 7, 13), (y - hill) / 30f) : Color.Transparent;
            });
            Add(7.5f, Mist(new Color(62, 52, 72), H - 30, 34, 0.45f), drift: 1.8f);
            // In front of the fight: weeds and a broken fence, only over the stone floor strip
            Add(0f, (x, y) => Weeds(x, y, new Color(7, 6, 10)), front: true);
        }

        private static bool Grave(float dx, float up, int h, int half)
        {
            dx = MathF.Abs(dx);
            if (dx > half || up < 0) return false;
            float round = half - MathF.Sqrt(MathF.Max(0f, half * half - dx * dx)); // rounded top
            return up < h - round;
        }

        private static bool Cross(float dx, float up, int h) =>
            up >= 0 && (MathF.Abs(dx) <= 1 && up < h || MathF.Abs(up - h * 0.68f) <= 1.2f && MathF.Abs(dx) <= h * 0.28f);

        private static bool DeadTree(float dx, float up, int seed)
        {
            if (up < 0 || up > 92) return false;
            float lean = MathF.Sin(up * 0.06f + seed) * 4f;
            if (MathF.Abs(dx - lean) < 3.4f - up * 0.034f) return true;
            for (int i = 0; i < 6; i++)
            {
                float from = 30 + i * 9, dir = i % 2 == 0 ? 1 : -1, len = 34 - i * 3.5f;
                float along = (dx - MathF.Sin(from * 0.06f + seed) * 4f) * dir;
                if (along < 0 || along > len) continue;
                float y = from + along * 0.55f + MathF.Sin(along * 0.4f + i) * 2f;
                if (MathF.Abs(up - y) < 1.5f - along / len) return true;
                if (along > len * 0.45f && MathF.Abs(up - (y + (along - len * 0.45f) * 1.1f)) < 0.8f) return true; // twig
            }
            return false;
        }

        private static Color Cathedral(int x, int y, int ground)
        {
            float up = ground + 14 - y;
            if (up < 0) return new Color(44, 35, 54);
            bool Spire(int cx, int half, int wall, int tip, bool broken)
            {
                int dx = Math.Abs(x - cx);
                if (dx > half) return dx <= half + 3 && up < wall * 0.5f && up < wall * 0.5f - (dx - half) * 4; // buttress
                if (broken) return up < wall + MathF.Sin(x * 1.3f) * 4 + (x - cx) * 0.9f;
                return up < wall + (half - dx) * (tip - wall) / (float)half;
            }
            bool nave = x > 178 && x < 372 && up < 92 || MathF.Abs(x - 276) < 62 && up < 92 + (62 - MathF.Abs(x - 276)) * 0.8f;
            // a hole torn in the roof
            if (x > 300 && x < 338 && up > 70 + MathF.Abs(x - 318) * 0.9f + (x % 5)) nave = false;
            bool left = Spire(186, 18, 132, 206, false), right = Spire(366, 18, 118, 0, true), small = Spire(276, 6, 140, 170, false);
            if (!nave && !left && !right && !small) return Color.Transparent;

            var c = Lerp(new Color(39, 31, 50), new Color(47, 37, 57), 1f - up / 160f);
            if (Mod(x, 9) == 0 && Hash(x, y / 6) > 0.6f || Mod(y, 7) == 0 && Hash(x / 5, y) > 0.7f) c = Lerp(c, new Color(28, 22, 37), 0.5f);
            // moonlit right edges
            if ((x == 203 || x == 383) && up > 20) c = new Color(78, 64, 84);
            // rose window, tall windows, tower slits: a few still glow
            float rx = x - 276, ry = up - 84, rd = MathF.Sqrt(rx * rx + ry * ry);
            if (rd < 15) return rd > 13 || MathF.Abs(rx) < 1 || MathF.Abs(ry) < 1 || MathF.Abs(MathF.Abs(rx) - MathF.Abs(ry)) < 1 ? new Color(30, 23, 38) : Lerp(new Color(176, 116, 70), new Color(104, 66, 58), rd / 14f);
            int wx = Mod(x - 208, 27);
            if (x > 208 && x < 344 && wx > 8 && wx < 19 && up > 18 && up < 54 - MathF.Abs(wx - 13.5f) * 1.4f)
                return wx == 13 ? new Color(30, 23, 38) : Hash((x - 208) / 27, 4) > 0.55f ? new Color(112, 74, 60) : new Color(24, 18, 31);
            if ((Math.Abs(x - 186) < 3 || Math.Abs(x - 366) < 3) && (up > 96 && up < 116 || up > 56 && up < 72)) return new Color(24, 18, 31);
            return c;
        }

        /// <summary>Dark weeds and fence spikes along the very bottom, never above the floor line.</summary>
        private static Color Weeds(int x, int y, Color c)
        {
            float up = H - y;
            if (up < 3) return c;
            bool patch = MathF.Sin(x * 0.021f + 0.6f) + MathF.Sin(x * 0.053f) > 0.35f;
            for (int i = -4; i <= 4 && patch; i++)
            {
                int root = x + i; float h = 6 + Hash(root, 91) * 15, lean = (Hash(root, 17) - 0.5f) * 8;
                if (Hash(root, 5) > 0.45f && up < h && MathF.Abs(x - (root + lean * (up / h) * (up / h))) < 1.1f - up / h * 0.5f) return c;
            }
            int post = Mod(x, 230);
            if (post > 150 && post < 200 && (post % 10 < 2 && up < 20 - (post % 20 < 10 ? 0 : 3) || up > 11 && up < 14)) return c;
            return Color.Transparent;
        }

        // ------------------------------------------------------------------ crypt: halls behind halls

        private void BuildCrypt()
        {
            Add(0f, (x, y) =>
            {
                float t = Math.Clamp(y / (float)H, 0f, 1f);
                var c = Lerp(new Color(12, 22, 22), new Color(34, 58, 50), t);
                float d = MathF.Sqrt((x - 320) * (x - 320) * 0.35f + (y - 230) * (y - 230));
                return Lerp(c, new Color(66, 104, 78), (170 - d) / 170f * 0.5f); // a sick light at the end of the halls
            });
            Light(320, 230, 0f, 180, new Vector3(0.16f, 0.27f, 0.2f)); // the sick light at the end of the halls
            Add(1f, (x, y) => Arcade(x, y, 54, 15, 120, new Color(25, 40, 37), new Color(31, 49, 44), false));
            Add(1.5f, Mist(new Color(70, 110, 86), 250, 60, 0.4f), drift: 0.9f);
            Add(3f, (x, y) => Arcade(x + 20, y, 106, 32, 84, new Color(19, 29, 28), new Color(26, 38, 35), true));
            Add(3.5f, Mist(new Color(52, 86, 68), 300, 44, 0.42f), drift: -1.3f);
            // Nearest hall: huge pillars, chains, a few candles
            Add(6.5f, (x, y) =>
            {
                int px = Mod(x + 84, 236) - 118; int ax = Math.Abs(px);
                bool pillar = ax < 15 || ax < 22 && (y < 34 || y > H - 50) || ax < 19 && (y < 42 || y > H - 56);
                float vault = 8 + MathF.Pow(ax / 118f, 0.5f) * -20f + 12f;
                if (pillar || y < vault)
                {
                    var c = Lerp(new Color(16, 23, 22), new Color(9, 13, 13), ax / 20f);
                    if (px == -14 || px == -13) c = new Color(30, 46, 40); // light catching the edge
                    if (Mod(y, 24) == 0 || Mod(y, 24) < 12 && px == 3 || Mod(y, 24) >= 12 && px == -5) c = new Color(8, 11, 11);
                    return c;
                }
                // candle clusters on iron brackets
                int cx = px + 24; int cy = y - 206;
                if (cx >= -3 && cx <= 3 && cy >= 0 && cy < 2) return new Color(10, 13, 13);
                if ((cx == -2 || cx == 1) && cy < 0 && cy > -5) return new Color(120, 132, 104);
                if ((cx == -2 || cx == 1) && cy <= -5 && cy > -8) return new Color(196, 240, 160);
                float gd = MathF.Sqrt(cx * cx + (cy + 6) * (cy + 6));
                if (gd < 34) return Veil(new Color(104, 170, 104), (34 - gd) / 34f * 0.3f);
                // hanging chains
                int ch = Mod(x + 30, 148);
                int len = 70 + (int)(Hash((x + 30 - ch) / 148, 8) * 80);
                if (ch < 3 && y < len && (Mod(y, 6) < 4 ? ch != 1 || Mod(y, 6) == 0 : ch == 1)) return new Color(11, 15, 15);
                return Color.Transparent;
            });
            // the candles' light (they sit every 236 px, flames at y ~199)
            for (int cx = 10 - 236; cx < W + MarginX + 236; cx += 236)
                Light(cx, 199, 6.5f, 60, new Vector3(0.64f, 0.85f, 0.55f), flicker: 0.15f, always: true);
            Add(7f, Mist(new Color(44, 72, 56), H - 28, 36, 0.48f), drift: 1.8f);
            Add(0f, (x, y) =>
            {
                // rubble, skulls and roots over the floor strip
                float up = H - y, pile = 4 + MathF.Max(0f, MathF.Sin(x * 0.027f + 2f) * 9f) + Hash(x / 5, 3) * 5f;
                return up < pile ? Lerp(new Color(5, 8, 8), new Color(13, 18, 16), up > pile - 1.5f ? 1f : 0f) : Color.Transparent;
            }, front: true);
        }

        /// <summary>A wall of pointed arches you can see through; big ones carry coffin niches.</summary>
        private static Color Arcade(int x, int y, int step, int half, int top, Color dark, Color light, bool niches)
        {
            int ax = Mod(x, step) - step / 2; int dx = Math.Abs(ax);
            float arch = top + half * 1.5f * MathF.Pow(dx / (float)half, 2f);
            if (dx < half && y > arch) return Color.Transparent;
            var c = Lerp(dark, light, Hash(x / 6, y / 5) * 0.6f + (y - top) / 500f);
            if (dx == half && y > top + half * 1.5f || dx < half && y > arch - 2) c = Lerp(light, new Color(70, 100, 82), 0.35f); // lit rim
            if (Mod(y, 12) == 0) c = Lerp(c, new Color(8, 12, 12), 0.35f);
            if (niches && dx > half + 4 && y > 136)
            {
                // burial niches with round tops: a skull and long bones on a shelf, every few left empty
                int nx = ax < 0 ? ax + step / 2 : ax - step / 2; // -n..n around the wall's middle
                int ny = Mod(y - 136, 48), room = step / 2 - half - 5, id = (y - 136) / 48 * 7 + (x + step * 8) / step;
                if (ny > 6 + nx * nx / 30 && ny < 30) c = Lerp(new Color(7, 11, 11), new Color(14, 21, 19), (ny - 6) / 24f);
                if (ny == 30) c = new Color(46, 60, 52);
                if (Hash(id, 5) > 0.3f)
                {
                    int sx = nx + room - 7, sy = ny - 23; // skull, 7 x 7
                    var bone = new Color(74, 84, 70);
                    if (sx >= 0 && sx < 7 && sy >= 0 && sy < 5 && !((sx == 0 || sx == 6) && (sy == 0 || sy == 4))) c = (sy is 2 or 3) && (sx is 1 or 2 or 4 or 5) ? new Color(12, 16, 15) : bone;
                    if ((sy is 5 or 6) && sx >= 1 && sx <= 5 && (sy == 5 || sx % 2 == 1)) c = bone;
                    if ((ny == 28 || ny == 25 && Hash(id, 9) > 0.5f) && nx > -room + 18 && nx < room - 3) c = new Color(58, 67, 57);  // long bones
                    if ((ny is 27 or 29) && (nx == -room + 18 || nx == room - 4)) c = new Color(58, 67, 57);
                }
            }
            return c;
        }

        public void Dispose()
        {
            foreach (var t in owned) t.Dispose();
            owned.Clear();
        }
    }
}
