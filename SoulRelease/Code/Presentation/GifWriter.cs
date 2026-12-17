using System;
using System.Collections.Generic;
using System.IO;
using Stride.Core.Mathematics;
using Stride.Graphics;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// Writes an animated GIF from a folder of numbered PNG frames (used by --rig-video so test videos need no
    /// extra tools). One shared 256-colour palette; each frame only stores the area that changed.
    /// </summary>
    public static class GifWriter
    {
        public static void FromFrames(string folder, string gifPath, int fps, Rectangle crop)
        {
            var files = Directory.GetFiles(folder, "frame_*.png");
            Array.Sort(files, StringComparer.Ordinal);
            var frames = new List<Color[]>();
            int w = crop.Width, h = crop.Height;
            foreach (var f in files) frames.Add(Load(f, crop));

            var palette = BuildPalette(frames);
            var lookup = new byte[32 * 32 * 32];
            var known = new bool[lookup.Length];

            using var fs = File.Create(gifPath);
            using var o = new BinaryWriter(fs);
            o.Write("GIF89a"u8.ToArray());
            o.Write((ushort)w); o.Write((ushort)h);
            o.Write((byte)0xF7); o.Write((byte)0); o.Write((byte)0); // global table, 256 colours
            foreach (var c in palette) { o.Write(c.R); o.Write(c.G); o.Write(c.B); }
            o.Write(new byte[] { 0x21, 0xFF, 11 }); o.Write("NETSCAPE2.0"u8.ToArray()); o.Write(new byte[] { 3, 1, 0, 0, 0 }); // loop forever

            byte[] prev = null;
            double clock = 0;
            for (int i = 0; i < frames.Count; i++)
            {
                var idx = new byte[w * h];
                for (int p = 0; p < idx.Length; p++)
                {
                    var c = frames[i][p];
                    int key = (c.R >> 3) << 10 | (c.G >> 3) << 5 | c.B >> 3;
                    if (!known[key]) { lookup[key] = Nearest(palette, c); known[key] = true; }
                    idx[p] = lookup[key];
                }
                // the changed rectangle
                int x0 = 0, y0 = 0, x1 = w - 1, y1 = h - 1;
                if (prev != null)
                {
                    x0 = w; y0 = h; x1 = -1; y1 = -1;
                    for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (idx[y * w + x] != prev[y * w + x]) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
                    if (x1 < 0) { x0 = y0 = 0; x1 = y1 = 0; }
                }
                // timing in 1/100 s, rounded so the average matches fps
                double next = clock + 100.0 / fps;
                int delay = (int)Math.Round(next) - (int)Math.Round(clock);
                clock = next;
                o.Write(new byte[] { 0x21, 0xF9, 4, 0x04 }); o.Write((ushort)delay); o.Write((byte)0); o.Write((byte)0);
                int rw = x1 - x0 + 1, rh = y1 - y0 + 1;
                o.Write((byte)0x2C); o.Write((ushort)x0); o.Write((ushort)y0); o.Write((ushort)rw); o.Write((ushort)rh); o.Write((byte)0);
                var sub = new byte[rw * rh];
                for (int y = 0; y < rh; y++) Array.Copy(idx, (y0 + y) * w + x0, sub, y * rw, rw);
                Lzw(o, sub);
                prev = idx;
            }
            o.Write((byte)0x3B);
        }

        /// <summary>Puts every Nth frame (cropped) side by side in rows, as a PNG, to look at motion at a glance.</summary>
        public static void ContactSheet(string folder, string pngPath, int first, int step, int count, int perRow, Func<int, Rectangle> cropOf)
        {
            var files = Directory.GetFiles(folder, "frame_*.png");
            var crop = cropOf(first);
            Array.Sort(files, StringComparer.Ordinal);
            int rows = (count + perRow - 1) / perRow;
            int W = crop.Width * perRow, H = crop.Height * rows;
            var sheet = new Color[W * H];
            for (int n = 0; n < count && first + n * step < files.Length; n++)
            {
                var px = Load(files[first + n * step], cropOf(first + n * step));
                int ox = n % perRow * crop.Width, oy = n / perRow * crop.Height;
                for (int y = 0; y < crop.Height; y++) Array.Copy(px, y * crop.Width, sheet, (oy + y) * W + ox, crop.Width);
            }
            using var img = Image.New2D(W, H, 1, PixelFormat.R8G8B8A8_UNorm);
            img.PixelBuffer[0].SetPixels(sheet);
            using var s = File.Create(pngPath);
            img.Save(s, ImageFileType.Png);
        }

        private static Color[] Load(string path, Rectangle crop)
        {
            using var st = File.OpenRead(path);
            using var img = Image.Load(st);
            var buf = img.PixelBuffer[0];
            var px = buf.GetPixels<Color>();
            bool bgra = buf.Format is PixelFormat.B8G8R8A8_UNorm or PixelFormat.B8G8R8A8_UNorm_SRgb;
            var outPx = new Color[crop.Width * crop.Height];
            for (int y = 0; y < crop.Height; y++)
            for (int x = 0; x < crop.Width; x++)
            {
                int sx = Math.Clamp(crop.X + x, 0, buf.Width - 1), sy = Math.Clamp(crop.Y + y, 0, buf.Height - 1);
                var c = px[sy * buf.Width + sx];
                outPx[y * crop.Width + x] = bgra ? new Color(c.B, c.G, c.R, (byte)255) : new Color(c.R, c.G, c.B, (byte)255);
            }
            return outPx;
        }

        /// <summary>Median cut over a sample of all frames.</summary>
        private static Color[] BuildPalette(List<Color[]> frames)
        {
            var counts = new Dictionary<int, int>();
            foreach (var f in frames)
                for (int i = 0; i < f.Length; i += 3)
                {
                    var c = f[i];
                    int key = (c.R >> 2) << 12 | (c.G >> 2) << 6 | c.B >> 2;
                    counts[key] = counts.TryGetValue(key, out int n) ? n + 1 : 1;
                }
            var all = new List<(int r, int g, int b, int n)>();
            foreach (var (k, n) in counts) all.Add(((k >> 12 & 63) * 4 + 2, (k >> 6 & 63) * 4 + 2, (k & 63) * 4 + 2, n));
            var boxes = new List<List<(int r, int g, int b, int n)>> { all };
            while (boxes.Count < 256)
            {
                // split the box with the widest colour range (that has more than one colour)
                int best = -1, bestRange = 0, ch = 0;
                for (int i = 0; i < boxes.Count; i++)
                {
                    if (boxes[i].Count < 2) continue;
                    int rr = Range(boxes[i], 0), gr = Range(boxes[i], 1), br = Range(boxes[i], 2);
                    int m = Math.Max(rr, Math.Max(gr, br));
                    if (m > bestRange) { bestRange = m; best = i; ch = m == rr ? 0 : m == gr ? 1 : 2; }
                }
                if (best < 0) break;
                var box = boxes[best];
                box.Sort((a, b) => Chan(a, ch).CompareTo(Chan(b, ch)));
                long total = 0; foreach (var c in box) total += c.n;
                long acc = 0; int cut = 1;
                for (int i = 0; i < box.Count - 1; i++) { acc += box[i].n; if (acc * 2 >= total) { cut = i + 1; break; } }
                boxes[best] = box.GetRange(0, cut);
                boxes.Add(box.GetRange(cut, box.Count - cut));
            }
            var pal = new Color[256];
            for (int i = 0; i < boxes.Count; i++)
            {
                double r = 0, g = 0, b = 0, n = 0;
                foreach (var c in boxes[i]) { r += c.r * c.n; g += c.g * c.n; b += c.b * c.n; n += c.n; }
                pal[i] = new Color((byte)(r / n), (byte)(g / n), (byte)(b / n), (byte)255);
            }
            return pal;
        }

        private static int Chan((int r, int g, int b, int n) c, int ch) => ch == 0 ? c.r : ch == 1 ? c.g : c.b;

        private static int Range(List<(int r, int g, int b, int n)> box, int ch)
        {
            int lo = 255, hi = 0;
            foreach (var c in box) { int v = Chan(c, ch); lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
            return hi - lo;
        }

        private static byte Nearest(Color[] pal, Color c)
        {
            int best = 0, bestD = int.MaxValue;
            for (int i = 0; i < pal.Length; i++)
            {
                int dr = pal[i].R - c.R, dg = pal[i].G - c.G, db = pal[i].B - c.B;
                int d = dr * dr * 3 + dg * dg * 4 + db * db * 2;
                if (d < bestD) { bestD = d; best = i; }
            }
            return (byte)best;
        }

        /// <summary>GIF's variable-width LZW, 8-bit pixels.</summary>
        private static void Lzw(BinaryWriter o, byte[] data)
        {
            const int minCode = 8, clear = 256, end = 257;
            o.Write((byte)minCode);
            var block = new List<byte>();
            int bitBuf = 0, bitCount = 0, codeSize = minCode + 1;
            void Emit(int code)
            {
                bitBuf |= code << bitCount; bitCount += codeSize;
                while (bitCount >= 8)
                {
                    block.Add((byte)(bitBuf & 255)); bitBuf >>= 8; bitCount -= 8;
                    if (block.Count == 255) { o.Write((byte)255); o.Write(block.ToArray()); block.Clear(); }
                }
            }
            var dict = new Dictionary<int, int>();
            int next = end + 1;
            Emit(clear);
            int cur = data.Length > 0 ? data[0] : 0;
            for (int i = 1; i < data.Length; i++)
            {
                int k = data[i];
                int key = cur << 8 | k;
                if (dict.TryGetValue(key, out int code)) { cur = code; continue; }
                Emit(cur);
                if (next < 4096)
                {
                    dict[key] = next++;
                    if (next > (1 << codeSize) && codeSize < 12) codeSize++;
                }
                else { Emit(clear); dict.Clear(); next = end + 1; codeSize = minCode + 1; }
                cur = k;
            }
            Emit(cur);
            Emit(end);
            if (bitCount > 0) block.Add((byte)(bitBuf & 255));
            if (block.Count > 0) { o.Write((byte)block.Count); o.Write(block.ToArray()); }
            o.Write((byte)0);
        }
    }
}
