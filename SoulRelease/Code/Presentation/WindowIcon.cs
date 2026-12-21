using System;
using System.IO;
using System.Windows.Forms;
using Stride.Core.Mathematics;
using Stride.Games;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// The little soul in the title bar and on the taskbar, instead of Stride's gears. It is the icon of the boon
    /// Restless Soul, turned into an .ico in memory with one picture for each size Windows may ask for.
    /// </summary>
    public static class WindowIcon
    {
        private static readonly int[] Sizes = { 16, 20, 24, 32, 40, 48, 64 };

        public static void Set(GameWindow game)
        {
            if (Control.FromHandle(game.NativeWindow.Handle) is not Form form) return;
            using var ico = new MemoryStream(Ico());
            form.Icon = new System.Drawing.Icon(ico);
        }

        private static byte[] Ico()
        {
            using var file = new MemoryStream();
            using var w = new BinaryWriter(file);
            w.Write((short)0); w.Write((short)1); w.Write((short)Sizes.Length);
            int at = 6 + 16 * Sizes.Length;
            foreach (int s in Sizes)
            {
                int bytes = 40 + s * s * 4 + MaskRow(s) * s;
                w.Write((byte)s); w.Write((byte)s); w.Write((short)0); w.Write((short)1); w.Write((short)32); w.Write(bytes); w.Write(at);
                at += bytes;
            }
            foreach (int s in Sizes)
            {
                w.Write(40); w.Write(s); w.Write(s * 2); w.Write((short)1); w.Write((short)32); // the height counts the mask too
                for (int i = 0; i < 6; i++) w.Write(0);
                for (int y = s - 1; y >= 0; y--) // bottom row first
                for (int x = 0; x < s; x++)
                {
                    var c = Pixel(x, y, s);
                    w.Write(c.B); w.Write(c.G); w.Write(c.R); w.Write(c.A);
                }
                w.Write(new byte[MaskRow(s) * s]); // unused: the colours have their own alpha
            }
            return file.ToArray();
        }

        private static int MaskRow(int s) => (s + 31) / 32 * 4;

        /// <summary>The 16x16 art at any size: the average of the art under this pixel.</summary>
        private static Color Pixel(int x, int y, int size)
        {
            const int fine = 5;
            int r = 0, g = 0, b = 0, hit = 0;
            for (int i = 0; i < fine * fine; i++)
            {
                var c = BoonScreen.IconPixel("restless_soul", (int)((x + (i % fine + 0.5f) / fine) * 16f / size), (int)((y + (i / fine + 0.5f) / fine) * 16f / size));
                if (c.A == 0) continue;
                r += c.R; g += c.G; b += c.B; hit++;
            }
            return hit == 0 ? Color.Transparent : new Color((byte)(r / hit), (byte)(g / hit), (byte)(b / hit), (byte)(255 * hit / (fine * fine)));
        }
    }
}
