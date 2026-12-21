using System;
using System.Collections.Generic;
using Stride.Core.Mathematics;
using Stride.Graphics;
using SoulRelease.Upgrades;

namespace SoulRelease.Presentation
{
    /// <summary>The pick-1-of-3 boon screen: stained glass windows, painted in code. The chosen one lights up and shines on its words.</summary>
    public sealed class BoonScreen : IDisposable
    {
        private const int W = PixelRenderer.Width, H = PixelRenderer.Height;
        private static readonly Color Gold = new(226, 188, 112), GoldLight = new(255, 232, 170), GoldDark = new(120, 84, 44), Bone = new(206, 192, 168), Dim = new(128, 114, 104), Rare = new(178, 136, 222);

        private readonly GraphicsDevice device;
        private readonly Dictionary<string, Texture> made = new();

        public BoonScreen(GraphicsDevice device) => this.device = device;

        private readonly float[] lit = new float[8]; // 0 dark .. 1 glowing, per window

        /// <summary>Call when a new offer opens.</summary>
        public void Open() => Array.Clear(lit);

        /// <param name="time">Seconds since the offer opened (the windows rise in during the first half second).</param>
        /// <param name="taking">-1 while choosing; 0..1 while the picked window flares up and the rest go out.</param>
        public void Draw(PixelRenderer r, IReadOnlyList<UpgradeData> offer, int selected, float time, float dt, float taking, Func<string, int> owned, string hint)
        {
            float open = Math.Clamp(time / 0.35f, 0f, 1f), t = Math.Max(0f, taking);
            r.FillRect(0, 0, W, H, new Color((byte)0, (byte)0, (byte)0, (byte)(165 * open * (1f - t * 0.6f))));
            // a dark vignette, so the eye goes to the middle
            r.Draw(Get("vignette", W, H, (x, y) => { float dx = (x - W / 2f) / (W / 2f), dy = (y - H / 2f) / (H / 2f); return Veil(new Color(4, 3, 8), Step((dx * dx + dy * dy - 0.35f) * 0.7f, 10)); }), 0, 0, Fade(open * (1f - t)));
            for (int i = 0; i < offer.Count; i++) lit[i] += ((i == selected ? 1f : 0f) - lit[i]) * (1f - MathF.Exp(-dt * 12f));
            if (taking < 0f) Title(r, "CHOOSE A BOON", 14, 2);
            Windows(r, offer, selected, time, taking, owned);
            if (taking < 0f) Centre(r, hint, W / 2f, H - 18, Dim, 1);
        }

        /// <summary>The boons of this run as small icons in the top right corner, with a number when taken more than once.</summary>
        public void DrawOwned(PixelRenderer r, IEnumerable<(string Id, int Count)> owned)
        {
            const int perRow = 7, step = 20;
            int i = 0;
            foreach (var (id, count) in owned)
            {
                float x = W - 22 - 18 - i % perRow * step, y = 22 + i / perRow * step;
                r.FillRect(x, y, 18, 18, new Color((byte)6, (byte)4, (byte)10, (byte)120));
                Icon(r, id, x + 1, y + 1, 1, 0.9f, 0.9f);
                if (count > 1)
                {
                    r.FillRect(x + 13, y + 11, 5, 7, new Color((byte)6, (byte)4, (byte)10, (byte)230));
                    r.Text(count.ToString(), x + 14, y + 12, GoldLight);
                }
                i++;
            }
        }

        // ------------------------------------------------------------------ the windows

        private void Windows(PixelRenderer r, IReadOnlyList<UpgradeData> offer, int selected, float time, float taking, Func<string, int> owned)
        {
            const int w = 124, h = 184; const float step = 188;
            for (int i = 0; i < offer.Count; i++)
            {
                var u = offer[i]; bool sel = i == selected, rare = u.Rarity == "rare";
                // each window rises in a little after the one before it
                float rise = Math.Clamp((time - i * 0.07f) / 0.3f, 0f, 1f); rise = 1f - (1f - rise) * (1f - rise);
                float a = rise * (taking < 0f ? 1f : sel ? 1f - MathF.Max(0f, taking - 0.5f) * 2f : 1f - MathF.Min(1f, taking * 2.5f));
                if (a <= 0.01f) continue;
                float l = lit[i] * a, flare = sel && taking >= 0f ? MathF.Sin(MathF.Min(1f, taking * 1.2f) * MathF.PI) : 0f;
                float cx = W / 2f + (i - (offer.Count - 1) / 2f) * step, x = cx - w / 2f, y = 36 + (1f - rise) * 14f;
                int hue = rare ? 1 : Hue(u.Id);
                if (l > 0.02f) Glow(r, cx, y + 92, 160, new Color(255, 178, 92), MathF.Min(1f, l * (0.45f + 0.05f * MathF.Sin(time * 2.5f)) + flare * 0.5f));
                r.Draw(Get($"window{false}{hue}", w, h, (px, py) => Window(px, py, w, h, false, hue)), x, y, Fade(a));
                if (l > 0.02f) r.Draw(Get($"window{true}{hue}", w, h, (px, py) => Window(px, py, w, h, true, hue)), x, y, Fade(l));
                Glow(r, cx, y + 92, 40, Lerp(new Color(110, 100, 120), new Color(255, 206, 130), lit[i]), a * (0.25f + 0.35f * lit[i]));
                Icon(r, u.Id, cx - 24, y + 68, 3, 0.62f + 0.38f * lit[i], a);
                if (flare > 0f) { Glow(r, cx, y + 92, 160, new Color(255, 232, 180), flare); Glow(r, cx, y + 92, 40, new Color(255, 244, 214), flare); }
                if (l > 0.02f) // light falling through the glass onto the words
                    r.Draw(Get("beam", 188, 130, (px, py) => { float half = 52 + py * 0.3f, d = MathF.Abs(px - 94); return d > half ? Color.Transparent : Veil(new Color(255, 190, 104), Step((1f - py / 130f) * 0.26f * MathF.Min(1f, (half - d) / 14f), 24)); }), cx - 94, y + h - 4, Fade(l));
                if (taking < 0f && rise > 0.6f || sel && taking >= 0f && taking < 0.6f)
                {
                    float ty = y + h + 10;
                    foreach (var line in PixelRenderer.Wrap(u.Name, 21)) { Centre(r, line, cx, ty, sel ? GoldLight : rare ? Rare : Bone, 2); ty += 13; }
                    r.Draw(Get("divider", 110, 7, (px, py) => Divider(px, py, 110)), cx - 55, ty + 1, sel ? Color.White : Fade(0.45f));
                    ty += 14;
                    foreach (var line in PixelRenderer.Wrap(u.DescriptionFor(owned(u.Id)), 21)) { Centre(r, line, cx, ty, sel ? Bone : Dim, 2); ty += 12; }
                    int have = owned(u.Id); // a gem for each one already taken
                    for (int k = 0; k < have; k++) Gem(r, cx - (have - 1) * 5 + k * 10, y + h - 10);
                }
                if (sel && a > 0.5f) Embers(r, x + 10, y + h, w - 20, time, new Color(255, 214, 140)); // dust in the light
            }
        }

        /// <summary>Glass colour by what a boon is about: 0 red = blade, 2 blue = soul, 3 green = body and movement (1 violet = rare).</summary>
        private static int Hue(string id) => id switch
        {
            "whetted_edge" or "executioner" or "heavy_hand" or "quick_hands" or "reaping_step" => 0,
            "lingering_soul" or "restless_soul" or "binding_light" => 2,
            _ => 3,
        };

        private static Color Fade(float a) { byte b = (byte)(255 * Math.Clamp(a, 0f, 1f)); return new Color(b, b, b, b); }

        private static Color Window(int x, int y, int w, int h, bool sel, int hue)
        {
            // pointed arch: two circles leaning on each other
            float mid = w / 2f - 0.5f, dx = MathF.Abs(x - mid), spring = 82, rad = w * 0.68f;
            float off = rad - w / 2f, dist = y >= spring ? w / 2f - dx : rad - MathF.Sqrt((dx + off) * (dx + off) + (y - spring) * (y - spring));
            float e = MathF.Min(dist, h - 1 - y);
            if (e < 0f) return Color.Transparent;
            var stone = sel ? new Color(134, 108, 82) : new Color(70, 62, 70);
            if (e < 1f) return new Color(9, 7, 11);
            if (e < 8f) return Mul(stone, (e < 2f ? 1.25f : e > 6f ? 0.45f : 0.75f + Hash(x / 3, y / 3) * 0.2f) * (Mod(y, 17) == 0 && e > 2f ? 0.6f : 1f)); // carved frame
            if (e < 9.5f) return new Color(8, 6, 10);
            // the glass: a rose round the icon, rays behind it
            float gx = x - mid, gy = y - 92, d = MathF.Sqrt(gx * gx + gy * gy), a = MathF.Atan2(gy, gx);
            float sect = (a + MathF.PI) / (MathF.PI * 2f) * 12f, fs = MathF.Abs(sect - MathF.Round(sect)) * d * 0.52f;
            var lead = sel ? new Color(44, 28, 20) : new Color(12, 10, 15);
            if (MathF.Abs(d - 31) < 1.2f || MathF.Abs(d - 46) < 1.1f || d > 31 && fs < 0.9f) return MathF.Abs(d - 31) < 1.2f && sel ? Gold : lead;
            if (d > 46 && MathF.Abs((d - 46) % 21 - 20) < 0.9f) return lead;
            int cell = (int)sect % 12, ringNo = d < 31 ? 0 : d < 46 ? 1 : 2 + (int)((d - 46) / 21);
            Color[] glass = hue == 1 ? new[] { new Color(126, 74, 170), new Color(86, 56, 140), new Color(176, 92, 140), new Color(206, 150, 90) }
                : hue == 2 ? new[] { new Color(52, 96, 134), new Color(70, 130, 140), new Color(38, 66, 112), new Color(206, 160, 90) }
                : hue == 3 ? new[] { new Color(58, 104, 58), new Color(126, 138, 62), new Color(34, 74, 62), new Color(214, 168, 88) }
                : new[] { new Color(156, 52, 44), new Color(190, 104, 48), new Color(112, 36, 50), new Color(222, 170, 88) };
            var c = ringNo == 0 ? Lerp(new Color(40, 28, 34), new Color(16, 12, 20), d / 31f) : ringNo == 1 ? (cell % 2 == 0 ? glass[3] : glass[0]) : glass[(cell * 5 + ringNo * 3 + (int)(Hash(cell, ringNo) * 3)) % 3];
            float bright = (sel ? 1.1f : 0.36f) * (0.82f + Hash(x / 2 + cell * 9, y / 3) * 0.25f) * (ringNo == 0 ? 0.9f : 1.15f - d / 170f);
            return Mul(c, bright);
        }

        // ------------------------------------------------------------------ shared pieces

        private void Title(PixelRenderer r, string text, float y, int size = 3)
        {
            Centre(r, text, W / 2f, y, Gold, size);
            float half = PixelRenderer.TextWidth(text, size) / 2f + 14;
            var line = Get("titleline", 90, 7, (x, py) => { int d = Math.Abs(py - 3); if (x < 7) return Math.Abs(x - 3) + d <= 3 ? (d + Math.Abs(x - 3) < 2 ? GoldLight : GoldDark) : Color.Transparent; return d == 0 ? Veil(Gold, Step(1f - x / 90f, 10)) : Color.Transparent; });
            var left = Get("titlelineL", 90, 7, (x, py) => { x = 89 - x; int d = Math.Abs(py - 3); if (x < 7) return Math.Abs(x - 3) + d <= 3 ? (d + Math.Abs(x - 3) < 2 ? GoldLight : GoldDark) : Color.Transparent; return d == 0 ? Veil(Gold, Step(1f - x / 90f, 10)) : Color.Transparent; });
            float my = y + size * 5 / 2f - 3;
            r.Draw(line, W / 2f + half, my, Color.White); r.Draw(left, W / 2f - half - 90, my, Color.White);
        }

        private static Color Divider(int x, int y, int w)
        {
            int dx = Math.Abs(x - w / 2), dy = Math.Abs(y - 3);
            if (dx + dy <= 3) return dx + dy < 2 ? GoldLight : GoldDark;
            return dy == 0 && dx > 5 ? Veil(Gold, Step(1f - dx / (w / 2f), 8)) : Color.Transparent;
        }

        private static void Centre(PixelRenderer r, string text, float cx, float y, Color c, int size)
        {
            float x = MathF.Round(cx - PixelRenderer.TextWidth(text, size) / 2f);
            r.Text(text, x + MathF.Min(size, 2) * 0.5f + 0.5f, y + MathF.Min(size, 2) * 0.5f + 0.5f, new Color(4, 3, 6, 220), size);
            r.Text(text, x, y, c, size);
        }

        private void Glow(PixelRenderer r, float cx, float cy, int radius, Color c, float strength)
        {
            var tex = Get($"glow{radius}", radius * 2, radius * 2, (x, y) =>
            {
                float d = MathF.Sqrt((x - radius + 0.5f) * (x - radius + 0.5f) + (y - radius + 0.5f) * (y - radius + 0.5f)) / radius;
                return d >= 1f ? Color.Transparent : Veil(Color.White, Step((1f - d) * (1f - d), radius > 100 ? 48 : 16));
            });
            // light adds up: colour without covering what is behind much
            r.Draw(tex, cx - radius, cy - radius, new Color((byte)(c.R * strength), (byte)(c.G * strength), (byte)(c.B * strength), (byte)(90 * strength)));
        }

        private static void Embers(PixelRenderer r, float x, float y, float w, float time, Color c)
        {
            r.BeginSmooth();
            for (int i = 0; i < 16; i++)
            {
                float life = (time * (0.16f + Hash(i, 3) * 0.16f) + Hash(i, 9)) % 1f, a = MathF.Sin(life * MathF.PI);
                float px = x + Hash(i, 5) * w + MathF.Sin(time * 1.6f + i) * 4f, py = y - life * (90 + Hash(i, 7) * 90);
                float size = i % 4 == 0 ? 2.4f : 1.5f;
                r.DrawShape(Shape.Dot, new Vector2(px, py), size, size, 0f, Veil(c, a * 0.9f));
            }
            r.EndSmooth();
        }

        private static void Gem(PixelRenderer r, float cx, float cy)
        {
            r.FillRect(cx - 1, cy - 3, 2, 6, Gold); r.FillRect(cx - 3, cy - 1, 6, 2, Gold); r.FillRect(cx - 2, cy - 2, 4, 4, Gold); r.FillRect(cx - 1, cy - 1, 1, 1, GoldLight);
        }

        private void Icon(PixelRenderer r, string id, float x, float y, int size, float bright, float alpha)
        {
            if (!Icons.TryGetValue(id, out var rows)) rows = Icons["restless_soul"];
            var tex = Get("icon" + id, 18, 18, (px, py) =>
            {
                char At(int ax, int ay) => ay >= 0 && ay < rows.Length && ax >= 0 && ax < rows[ay].Length ? rows[ay][ax] : '.';
                char c = At(px - 1, py - 1);
                if (c != '.') return Paint[c];
                return At(px, py - 1) != '.' || At(px - 2, py - 1) != '.' || At(px - 1, py) != '.' || At(px - 1, py - 2) != '.' ? new Color(8, 5, 10) : Color.Transparent; // outline
            });
            byte b = (byte)(255 * bright * alpha);
            r.DrawStretched(tex, x - size, y - size, 18 * size, 18 * size, new Color(b, b, b, (byte)(255 * alpha)));
        }

        /// <summary>One pixel of a boon's 16x16 icon, without the outline (see-through outside it).</summary>
        public static Color IconPixel(string id, int x, int y)
        {
            var rows = Icons[id];
            return y < 0 || y >= rows.Length || x < 0 || x >= rows[y].Length || rows[y][x] == '.' ? Color.Transparent : Paint[rows[y][x]];
        }

        private static readonly Dictionary<char, Color> Paint = new()
        {
            ['W'] = new(246, 240, 226), ['w'] = new(182, 180, 190), ['s'] = new(104, 100, 120), ['G'] = new(255, 220, 138), ['g'] = new(206, 150, 74), ['d'] = new(122, 78, 44),
            ['R'] = new(206, 50, 52), ['r'] = new(128, 26, 42), ['O'] = new(242, 134, 48), ['o'] = new(158, 84, 48), ['m'] = new(92, 130, 70), ['n'] = new(52, 78, 48), ['P'] = new(255, 158, 138), ['B'] = new(132, 202, 240), ['b'] = new(66, 112, 182), ['k'] = new(40, 24, 34),
        };

        private static readonly Dictionary<string, string[]> Icons = new()
        {
            ["whetted_edge"] = new[]
            {
                ".............WWw", "............WWws", "...........WWws.", "..........WWws..", ".........WWws...", "........WWws....", ".......WWws.....", ".g....WWws......",
                ".Gg..WWws.......", "..GgWWws........", "...GgWs.........", "...dGgg.........", "..drdGgg........", ".drd..dgg.......", "Ggd.............", "gd..............",
            },
            ["hollow_heart"] = new[]
            {
                "................", "...RRR....RRR...", "..RPPRR..RRRRR..", ".RPWPRRGRRRRRRr.", ".RPPRRGGRRRRRRr.", ".RPRRRRGGRRRRRr.", ".RRRRRRRGRRRRrr.", ".RRRRRRGGRRRRrr.",
                "..RRRRRGRRRRrr..", "...RRRRGGRRrr...", "....RRRRGRrr....", ".....RRRGrr.....", "......RRrr......", ".......rr.......",
            },
            ["executioner"] = new[]
            {
                "......wWw.......", "....wWWWWs..g...", "...wWWWWWs.gGd..", "..wWWWWWWsgGd...", "..WWWWWWssGd....", "..WWWWwsgGd.....", "..WWWws.Gdws....", "...Wws.Gd.wWs...",
                "....s.Gd..wWs...", ".....Gd....s....", "....Gd..........", "...Gd...........", "..Rr............", ".Rr.............", "Gd..............", "................",
            },
            ["fleet_foot"] = new[]
            {
                "................", "......gGGGg.....", "W.....odddo.....", "wWW...ooood.....", ".wWWWWooood.....", "..wWWWWoood.....", "WW.wWWWWood.....", ".wWWWWWoood.....",
                "...wWWWoood.....", ".....wWoooood...", "......ooooooodd.", ".....oooooooooo.", ".....ooooooooood", ".....kkkkkkkkkkk", "................", "................",
            },
            ["grave_leap"] = new[]
            {
                ".......G........", "......GGG.......", ".....GGgGG......", "....GGggggG.....", ".......gg.......", ".......gg.......", ".......gg.......", "................",
                ".....wwwww......", "....wWwwwss.....", "....wwskwss.....", "....wskkkss.....", "....wwskwss.....", "....wwskwss.....", "..m.wwwwwss.m...", ".mnmmnnmmnnmnm..",
            },
            ["second_wind"] = new[]
            {
                "................", "......BBBBB.....", "....BBWWWWBb....", "...BWWb..bWBb...", "..BWb......BBb..", "..BB...BBb..BB..", ".BBb..BWWBb.BB..", ".BB...Bb.Bb.BB..",
                ".BB...BBbb..BB..", ".BBb...BBBBBBb..", "..BB....bbbb....", "..bBB........b..", "...bBBb....bBb..", ".....bBBBBBBb...", ".......bbbb.....", "................",
            },
            ["phantom_step"] = new[]
            {
                "................", "...........WWW..", "......BBB..WwW..", "..bbb.BbB..WwW..", "..b.b.BbB..WwW..", "..b.b.BbB..WwWW.", "..b.b.BbBB.WwwWW", "..b.bbBbbBBWwwwW",
                "..b..bBBBBBWWWWW", "..bbbb..........", "................", ".bbb..BBB..WWWW.", "................", "..bb...BB...WW..", "................", "................",
            },
            ["reaping_step"] = new[]
            {
                "................", "....bBBBBBb.....", ".bb.............", ".......bBBBBBb..", "...g............", "...Gg...........", "...GgWWWWWWWw...", "rddGGwWWWWWWWWw.",
                "RddGGwwwwwwwwwww", "...Ggsssssssss..", "...Gg...........", "...g.....R......", ".bBBBb...RR..R..", "..........r.....", "....bbBBBBb.....", "................",
            },
            ["mending_ember"] = new[]
            {
                ".......O........", ".......OO.......", "......OOO..O....", ".....OOGO..OO...", "..O..OGGOO.OO...", "..OO.OGGGOOOO...", ".OOOOGGWGGOOOo..", ".OOGGGWWWGGOOo..",
                ".OOGGWWWWWGGOo..", ".OOGGGWWWGGGOo..", ".oOOGGWWWGGOOo..", "..oOOGGGGGOOo...", "...ooOOOOOoo....", "..ddkkddkkddd...", ".dddddkkdddkkd..", "................",
            },
            ["lingering_soul"] = new[]
            {
                "..GGGGGGGGGGG...", "..dgggggggggd...", "...wBBBBBBBw....", "...wBWWBBBBw....", "...wbBBBBBbw....", "....wbBBBbw.....", ".....wbBbw......", "......wBw.......",
                ".....w.B.w......", "....w..B..w.....", "...w...B...w....", "...w..BBB..w....", "...wbBBWBBbw....", "..GGGGGGGGGGG...", "..dgggggggggd...", "................",
            },
            ["binding_light"] = new[]
            {
                "................", ".sWw...G...wWs..", ".w.sW..G..Ws.w..", ".sw.sw.G.ws.ws..", "..sWw.GGG.wWs...", "....swGWGws.....", "...G.GGWGG.G....", ".GGGGGWWWGGGGG..",
                "...G.GGWGG.G....", "....swGWGws.....", "..sWw.GGG.wWs...", ".sw.sw.G.ws.ws..", ".w.sW..G..Ws.w..", ".sWw...G...wWs..", "................", "................",
            },
            ["heavy_hand"] = new[]
            {
                "................", "....ww.ww.ww....", "...wWwwWwwWwww..", "...wWswWswWsWws.", "...wWswWswWsWws.", "...wWswWswWsWws.", ".wwwwswwswwswws.", "wWWWWWwwwwwwwws.",
                "wWwwwwwswwwwwws.", ".swwwwwswwwwwss.", "..sswwwwwwwwss..", "....swwwwwwss...", "....GGGGGGGGd...", "....gRgRgRggd...", "....GGGGGGGGd...", "................",
            },
            ["quick_hands"] = new[]
            {
                "Ww...........wW.", "wWw.........wWw.", ".wWw.......wWw..", "..wWw.....wWw...", "...wWw...wWw....", "....wWw.wWw.....", ".....wWwWw......", "......wWw.......",
                ".....wWwWw......", ".G..wWw.wWw..G..", ".gGwWw...wWwGg..", "..gGw.....wGg...", "..dgGg...gGgd...", ".rd..g...g..dr..", "Rr...........rR.", "................",
            },
            ["iron_will"] = new[]
            {
                "......GGG.......", ".GGGGGgggGGGGG..", ".GwwwwwGwwwwsd..", ".GwWWWwGwwwssd..", ".GwWWwwGwwwssd..", ".GwWwwGGGwwssd..", ".GGGGGGRGGGGGd..", ".GwwwwGGGwwssd..",
                "..GwwwwGwwssd...", "..GwwwwGwwssd...", "...GwwwGwssd....", "...GwwwGwssd....", "....GwwGssd.....", ".....GwGsd......", "......GGd.......", ".......d........",
            },
            ["restless_soul"] = new[]
            {
                "........B.......", ".......BB.......", "......BBb.......", "......BBBb...b..", ".....BWBBb...b..", "..b.BBWWBBb.Bb..", "..bBBWWWWBb.BB..", "..BBWWWWWBBBBb..",
                "..BBWWWWWWBBb...", "..BBWkWWkWBBb...", "..bBWkWWkWBb....", "..bBBWWWWBBb....", "...bBBBBBBb.....", "....bbBBbb......", "......bb........",
            },
        };

        private Texture Get(string name, int w, int h, Func<int, int, Color> paint)
        {
            if (made.TryGetValue(name, out var t)) return t;
            var px = new Color[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = paint(x, y);
            return made[name] = Texture.New2D(device, w, h, PixelFormat.R8G8B8A8_UNorm, px);
        }

        private static float Hash(int x, int y) { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177; return (h ^ (h >> 16)) / (float)uint.MaxValue; }
        private static int Mod(int a, int m) => ((a % m) + m) % m;
        private static float Step(float v, int steps) => MathF.Floor(Math.Clamp(v, 0f, 1f) * steps + 0.5f) / steps;
        private static Color Lerp(Color a, Color b, float t) => Color.Lerp(a, b, Math.Clamp(t, 0f, 1f));
        private static Color Mul(Color c, float f) => new((byte)Math.Clamp(c.R * f, 0, 255), (byte)Math.Clamp(c.G * f, 0, 255), (byte)Math.Clamp(c.B * f, 0, 255), (byte)255);
        private static Color Veil(Color c, float a) { a = Math.Clamp(a, 0f, 1f); return new Color((byte)(c.R * a), (byte)(c.G * a), (byte)(c.B * a), (byte)(255 * a)); }

        public void Dispose() { foreach (var t in made.Values) t.Dispose(); made.Clear(); }
    }
}
