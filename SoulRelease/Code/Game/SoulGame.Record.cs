using System;
using System.IO;
using System.Linq;
using SoulRelease.Presentation;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    /// <summary>
    /// --record [seconds]: a short GIF of play (use with --autoplay). The window is 640x360 and the game steps
    /// exactly 1/60 s per frame, so the video plays at true speed however slow saving the frames is.
    /// Writes record/frame_*.png and record.gif next to the exe, then closes.
    /// </summary>
    public sealed partial class SoulGame
    {
        private bool Recording => args.Contains("--record");
        private int recordFrame;

        private float RecordSeconds
        {
            get
            {
                int i = Array.IndexOf(args, "--record");
                return i + 1 < args.Length && float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var s) ? s : 8f;
            }
        }

        /// <summary>The frame time gameplay should use: fixed while recording.</summary>
        private float FrameDelta(float real) => Recording ? 1f / 60f : real;

        private void RecordAfterPresent()
        {
            if (!Recording || inMenu) return;
            var dir = Path.Combine(AppContext.BaseDirectory, "record");
            if (recordFrame == 0)
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);
            }
            // every 2nd frame: a 30 fps video
            if (recordFrame % 2 == 0)
                renderer.SaveTexture(GraphicsDevice.Presenter.BackBuffer, Path.Combine(dir, $"frame_{recordFrame / 2:D4}.png"));
            if (recordFrame % 2 == 0 && args.Contains("--follow")) // where the hero is in each picture, to cut the video around him
                File.AppendAllText(Path.Combine(dir, "hero.txt"), $"{player.Body.Feet.X - renderer.View.X:0} {player.Body.Feet.Y - renderer.View.Y:0} {player.Animator.Current?.Name}\n");
            recordFrame++;
            if (recordFrame >= RecordSeconds * 60f)
            {
                var bb = GraphicsDevice.Presenter.BackBuffer;
                GifWriter.FromFrames(dir, dir + ".gif", 30, new Rectangle(0, 0, bb.Width, bb.Height));
                Exit();
            }
        }
    }
}
