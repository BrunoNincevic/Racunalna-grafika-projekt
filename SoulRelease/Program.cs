using System;
using SoulRelease.Game;

namespace SoulRelease
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length == 3 && args[0] == "--make-gif") // --make-gif <folder with frame_*.png> <frames per second>
            {
                using var first = System.Drawing.Image.FromFile(System.IO.Directory.GetFiles(args[1], "frame_*.png")[0]);
                Presentation.GifWriter.FromFrames(args[1], args[1].TrimEnd('/', '\\') + ".gif", int.Parse(args[2]), new Stride.Core.Mathematics.Rectangle(0, 0, first.Width, first.Height));
                return;
            }
            Presentation.FullscreenWindow.UseRealPixels(); // before there is a window
            using var game = new SoulGame(args);
            game.Run();
        }
    }
}
