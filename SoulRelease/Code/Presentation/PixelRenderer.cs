using System;
using System.Collections.Generic;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;
using Stride.Graphics;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// Draws the whole game into a small 640x360 canvas, then scales it up to the window by a whole number
    /// (2x at 1280x720, 3x at 1920x1080) so pixels stay crisp. Everything else draws through this class.
    /// </summary>
    public sealed class PixelRenderer : IDisposable
    {
        public const int Width = 640;
        public const int Height = 360;

        private readonly GraphicsDevice device;
        private readonly SpriteBatch batch;
        private readonly Texture canvas;
        private readonly SpriteBatch backBatch;
        private Texture backdrop;  // the game area in real window pixels: background first, then the canvas on top
        private int backdropScale; // window pixels per canvas pixel
        private readonly Texture white;
        private GraphicsContext context;

        public Texture White => white;

        public PixelRenderer(GraphicsDevice device)
        {
            this.device = device;
            batch = new SpriteBatch(device);
            backBatch = new SpriteBatch(device);
            canvas = Texture.New2D(device, Width, Height, PixelFormat.R8G8B8A8_UNorm,
                TextureFlags.ShaderResource | TextureFlags.RenderTarget);
            white = Texture.New2D(device, 1, 1, PixelFormat.R8G8B8A8_UNorm, new[] { Color.White });
        }

        // ------------------------------------------------------------------ frame

        public void BeginCanvas(GraphicsContext ctx, Texture backBuffer, Color clear)
        {
            context = ctx;
            var cl = ctx.CommandList;
            int scale = Math.Clamp((int)MathF.Ceiling(MathF.Min((float)backBuffer.Width / Width, (float)backBuffer.Height / Height)), 1, 6);
            if (backdrop == null || scale != backdropScale)
            {
                backdrop?.Dispose();
                backdropScale = scale;
                backdrop = Texture.New2D(device, Width * scale, Height * scale, PixelFormat.R8G8B8A8_UNorm, TextureFlags.ShaderResource | TextureFlags.RenderTarget);
            }
            cl.SetRenderTargetAndViewport(null, backdrop);
            cl.Clear(backdrop, clear);
            cl.SetRenderTargetAndViewport(null, canvas);
            cl.Clear(canvas, Color.Transparent);
            batch.VirtualResolution = new Vector3(Width, Height, 1f);
            batch.Begin(ctx, SpriteSortMode.Deferred, BlendStates.AlphaBlend, device.SamplerStates.PointClamp);
        }

        public void EndCanvas()
        {
            batch.End();
            // lay the pixel canvas over the background
            context.CommandList.SetRenderTargetAndViewport(null, backdrop);
            batch.VirtualResolution = new Vector3(Width, Height, 1f);
            batch.Begin(context, SpriteSortMode.Deferred, BlendStates.AlphaBlend, device.SamplerStates.PointClamp);
            batch.Draw(canvas, new RectangleF(0, 0, Width, Height), Color.White);
            batch.End();
        }

        /// <summary>
        /// Starts drawing background layers straight at window resolution, so they can glide by a fraction of a
        /// canvas pixel. Use DrawSmooth, then EndBackdrop. They always end up behind everything on the canvas.
        /// </summary>
        public void BeginBackdrop()
        {
            context.CommandList.SetRenderTargetAndViewport(null, backdrop);
            backBatch.VirtualResolution = new Vector3(Width, Height, 1f);
            backBatch.Begin(context, SpriteSortMode.Deferred, BlendStates.AlphaBlend, device.SamplerStates.LinearClamp);
        }

        /// <summary>Draws a texture at an exact, unrounded position (in canvas pixels).</summary>
        public void DrawSmooth(Texture tex, float x, float y, float w, float h) => backBatch.Draw(tex, new RectangleF(x, y, w, h), Color.White);

        public void EndBackdrop()
        {
            backBatch.End();
            context.CommandList.SetRenderTargetAndViewport(null, canvas);
        }

        /// <summary>Window pixels per canvas pixel (2 at 1280x720, 3 at 1920x1080).</summary>
        public int BackdropScale => backdropScale;

        /// <summary>
        /// Lays what's on the canvas so far over the backdrop and starts a fresh canvas. Smooth (painted) art drawn
        /// next with BeginSmooth then sits in front of it, and everything drawn on the canvas afterwards in front of that.
        /// </summary>
        public void FlushCanvas()
        {
            batch.End();
            context.CommandList.SetRenderTargetAndViewport(null, backdrop);
            batch.Begin(context, SpriteSortMode.Deferred, BlendStates.AlphaBlend, device.SamplerStates.PointClamp);
            batch.Draw(canvas, new RectangleF(0, 0, Width, Height), Color.White);
            batch.End();
            context.CommandList.SetRenderTargetAndViewport(null, canvas);
            context.CommandList.Clear(canvas, Color.Transparent);
            batch.Begin(context, SpriteSortMode.Deferred, BlendStates.AlphaBlend, device.SamplerStates.PointClamp);
        }

        /// <summary>Starts drawing smooth art (the painted rig) at window resolution. Call FlushCanvas first, EndSmooth after.</summary>
        public void BeginSmooth() => BeginBackdrop();

        public void EndSmooth() => EndBackdrop();

        /// <summary>Draws one rig part, filtered, at an unrounded position (canvas pixels).</summary>
        public void DrawPart(Texture tex, Vector2 position, Vector2 origin, Vector2 scale, float angle, bool flip, Color tint)
        {
            backBatch.Draw(tex, position, null, tint, angle, origin, scale,
                flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, ImageOrientation.AsIs, 0f);
        }

        /// <summary>Copies the canvas to the window, scaled up and centred with black bars.</summary>
        public void Present(Texture backBuffer, Texture depthBuffer)
        {
            var cl = context.CommandList;
            cl.SetRenderTargetAndViewport(depthBuffer, backBuffer);
            cl.Clear(backBuffer, Color.Black);

            int bw = backBuffer.Width, bh = backBuffer.Height;
            float scale = MathF.Min((float)bw / Width, (float)bh / Height);
            if (scale >= 1f) scale = MathF.Floor(scale);
            float w = Width * scale, h = Height * scale;
            var shake = ScreenShake.Offset * scale; // whole window pixels: a gentle shake can be 1 px at 2x
            var dest = new RectangleF(MathF.Floor((bw - w) / 2) + MathF.Round(shake.X), MathF.Floor((bh - h) / 2) + MathF.Round(shake.Y), w, h);

            batch.VirtualResolution = new Vector3(bw, bh, 1f);
            batch.Begin(context, SpriteSortMode.Deferred, BlendStates.Opaque, device.SamplerStates.PointClamp);
            batch.Draw(backdrop, dest, Color.White);
            batch.End();
        }

        // ------------------------------------------------------------------ drawing

        public void Draw(Texture tex, float x, float y, Color color)
        {
            batch.Draw(tex, new RectangleF(MathF.Round(x), MathF.Round(y), tex.Width, tex.Height), color);
        }

        /// <summary>
        /// Draws the animator's current frame so its pivot (the feet) lands on <paramref name="feet"/>.
        /// facing: which way the character looks (1 right, -1 left); the art is flipped if it faces the other way.
        /// </summary>
        /// <param name="white">0-1: how much the hit flash turns the sprite white.</param>
        public void DrawSprite(Animator animator, Vector2 feet, int facing, Color tint, float white = 0f)
        {
            var anim = animator.Current;
            if (anim == null) return;
            DrawSprite(anim, animator.Frame, feet, facing, tint, white);
        }

        public void DrawSprite(SpriteAnim anim, int frame, Vector2 feet, int facing, Color tint, float white = 0f)
        {
            var tex = anim.Frames[frame];
            var src = anim.SourceOf(frame);
            bool flip = facing != anim.Facing;
            float s = anim.Scale;
            float px = (flip ? src.Width - anim.Pivot.X : anim.Pivot.X) * s;
            feet += new Vector2(flip ? -anim.Offset.X : anim.Offset.X, anim.Offset.Y) * s;
            var dest = new RectangleF(MathF.Round(feet.X - px), MathF.Round(feet.Y - anim.PivotYOf(frame) * s),
                MathF.Round(src.Width * s), MathF.Round(src.Height * s));
            batch.Draw(tex, dest, src, Multiply(tint, anim.Tint), 0f, Vector2.Zero,
                flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None);
            if (white > 0f && anim.Whites?[frame] is { } w)
                batch.Draw(w, dest, src, WhiteTint(white, tint.A), 0f, Vector2.Zero, flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None);
        }

        /// <summary>Premultiplied white at this strength (0-1), for the hit flash overlay.</summary>
        private static Color WhiteTint(float amount, byte alpha)
        {
            byte a = (byte)(Math.Clamp(amount, 0f, 1f) * alpha);
            return new Color(a, a, a, a);
        }

        /// <summary>Draws a frame rotated around its pivot (projectiles, effects). angle in radians, 0 = art direction.</summary>
        public void DrawRotated(SpriteAnim anim, int frame, Vector2 center, float angle, Color tint, bool flip = false, float white = 0f)
        {
            var tex = anim.Frames[frame];
            var src = anim.SourceOf(frame);
            var pivot = flip ? new Vector2(src.Width - anim.Pivot.X, anim.Pivot.Y) : anim.Pivot;
            var at = new Vector2(MathF.Round(center.X), MathF.Round(center.Y));
            var fx = flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            batch.Draw(tex, at, src, Multiply(tint, anim.Tint), angle, pivot, new Vector2(anim.Scale), fx, ImageOrientation.AsIs, 0f);
            if (white > 0f && anim.Whites?[frame] is { } w)
                batch.Draw(w, at, src, WhiteTint(white, tint.A), angle, pivot, new Vector2(anim.Scale), fx, ImageOrientation.AsIs, 0f);
        }

        private static Color Multiply(Color a, Color b) =>
            new Color((byte)(a.R * b.R / 255), (byte)(a.G * b.G / 255), (byte)(a.B * b.B / 255), a.A);
        public void DrawStretched(Texture tex, float x, float y, float w, float h, Color color)
        {
            batch.Draw(tex, new RectangleF(MathF.Round(x), MathF.Round(y), MathF.Round(w), MathF.Round(h)), color);
        }

        public void FillRect(float x, float y, float w, float h, Color color)
        {
            batch.Draw(white, new RectangleF(MathF.Round(x), MathF.Round(y), MathF.Round(w), MathF.Round(h)), color);
        }

        public void FillRect(in Aabb r, Color color) => FillRect(r.X, r.Y, r.W, r.H, color);

        public void OutlineRect(in Aabb r, Color color)
        {
            FillRect(r.X, r.Y, r.W, 1, color);
            FillRect(r.X, r.Bottom - 1, r.W, 1, color);
            FillRect(r.X, r.Y, 1, r.H, color);
            FillRect(r.Right - 1, r.Y, 1, r.H, color);
        }

        // ------------------------------------------------------------------ tiny 3x5 pixel font (debug + placeholder HUD)

        private static readonly Dictionary<char, string> Glyphs = new()
        {
            ['A'] = "010101111101101", ['B'] = "110101110101110", ['C'] = "011100100100011", ['D'] = "110101101101110",
            ['E'] = "111100110100111", ['F'] = "111100110100100", ['G'] = "011100101101011", ['H'] = "101101111101101",
            ['I'] = "111010010010111", ['J'] = "001001001101010", ['K'] = "101101110101101", ['L'] = "100100100100111",
            ['M'] = "101111111101101", ['N'] = "110101101101101", ['O'] = "010101101101010", ['P'] = "110101110100100",
            ['Q'] = "010101101110011", ['R'] = "110101110101101", ['S'] = "011100010001110", ['T'] = "111010010010010",
            ['U'] = "101101101101111", ['V'] = "101101101101010", ['W'] = "101101111111101", ['X'] = "101101010101101",
            ['Y'] = "101101010010010", ['Z'] = "111001010100111",
            ['0'] = "111101101101111", ['1'] = "010110010010111", ['2'] = "110001010100111", ['3'] = "110001010001110",
            ['4'] = "101101111001001", ['5'] = "111100110001110", ['6'] = "011100111101111", ['7'] = "111001010010010",
            ['8'] = "111101111101111", ['9'] = "111101111001110",
            [':'] = "000010000010000", ['.'] = "000000000000010", ['/'] = "001001010100100", ['-'] = "000000111000000",
            ['+'] = "000010111010000", ['('] = "010100100100010", [')'] = "010001001001010", [','] = "000000000010100",
            ['!'] = "010010010000010", ['\''] = "010010000000000", ['%'] = "101001010100101", ['='] = "000111000111000",
            ['>'] = "100010001010100", ['<'] = "001010100010001", ['?'] = "110001010000010",
        };

        public void Text(string text, float x, float y, Color color, int size = 1)
        {
            float cx = MathF.Round(x), cy = MathF.Round(y);
            foreach (char raw in text)
            {
                char c = char.ToUpperInvariant(raw);
                if (c == '\n') { cx = MathF.Round(x); cy += 6 * size; continue; }
                if (Glyphs.TryGetValue(c, out var g))
                {
                    for (int i = 0; i < 15; i++)
                        if (g[i] == '1') FillRect(cx + (i % 3) * size, cy + (i / 3) * size, size, size, color);
                }
                cx += 4 * size;
            }
        }

        public static int TextWidth(string text, int size = 1) => text.Length * 4 * size - size;

        /// <summary>Splits text into lines of at most maxChars, breaking at spaces.</summary>
        public static List<string> Wrap(string text, int maxChars)
        {
            var lines = new List<string>();
            var line = "";
            foreach (var word in text.Split(' '))
            {
                if (line.Length > 0 && line.Length + 1 + word.Length > maxChars) { lines.Add(line); line = word; }
                else line = line.Length == 0 ? word : line + " " + word;
            }
            if (line.Length > 0) lines.Add(line);
            return lines;
        }

        /// <summary>Saves any texture (the canvas or the window back buffer) as a PNG.</summary>
        public void SaveTexture(Texture tex, string path)
        {
            using var stream = System.IO.File.Create(path);
            tex.Save(context.CommandList, stream, ImageFileType.Png);
        }

        /// <summary>Saves the finished picture (without window borders or shake) as a PNG (call after EndCanvas).</summary>
        public void SaveCanvas(string path)
        {
            using var stream = System.IO.File.Create(path);
            backdrop.Save(context.CommandList, stream, ImageFileType.Png);
        }

        public void Dispose()
        {
            batch.Dispose();
            backBatch.Dispose();
            backdrop?.Dispose();
            canvas.Dispose();
            white.Dispose();
        }
    }
}
