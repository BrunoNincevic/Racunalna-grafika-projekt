using System;
using System.Collections.Generic;
using Stride.Core.Mathematics;
using Stride.Graphics;
using SoulRelease.Upgrades;

namespace SoulRelease.Presentation
{
    /// <summary>The pick-1-of-3 boon screen, painted in code. Three designs to choose from: relic, lantern, window.</summary>
    public sealed class BoonScreen : IDisposable
    {
        private const int W = PixelRenderer.Width, H = PixelRenderer.Height;
        private static readonly Color Gold = new(226, 188, 112), GoldLight = new(255, 232, 170), GoldDark = new(120, 84, 44), Bone = new(206, 192, 168), Dim = new(128, 114, 104), Rare = new(178, 136, 222);

        private readonly GraphicsDevice device;
        private readonly Dictionary<string, Texture> made = new();

        public BoonScreen(GraphicsDevice device) => this.device = device;

        public void Draw(PixelRenderer r, string style, IReadOnlyList<UpgradeData> offer, int selected, float time, Func<string, int> owned, string hint)
        {
            r.FillRect(0, 0, W, H, new Color(0, 0, 0, 165));
            // a dark vignette, so the eye goes to the middle
            r.Draw(Get("vignette", W, H, (x, y) => { float dx = (x - W / 2f) / (W / 2f), dy = (y - H / 2f) / (H / 2f); return Veil(new Color(4, 3, 8), Step((dx * dx + dy * dy - 0.35f) * 0.7f, 10)); }), 0, 0, Color.White);
            if (style == "lantern") Lanterns(r, offer, selected, time, owned);
            else if (style == "window") Windows(r, offer, selected, time, owned);
            else Relics(r, offer, selected, time, owned);
            Centre(r, hint, W / 2f, H - 18, Dim, 1);
        }

        // ------------------------------------------------------------------ 1: relic cards

        private void Relics(PixelRenderer r, IReadOnlyList<UpgradeData> offer, int selected, float time, Func<string, int> owned)
        {
            Title(r, "CHOOSE A BOON", 30);
            const int w = 152, h = 206, gap = 20;
            float x0 = (W - (offer.Count * w + (offer.Count - 1) * gap)) / 2f;
            for (int i = 0; i < offer.Count; i++)
            {
                var u = offer[i]; bool sel = i == selected, rare = u.Rarity == "rare";
                float x = x0 + i * (w + gap), y = 76 - (sel ? 6 : 0), cx = x + w / 2f;
                if (sel) Glow(r, cx, y + h / 2f, 170, new Color(255, 176, 84), 0.42f + 0.06f * MathF.Sin(time * 3f));
                r.Draw(Get($"card{sel}{rare}", w, h, (px, py) => RelicCard(px, py, w, h, sel, rare)), x, y, Color.White);
                Glow(r, cx, y + 50, 46, rare ? new Color(160, 110, 220) : new Color(255, 170, 80), sel ? 0.75f : 0.3f);
                Icon(r, u.Id, cx - 24, y + 26 + (sel ? MathF.Round(MathF.Sin(time * 2.4f) * 2f) : 0), 3, sel ? 1f : 0.72f);
                float ty = y + 98;
                foreach (var line in PixelRenderer.Wrap(u.Name, 17)) { Centre(r, line, cx, ty, sel ? GoldLight : rare ? Rare : Gold, 2); ty += 13; }
                r.Draw(Get("divider", 110, 7, (px, py) => Divider(px, py, 110)), cx - 55, y + 127, Color.White);
                ty = y + 140;
                foreach (var line in PixelRenderer.Wrap(u.Description, 17)) { Centre(r, line, cx, ty, sel ? Bone : Dim, 2); ty += 12; }
                int have = owned(u.Id);
                for (int k = 0; k < have; k++) Gem(r, cx - (have - 1) * 5 + k * 10, y + h - 7);
                if (sel) Embers(r, x, y + h - 10, w, time, new Color(255, 190, 96));
            }
        }

        private static Color RelicCard(int x, int y, int w, int h, bool sel, bool rare)
        {
            // corners bitten out by a circle
            float qx = MathF.Min(x, w - 1 - x), qy = MathF.Min(y, h - 1 - y), c = MathF.Sqrt(qx * qx + qy * qy), edge = MathF.Min(MathF.Min(qx, qy), c - 9f);
            if (edge < 0f) return Color.Transparent;
            var light = sel ? GoldLight : rare ? new Color(176, 140, 200) : new Color(168, 132, 80);
            var mid = sel ? Gold : rare ? new Color(120, 88, 150) : new Color(118, 88, 54);
            bool lit = x + y < (w + h) / 2;
            if (edge < 1f) return new Color(10, 7, 10);
            if (edge < 2f) return lit ? light : mid;
            if (edge < 3f) return lit ? mid : Mul(mid, 0.6f);
            if (edge < 4f) return new Color(12, 9, 12);
            if (edge >= 6f && edge < 7f) return Mul(mid, 0.55f);
            // niche with a round top
            float dx = MathF.Abs(x - w / 2f + 0.5f), top = 50 - MathF.Sqrt(MathF.Max(0f, 37 * 37 - dx * dx));
            float n = dx > 37 || y > 88 ? -MathF.Max(dx - 37, y - 88) : MathF.Min(MathF.Min(37 - dx, 88 - y), y - top);
            if (n >= 0f && n < 1f) return mid;
            if (n >= 1f && n < 2f) return Mul(mid, 0.5f);
            if (n >= 2f) return Lerp(new Color(10, 8, 14), new Color(34, 24, 28), y / 90f);
            float grain = Hash(x / 2, y / 2) * 0.12f + Hash(x, y) * 0.08f;
            var body = Lerp(sel ? new Color(52, 36, 34) : new Color(34, 27, 32), new Color(16, 12, 18), y / (float)h + grain - 0.1f);
            return body;
        }

        // ------------------------------------------------------------------ 2: soul lanterns

        private void Lanterns(PixelRenderer r, IReadOnlyList<UpgradeData> offer, int selected, float time, Func<string, int> owned)
        {
            const int w = 92, h = 124; const float step = 186;
            r.FillRect(90, 31, W - 180, 5, new Color(10, 8, 12)); r.FillRect(91, 32, W - 182, 3, new Color(62, 50, 46)); r.FillRect(91, 32, W - 182, 1, new Color(112, 88, 64)); // iron rail
            for (int i = 0; i < offer.Count; i++)
            {
                var u = offer[i]; bool sel = i == selected, rare = u.Rarity == "rare";
                float cx = W / 2f + (i - (offer.Count - 1) / 2f) * step + MathF.Round(MathF.Sin(time * 1.1f + i * 1.9f) * 1.5f), y = sel ? 80 : 68, cy = y + 66;
                for (float c = y - 6; c > 34; c -= 8) // chain
                {
                    r.FillRect(cx - 2, c, 4, 6, new Color(52, 42, 40)); r.FillRect(cx - 1, c + 1, 2, 4, new Color(14, 11, 16)); r.FillRect(cx - 1, c - 2, 2, 4, new Color(92, 74, 58));
                }
                var flame = sel ? new Color(255, 178, 84) : rare ? new Color(150, 104, 214) : new Color(84, 130, 170);
                Glow(r, cx, cy, sel ? 150 : 84, flame, sel ? 0.5f + 0.07f * MathF.Sin(time * 5f) * MathF.Sin(time * 3.1f) : 0.3f);
                Glow(r, cx, cy, 44, flame, sel ? 0.9f : 0.45f);
                Icon(r, u.Id, cx - 24, cy - 24 + MathF.Round(MathF.Sin(time * 2f + i) * 2f), 3, sel ? 1f : 0.7f);
                r.Draw(Get($"lantern{sel}", w, h, (px, py) => Lantern(px, py, w, sel)), cx - w / 2f, y, Color.White);
                float ty = y + h + 10;
                foreach (var line in PixelRenderer.Wrap(u.Name, 20)) { Centre(r, line, cx, ty, sel ? GoldLight : rare ? Rare : Dim, 2); ty += 13; }
                int have = owned(u.Id);
                for (int k = 0; k < have; k++) Gem(r, cx - (have - 1) * 5 + k * 10, ty + 3);
                if (sel) Embers(r, cx - 34, y + h - 6, 68, time, new Color(255, 200, 110));
            }
            // what the lit lantern does, on one plaque
            const int pw = 400, ph = 56; float px0 = (W - pw) / 2f, py0 = 266;
            r.Draw(Get("plaque", pw, ph, (x, y) => Plaque(x, y, pw, ph)), px0, py0, Color.White);
            var lines = PixelRenderer.Wrap(offer[selected].Description, 44);
            float ly = py0 + ph / 2f - lines.Count * 7 + 2;
            foreach (var line in lines) { Centre(r, line, W / 2f, ly, Bone, 2); ly += 14; }
            Title(r, "CHOOSE A BOON", 12, 2);
        }

        private static Color Lantern(int x, int y, int w, bool sel)
        {
            float dx = MathF.Abs(x - w / 2f + 0.5f);
            var metal = sel ? new Color(206, 160, 86) : new Color(92, 78, 66);
            Color M(float shade) => Mul(metal, shade * (x < w / 2 ? 1f : 0.7f));
            if (y < 8) { float ring = MathF.Sqrt(dx * dx + (y - 4) * (y - 4)); return ring is < 4.6f and > 2.2f ? M(1f) : Color.Transparent; }
            if (y < 26) { float half = 6 + (y - 8) * (y - 8) * 0.105f; return dx < half ? (dx > half - 2 || y == 8 ? M(1.1f) : M(0.45f + (y - 8) * 0.012f)) : Color.Transparent; } // roof
            if (y < 31) return dx < 43 ? (y == 26 ? M(1.25f) : y == 30 ? M(0.4f) : M(0.8f)) : Color.Transparent;
            if (y < 104)
            {
                if (dx < 40 && dx >= 36) return dx >= 39 ? M(0.45f) : dx < 37 ? M(0.4f) : M(0.95f); // outer bars
                float t = (y - 31) / 73f, curve = 36 - 8 * MathF.Sin(t * MathF.PI);
                if (dx < 36 && MathF.Abs(dx - curve) < 1.1f) return M(0.7f); // bent inner bars
                if (dx < 36 && dx > 28 && (y < 31 + (dx - 28) || y > 104 - (dx - 28))) return M(0.6f); // corner leaves
                if (dx < 36) return new Color(0, 0, 0, 34); // sooty glass
                return Color.Transparent;
            }
            if (y < 110) return dx < 43 ? (y == 104 ? M(1.25f) : y == 109 ? M(0.4f) : M(0.8f)) : Color.Transparent;
            { float half = 34 - (y - 110) * 2.4f; return dx < half ? (dx > half - 2.5f ? M(1f) : M(0.4f)) : Color.Transparent; } // base, down to a point
        }

        private static Color Plaque(int x, int y, int w, int h)
        {
            float qx = MathF.Min(x, w - 1 - x), qy = MathF.Min(y, h - 1 - y), e = MathF.Min(qy, qx + qy * 0.0f - MathF.Abs(qy - h / 2f) * 0f);
            e = MathF.Min(qy, qx - (h / 2f - qy) * 0.35f); // slanted ends
            if (e < 0f) return Color.Transparent;
            if (e < 1f) return new Color(10, 7, 10);
            if (e < 2f) return y < h / 2 ? Gold : GoldDark;
            if (e >= 4f && e < 5f) return Mul(GoldDark, 0.7f);
            return Lerp(new Color(34, 26, 30), new Color(18, 13, 20), y / (float)h + Hash(x / 2, y / 2) * 0.2f - 0.1f);
        }

        // ------------------------------------------------------------------ 3: cathedral windows

        private void Windows(PixelRenderer r, IReadOnlyList<UpgradeData> offer, int selected, float time, Func<string, int> owned)
        {
            Title(r, "CHOOSE A BOON", 14, 2);
            const int w = 124, h = 184; const float step = 188;
            for (int i = 0; i < offer.Count; i++)
            {
                var u = offer[i]; bool sel = i == selected, rare = u.Rarity == "rare";
                float cx = W / 2f + (i - (offer.Count - 1) / 2f) * step, x = cx - w / 2f, y = 36;
                int hue = rare ? 1 : i == 0 ? 0 : 2;
                if (sel) Glow(r, cx, y + 92, 160, new Color(255, 178, 92), 0.45f + 0.05f * MathF.Sin(time * 2.5f));
                r.Draw(Get($"window{sel}{hue}", w, h, (px, py) => Window(px, py, w, h, sel, hue)), x, y, Color.White);
                Glow(r, cx, y + 92, 40, sel ? new Color(255, 206, 130) : new Color(110, 100, 120), sel ? 0.6f : 0.25f);
                Icon(r, u.Id, cx - 24, y + 68, 3, sel ? 1f : 0.62f);
                if (sel) // light falling through the glass onto the words
                    r.Draw(Get("beam", 188, 130, (px, py) => { float half = 52 + py * 0.3f, d = MathF.Abs(px - 94); return d > half ? Color.Transparent : Veil(new Color(255, 190, 104), Step((1f - py / 130f) * 0.26f * MathF.Min(1f, (half - d) / 14f), 24)); }), cx - 94, y + h - 4, Color.White);
                float ty = y + h + 10;
                foreach (var line in PixelRenderer.Wrap(u.Name, 21)) { Centre(r, line, cx, ty, sel ? GoldLight : rare ? Rare : Dim, 2); ty += 13; }
                r.Draw(Get("divider", 110, 7, (px, py) => Divider(px, py, 110)), cx - 55, ty + 1, sel ? Color.White : new Color(110, 110, 110, 110));
                ty += 14;
                foreach (var line in PixelRenderer.Wrap(u.Description, 21)) { Centre(r, line, cx, ty, sel ? Bone : new Color(98, 88, 84), 2); ty += 12; }
                int have = owned(u.Id);
                for (int k = 0; k < have; k++) Gem(r, cx - (have - 1) * 5 + k * 10, y + h - 10);
                if (sel) Embers(r, x + 10, y + h, w - 20, time, new Color(255, 214, 140)); // dust in the light
            }
        }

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
            for (int i = 0; i < 16; i++)
            {
                float life = (time * (0.16f + Hash(i, 3) * 0.16f) + Hash(i, 9)) % 1f, a = MathF.Sin(life * MathF.PI);
                float px = x + Hash(i, 5) * w + MathF.Sin(time * 1.6f + i) * 4f, py = y - life * (90 + Hash(i, 7) * 90);
                r.FillRect(px, py, i % 4 == 0 ? 2 : 1, i % 4 == 0 ? 2 : 1, Veil(c, a * 0.9f));
            }
        }

        private static void Gem(PixelRenderer r, float cx, float cy)
        {
            r.FillRect(cx - 1, cy - 3, 2, 6, Gold); r.FillRect(cx - 3, cy - 1, 6, 2, Gold); r.FillRect(cx - 2, cy - 2, 4, 4, Gold); r.FillRect(cx - 1, cy - 1, 1, 1, GoldLight);
        }

        private void Icon(PixelRenderer r, string id, float x, float y, int size, float bright)
        {
            if (!Icons.TryGetValue(id, out var rows)) rows = Icons["restless_soul"];
            var tex = Get("icon" + id, 18, 18, (px, py) =>
            {
                char At(int ax, int ay) => ay >= 0 && ay < rows.Length && ax >= 0 && ax < rows[ay].Length ? rows[ay][ax] : '.';
                char c = At(px - 1, py - 1);
                if (c != '.') return Paint[c];
                return At(px, py - 1) != '.' || At(px - 2, py - 1) != '.' || At(px - 1, py) != '.' || At(px - 1, py - 2) != '.' ? new Color(8, 5, 10) : Color.Transparent; // outline
            });
            byte b = (byte)(255 * bright);
            r.DrawStretched(tex, x - size, y - size, 18 * size, 18 * size, new Color(b, b, b, (byte)255));
        }

        private static readonly Dictionary<char, Color> Paint = new()
        {
            ['W'] = new(246, 240, 226), ['w'] = new(182, 180, 190), ['s'] = new(104, 100, 120), ['G'] = new(255, 220, 138), ['g'] = new(206, 150, 74), ['d'] = new(122, 78, 44),
            ['R'] = new(206, 50, 52), ['r'] = new(128, 26, 42), ['P'] = new(255, 158, 138), ['B'] = new(132, 202, 240), ['b'] = new(66, 112, 182), ['k'] = new(40, 24, 34),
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
