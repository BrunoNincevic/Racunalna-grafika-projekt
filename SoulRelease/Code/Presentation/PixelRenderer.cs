using System;
using System.Collections.Generic;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;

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
        private Texture canvas;    // canvas, glow and hud have the window's resolution, but are drawn to in 640x360 units
        private readonly SpriteBatch backBatch;
        private Texture backdrop;  // the game area in real window pixels: background first, then the canvas on top
        private Texture lit;       // backdrop after the SoulLight shader, with the glow layer added: what bloom reads
        private int backdropScale; // window pixels per canvas pixel
        private readonly Texture white;
        private readonly SmoothShapes shapes;
        private Texture glow; // things that shine by themselves (eyes, sparks): added after the light, never darkened
        private Texture hud;  // HUD and menus on top of everything: never darkened, never bloomed
        private readonly Texture bloomA, bloomB; // half-size: bright parts, then blurred
        private GraphicsContext context;

        /// <summary>Which layer the drawing calls go to. Order: World, then Glow, then Hud.</summary>
        private enum Layer { World, Glow, Hud }
        private Layer layer;
        private bool glowUsed, hudUsed;

        /// <summary>Adds colours together (light on light). Glow sprites use colour as brightness and alpha 0.</summary>
        private static readonly BlendStateDescription AddBlend = new(Blend.One, Blend.One);

        // Our own shaders (Effects/*.sdsl)
        private readonly EffectInstance light, bright, blur;
        private static readonly ValueParameterKey<float> DarknessKey = ParameterKeys.NewValue(0f, "SoulLight.Darkness");
        private static readonly ValueParameterKey<Vector2> LightPosKey = ParameterKeys.NewValue(Vector2.Zero, "SoulLight.LightPos");
        private static readonly ValueParameterKey<float> LightRadiusKey = ParameterKeys.NewValue(0f, "SoulLight.LightRadius");
        private static readonly ValueParameterKey<float> VignetteKey = ParameterKeys.NewValue(0f, "SoulLight.Vignette");
        private static readonly ValueParameterKey<Vector2> CanvasSizeKey = ParameterKeys.NewValue(Vector2.Zero, "SoulLight.CanvasSize");
        private static readonly ValueParameterKey<float> SceneGlowKey = ParameterKeys.NewValue(0f, "SoulLight.SceneGlow");
        private static readonly ValueParameterKey<int> LightCountKey = ParameterKeys.NewValue(0, "SoulLight.LightCount");
        private static readonly ValueParameterKey<Vector4> LightsKey = ParameterKeys.NewValue(Vector4.Zero, "SoulLight.Lights");
        private static readonly ValueParameterKey<Vector4> LightColorsKey = ParameterKeys.NewValue(Vector4.Zero, "SoulLight.LightColors");
        public const int MaxSceneLights = 16; // as in SoulLight.sdsl
        private readonly Vector4[] lightData = new Vector4[MaxSceneLights], lightColors = new Vector4[MaxSceneLights];
        private static readonly ValueParameterKey<float> FogAmountKey = ParameterKeys.NewValue(0f, "GroundFog.FogAmount");
        private static readonly ValueParameterKey<Vector3> FogColorKey = ParameterKeys.NewValue(Vector3.Zero, "GroundFog.FogColor");
        private static readonly ValueParameterKey<float> FogTimeKey = ParameterKeys.NewValue(0f, "GroundFog.FogTime");
        private static readonly ValueParameterKey<Vector2> FogViewKey = ParameterKeys.NewValue(Vector2.Zero, "GroundFog.FogView");
        private static readonly ValueParameterKey<float> FogFloorKey = ParameterKeys.NewValue(0f, "GroundFog.FogFloor");
        private static readonly ValueParameterKey<float> FogHeightKey = ParameterKeys.NewValue(0f, "GroundFog.FogHeight");
        private static readonly ValueParameterKey<Vector2> WaveCenterKey = ParameterKeys.NewValue(Vector2.Zero, "Shockwave.WaveCenter");
        private static readonly ValueParameterKey<float> WaveRadiusKey = ParameterKeys.NewValue(0f, "Shockwave.WaveRadius");
        private static readonly ValueParameterKey<float> WaveWidthKey = ParameterKeys.NewValue(0f, "Shockwave.WaveWidth");
        private static readonly ValueParameterKey<float> WaveStrengthKey = ParameterKeys.NewValue(0f, "Shockwave.WaveStrength");
        private static readonly ValueParameterKey<float> ThresholdKey = ParameterKeys.NewValue(0f, "BloomBright.Threshold");
        private static readonly ValueParameterKey<Vector2> SourceTexelKey = ParameterKeys.NewValue(Vector2.Zero, "BloomBright.SourceTexel");
        private static readonly ValueParameterKey<Vector2> StepKey = ParameterKeys.NewValue(Vector2.Zero, "BloomBlur.Step");

        /// <summary>How dark the world is away from the light (0 = as painted, 1 = soul out: dark, cold and grey).</summary>
        public float Darkness { get; set; }
        /// <summary>Centre of the soul's light, in world pixels.</summary>
        public Vector2 LightPos { get; set; }
        /// <summary>Radius of the soul's light, in canvas pixels.</summary>
        public float LightRadius { get; set; } = 80f;
        /// <summary>How much the edges of the screen darken (0 = none).</summary>
        public float Vignette { get; set; }
        /// <summary>Weaker lights of the scene (moon, windows, candles), seen only while it is dark. Filled each frame.</summary>
        public List<SceneLight> SceneLights { get; } = new();
        /// <summary>0..1: how much of them is left (the Seraph puts them out).</summary>
        public float SceneLightAmount = 1f;
        /// <summary>How much windows and candles brighten what is around them with the soul held (0 = as painted).</summary>
        public float SceneGlow { get; set; } = 0.6f;
        /// <summary>Fog over the floor: how thick (0 = none), its colour, and its clock (seconds).</summary>
        public float FogAmount { get; set; }
        public Vector3 FogColor { get; set; }
        public float FogTime { get; set; }
        public float FogFloor { get; set; } = 336f;
        public float FogHeight { get; set; } = 72f;
        /// <summary>The ring that bends the picture when the soul leaves, in canvas pixels (strength 0 = none).</summary>
        public Vector2 WaveCenter { get; set; }
        public float WaveRadius { get; set; }
        public float WaveWidth { get; set; } = 26f;
        public float WaveStrength { get; set; }

        /// <summary>Which step of making the picture to show (F2 in a fight), to explain how it is put together.</summary>
        public enum Step { Finished, Painted, Fog, Light, Glow, Bright, Bloom }
        public Step ShowStep { get; set; }
        public static readonly string[] StepNames =
        {
            "", "1/6 PAINTED WORLD", "2/6 + FOG AND SHOCKWAVE", "3/6 + SOUL LIGHT", "4/6 + EYES AND SPARKS", "5/6 BRIGHT PARTS ONLY", "6/6 BLURRED: THE BLOOM",
        };
        private bool Shows(Step s) => ShowStep == Step.Finished || ShowStep >= s;

        /// <summary>Bloom: only colours brighter than this glow (0..1), how strongly (0 = off, 1 = most), how wide (blur step in half-canvas pixels).</summary>
        public float BloomThreshold { get; set; } = 0.8f;
        public float BloomStrength { get; set; } = 1f;
        public float BloomSpread { get; set; } = 2.2f;

        public Texture White => white;

        private Vector2 view;
        /// <summary>
        /// Top left corner of what is on screen, in world pixels. The world and glow layers are drawn relative to it;
        /// background layers, menus and the HUD are not. Kept on whole window pixels.
        /// </summary>
        public Vector2 View { get => view; set => view = new Vector2(Snap(value.X), Snap(value.Y)); }

        /// <summary>What to add to a position in the current layer.</summary>
        private Vector2 Off => layer == Layer.Hud ? Vector2.Zero : -view;

        /// <summary>Rounds to a whole window pixel (finer than a canvas pixel), so things glide with the camera instead of shivering.</summary>
        public float Snap(float v) => backdropScale > 0 ? MathF.Round(v * backdropScale) / backdropScale : MathF.Round(v);

        private float Place(float v) => layer == Layer.Hud ? MathF.Round(v) : Snap(v);

        public PixelRenderer(GraphicsDevice device, EffectSystem effects = null)
        {
            this.device = device;
            batch = new SpriteBatch(device);
            backBatch = new SpriteBatch(device);
            shapes = new SmoothShapes(device);
            bloomA = Target(Width / 2, Height / 2);
            bloomB = Target(Width / 2, Height / 2);
            white = Texture.New2D(device, 1, 1, PixelFormat.R8G8B8A8_UNorm, new[] { Color.White });
            if (effects != null)
            {
                light = new EffectInstance(effects.LoadEffect("SoulLight").WaitForResult());
                bright = new EffectInstance(effects.LoadEffect("BloomBright").WaitForResult());
                blur = new EffectInstance(effects.LoadEffect("BloomBlur").WaitForResult());
            }
        }

        private Texture Target(int w, int h) =>
            Texture.New2D(device, w, h, PixelFormat.R8G8B8A8_UNorm, TextureFlags.ShaderResource | TextureFlags.RenderTarget);

        // ------------------------------------------------------------------ frame

        public void BeginCanvas(GraphicsContext ctx, Texture backBuffer, Color clear)
        {
            context = ctx;
            var cl = ctx.CommandList;
            int scale = Math.Clamp((int)MathF.Ceiling(MathF.Min((float)backBuffer.Width / Width, (float)backBuffer.Height / Height)), 1, 6);
            if (backdrop == null || scale != backdropScale)
            {
                foreach (var t in new[] { backdrop, lit, canvas, glow, hud }) t?.Dispose();
                backdropScale = scale;
                backdrop = Target(Width * scale, Height * scale);
                lit = Target(Width * scale, Height * scale);
                canvas = Target(Width * scale, Height * scale);
                glow = Target(Width * scale, Height * scale);
                hud = Target(Width * scale, Height * scale);
            }
            cl.SetRenderTargetAndViewport(null, backdrop);
            cl.Clear(backdrop, clear);
            foreach (var t in new[] { glow, hud, canvas })
            {
                cl.SetRenderTargetAndViewport(null, t);
                cl.Clear(t, Color.Transparent);
            }
            layer = Layer.World;
            glowUsed = hudUsed = false;
            batch.VirtualResolution = new Vector3(Width, Height, 1f);
            batch.Begin(ctx, SpriteSortMode.Deferred, BlendStates.AlphaBlend, device.SamplerStates.PointClamp);
        }

        /// <summary>
        /// Ends the world and starts the glow layer: what is drawn from here on shines by itself (eyes, sparks).
        /// It is not darkened by the soul's light, its colours add up like light (draw dark = nothing), and it feeds the bloom.
        /// </summary>
        public void BeginGlow()
        {
            if (layer != Layer.World) return;
            EndCanvas();
            layer = Layer.Glow;
            glowUsed = true;
            StartLayer(glow, AddBlend);
        }

        /// <summary>
        /// Starts the HUD layer: everything drawn from here on (hearts, text, menus) sits on top
        /// of the soul's light, darkness and bloom. Without this call everything counts as world.
        /// </summary>
        public void BeginHud()
        {
            if (layer == Layer.Hud) return;
            EndCanvas();
            layer = Layer.Hud;
            hudUsed = true;
            StartLayer(hud, BlendStates.AlphaBlend);
        }

        private void StartLayer(Texture target, BlendStateDescription blend)
        {
            context.CommandList.SetRenderTargetAndViewport(null, target);
            batch.VirtualResolution = new Vector3(Width, Height, 1f);
            batch.Begin(context, SpriteSortMode.Deferred, blend, device.SamplerStates.PointClamp);
        }

        public void EndCanvas()
        {
            batch.End();
            if (layer != Layer.World) return; // glow and HUD are put together in Present
            // lay the pixel canvas over the background
            context.CommandList.SetRenderTargetAndViewport(null, backdrop);
            batch.VirtualResolution = new Vector3(Width, Height, 1f);
            batch.Begin(context, SpriteSortMode.Deferred, BlendStates.AlphaBlend, device.SamplerStates.PointClamp);
            batch.Draw(canvas, new RectangleF(0, 0, Width, Height), Color.White);
            batch.End();
        }

        /// <summary>
        /// Between BeginSmooth and EndSmooth, DrawShape draws particles at exact positions, any size and angle, off the pixel
        /// grid. They stay in the current layer and in order with what is drawn before and after.
        /// </summary>
        public void BeginSmooth() => Restart(device.SamplerStates.LinearClamp);
        public void EndSmooth() => Restart(device.SamplerStates.PointClamp);

        private void Restart(SamplerState sampler)
        {
            batch.End();
            batch.Begin(context, SpriteSortMode.Deferred, layer == Layer.Glow ? AddBlend : BlendStates.AlphaBlend, sampler);
        }

        /// <param name="color">Premultiplied; alpha 0 in the glow layer.</param>
        public void DrawShape(Shape shape, Vector2 center, float w, float h, float angle, Color color)
        {
            var tex = shapes.Get(shape, MathF.Max(w, h) * backdropScale);
            float size = tex.Width;
            batch.Draw(tex, center + Off, new RectangleF(0, 0, size, size), color, angle, new Vector2(size * 0.5f), new Vector2(w / size, h / size), SpriteEffects.None, ImageOrientation.AsIs, 0f);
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
        public void DrawSmooth(Texture tex, float x, float y, Color color, bool flip) =>
            backBatch.Draw(tex, new RectangleF(x, y, tex.Width, tex.Height), null, color, 0f, Vector2.Zero, flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None);

        public void FillSmooth(float x, float y, float w, float h, Color color) => backBatch.Draw(white, new RectangleF(x, y, w, h), color);

        public void EndBackdrop()
        {
            backBatch.End();
            context.CommandList.SetRenderTargetAndViewport(null, canvas);
        }

        /// <summary>Window pixels per canvas pixel (2 at 1280x720, 3 at 1920x1080).</summary>
        public int BackdropScale => backdropScale;

        /// <summary>
        /// Lays what's on the canvas so far over the backdrop and starts a fresh canvas. Smooth (painted) art drawn
        /// next with BeginPainted then sits in front of it, and everything drawn on the canvas afterwards in front of that.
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

        /// <summary>Starts drawing smooth art (the painted rig) at window resolution. Call FlushCanvas first, EndPainted after.</summary>
        public void BeginPainted() => BeginBackdrop();

        public void EndPainted() => EndBackdrop();

        /// <summary>Draws one rig part, filtered, at an unrounded position (canvas pixels).</summary>
        public void DrawPart(Texture tex, Vector2 position, Vector2 origin, Vector2 scale, float angle, bool flip, Color tint)
        {
            backBatch.Draw(tex, position - view, null, tint, angle, origin, scale,
                flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, ImageOrientation.AsIs, 0f);
        }

        /// <summary>A window whose shape is this close to 16:9 is filled completely, with the picture stretched a little (a maximized window loses its title bar's height).</summary>
        private const float MostStretch = 1.07f;
        private bool uneven; // the picture isn't shown pixel for pixel: filter it, or some pixels would be wider than others

        /// <summary>Copies the picture to the window as big as it fits; black bars only where the window has another shape.</summary>
        public void Present(Texture backBuffer, Texture depthBuffer)
        {
            PostProcess();
            var cl = context.CommandList;
            cl.SetRenderTargetAndViewport(depthBuffer, backBuffer);
            cl.Clear(backBuffer, Color.Black);

            int bw = backBuffer.Width, bh = backBuffer.Height;
            float across = (float)bw / Width, down = (float)bh / Height, scale = MathF.Min(across, down);
            bool fill = MathF.Max(across, down) <= scale * MostStretch;
            float w = fill ? bw : MathF.Round(Width * scale), h = fill ? bh : MathF.Round(Height * scale);
            uneven = w % Width != 0f || h % Height != 0f;
            var shake = ScreenShake.Offset * scale; // whole window pixels: a gentle shake can be 1 px at 2x
            var dest = new RectangleF(MathF.Floor((bw - w) / 2) + MathF.Round(shake.X), MathF.Floor((bh - h) / 2) + MathF.Round(shake.Y), w, h);

            batch.VirtualResolution = new Vector3(bw, bh, 1f);
            Compose(dest);
        }

        /// <summary>
        /// The GPU passes after drawing: bend, fog and light the world (SoulLight), add the glow layer, then bloom:
        /// keep only the bright parts at half size (BloomBright) and blur them sideways, then up and down (BloomBlur).
        /// </summary>
        private void PostProcess()
        {
            var cl = context.CommandList;
            var full = new RectangleF(0, 0, Width, Height);
            batch.VirtualResolution = new Vector3(Width, Height, 1f);

            if (light != null)
            {
                var p = light.Parameters;
                bool lightOn = Shows(Step.Light), fogOn = Shows(Step.Fog);
                p.Set(DarknessKey, lightOn ? Darkness : 0f);
                p.Set(LightPosKey, new Vector2((LightPos.X - view.X) / Width, (LightPos.Y - view.Y) / Height));
                p.Set(LightRadiusKey, LightRadius / Height);
                p.Set(VignetteKey, lightOn ? Vignette : 0f);
                p.Set(CanvasSizeKey, new Vector2(Width, Height));
                int n = Math.Min(SceneLights.Count, MaxSceneLights);
                for (int i = 0; i < MaxSceneLights; i++)
                {
                    var l = i < n ? SceneLights[i] : default;
                    lightData[i] = new Vector4(l.Pos.X / Width, l.Pos.Y / Height, l.Radius / Height, l.Always ? 1f : 0f);
                    lightColors[i] = new Vector4(l.Color * SceneLightAmount, 0f);
                }
                p.Set(SceneGlowKey, lightOn ? SceneGlow : 0f);
                p.Set(LightCountKey, SceneLightAmount <= 0.03f ? 0 : n);
                p.Set(LightsKey, lightData);
                p.Set(LightColorsKey, lightColors);
                p.Set(FogAmountKey, fogOn ? FogAmount : 0f);
                p.Set(FogColorKey, FogColor);
                p.Set(FogTimeKey, FogTime);
                p.Set(FogFloorKey, FogFloor - view.Y);
                p.Set(FogViewKey, view);
                p.Set(FogHeightKey, FogHeight);
                p.Set(WaveCenterKey, WaveCenter - view);
                p.Set(WaveRadiusKey, WaveRadius);
                p.Set(WaveWidthKey, WaveWidth);
                p.Set(WaveStrengthKey, fogOn ? WaveStrength : 0f);
            }
            cl.SetRenderTargetAndViewport(null, lit);
            batch.Begin(context, SpriteSortMode.Deferred, BlendStates.Opaque, device.SamplerStates.LinearClamp, effect: light); // linear: the shockwave reads between pixels
            batch.Draw(backdrop, full, Color.White);
            batch.End();
            if (glowUsed && Shows(Step.Glow))
            {
                batch.Begin(context, SpriteSortMode.Deferred, AddBlend, device.SamplerStates.PointClamp);
                batch.Draw(glow, full, Color.White);
                batch.End();
            }

            if (!BloomOn) return;
            bright.Parameters.Set(ThresholdKey, BloomThreshold);
            bright.Parameters.Set(SourceTexelKey, new Vector2(1f / Width, 1f / Height));
            cl.SetRenderTargetAndViewport(null, bloomA);
            batch.Begin(context, SpriteSortMode.Deferred, BlendStates.Opaque, device.SamplerStates.LinearClamp, effect: bright);
            batch.Draw(lit, full, Color.White);
            batch.End();

            if (ShowStep == Step.Bright) return;
            float step = BloomSpread * 2f; // in canvas pixels
            BlurPass(bloomA, bloomB, new Vector2(step / Width, 0f));
            BlurPass(bloomB, bloomA, new Vector2(0f, step / Height));
            // The wide blur skips pixels and leaves a faint grid: a second, narrow one smooths it out
            BlurPass(bloomA, bloomB, new Vector2(2f / Width, 0f));
            BlurPass(bloomB, bloomA, new Vector2(0f, 2f / Height));
        }

        private bool BloomOn => bright != null && blur != null && BloomStrength > 0f;

        private void BlurPass(Texture from, Texture to, Vector2 step)
        {
            blur.Parameters.Set(StepKey, step);
            context.CommandList.SetRenderTargetAndViewport(null, to);
            batch.Begin(context, SpriteSortMode.Deferred, BlendStates.Opaque, device.SamplerStates.LinearClamp, effect: blur);
            batch.Draw(from, new RectangleF(0, 0, Width, Height), Color.White);
            batch.End();
        }

        /// <summary>1 = the whole view, 2 = twice as close on ZoomAt (world pixels). The HUD stays as it is.</summary>
        public float Zoom { get; set; } = 1f;
        public Vector2 ZoomAt { get; set; }

        /// <summary>Draws a picture of the whole view, or the part of it the zoom shows.</summary>
        private void DrawView(Texture tex, RectangleF dest, Color color)
        {
            if (Zoom <= 1.001f) { batch.Draw(tex, dest, color); return; }
            float w = 1f / Zoom, x = Math.Clamp((ZoomAt.X - view.X) / Width - w / 2f, 0f, 1f - w), y = Math.Clamp((ZoomAt.Y - view.Y) / Height - w / 2f, 0f, 1f - w);
            batch.Draw(tex, dest, new RectangleF(x * tex.Width, y * tex.Height, w * tex.Width, w * tex.Height), color, 0f, Vector2.Zero);
        }

        /// <summary>The lit world, its bloom, then the HUD, into the current render target (batch.VirtualResolution set by the caller).</summary>
        private void Compose(RectangleF dest)
        {
            batch.Begin(context, SpriteSortMode.Deferred, BlendStates.Opaque, Zoom > 1.001f || uneven ? device.SamplerStates.LinearClamp : device.SamplerStates.PointClamp);
            DrawView(ShowStep is Step.Bright or Step.Bloom ? bloomA : lit, dest, Color.White);
            batch.End();

            if (BloomOn && ShowStep == Step.Finished)
            {
                float k = Math.Clamp(BloomStrength, 0f, 1f); // vertex colour tops out at 1
                batch.Begin(context, SpriteSortMode.Deferred, AddBlend, device.SamplerStates.LinearClamp);
                DrawView(bloomA, dest, new Color(new Vector4(k, k, k, 1f)));
                batch.End();
            }

            if (hudUsed)
            {
                batch.Begin(context, SpriteSortMode.Deferred, BlendStates.AlphaBlend, uneven ? device.SamplerStates.LinearClamp : device.SamplerStates.PointClamp);
                batch.Draw(hud, dest, Color.White);
                batch.End();
            }
        }

        // ------------------------------------------------------------------ drawing

        public void Draw(Texture tex, float x, float y, Color color)
        {
            batch.Draw(tex, new RectangleF(Place(x) + Off.X, Place(y) + Off.Y, tex.Width, tex.Height), color);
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
            var shift = anim.OffsetOf(frame);
            feet += new Vector2(flip ? -shift.X : shift.X, shift.Y) * s;
            var dest = new RectangleF(Place(feet.X - px) + Off.X, Place(feet.Y - anim.PivotYOf(frame) * s) + Off.Y,
                MathF.Round(src.Width * s), MathF.Round(src.Height * s));
            batch.Draw(tex, dest, src, Multiply(tint, anim.Tint), 0f, Vector2.Zero,
                flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None);
            if (white > 0f && anim.Whites?[frame] is { } w)
                batch.Draw(w, dest, src, WhiteTint(white, tint.A), 0f, Vector2.Zero, flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None);
        }

        /// <summary>A sprite standing in a doorway: whatever is left of edge.X and above edge.Y is behind the wall and not drawn.</summary>
        public void DrawSpriteBehind(SpriteAnim anim, int frame, Vector2 feet, int facing, Color tint, Vector2 edge)
        {
            var src = anim.SourceOf(frame);
            bool flip = facing != anim.Facing;
            float x = Place(feet.X - (flip ? src.Width - anim.Pivot.X : anim.Pivot.X)), y = Place(feet.Y - anim.PivotYOf(frame));
            float cutX = Math.Clamp(MathF.Round(edge.X - x), 0f, src.Width), cutY = Math.Clamp(MathF.Round(edge.Y - y), 0f, src.Height);
            void Part(float px, float py, float w, float h)
            {
                if (w <= 0f || h <= 0f) return;
                batch.Draw(anim.Frames[frame], new RectangleF(x + px + Off.X, y + py + Off.Y, w, h), new RectangleF(src.X + (flip ? src.Width - px - w : px), src.Y + py, w, h),
                    Multiply(tint, anim.Tint), 0f, Vector2.Zero, flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None);
            }
            Part(cutX, 0f, src.Width - cutX, cutY);
            Part(0f, cutY, src.Width, src.Height - cutY);
        }

        /// <summary>A sprite still this many pixels down in the floor it stands on: only what is above the floor is drawn.</summary>
        public void DrawSpriteRising(SpriteAnim anim, int frame, Vector2 feet, int facing, Color tint, float down)
        {
            var src = anim.SourceOf(frame);
            bool flip = facing != anim.Facing;
            float s = anim.Scale, x = Place(feet.X - (flip ? src.Width - anim.Pivot.X : anim.Pivot.X) * s), y = Place(feet.Y - anim.PivotYOf(frame) * s + down);
            float show = Math.Clamp(MathF.Round((feet.Y + 1f - y) / s), 0f, src.Height);
            if (show <= 0f) return;
            batch.Draw(anim.Frames[frame], new RectangleF(x + Off.X, y + Off.Y, src.Width * s, show * s), new RectangleF(src.X, src.Y, src.Width, show),
                Multiply(tint, anim.Tint), 0f, Vector2.Zero, flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None);
        }

        /// <summary>The shape of a frame filled with one colour (premultiplied; alpha 0 = added as light). For after-images.</summary>
        public void DrawSilhouette(SpriteAnim anim, int frame, Vector2 feet, int facing, Color color)
        {
            if (anim.Whites?[frame] is not { } w) return;
            var src = anim.SourceOf(frame);
            bool flip = facing != anim.Facing;
            float s = anim.Scale;
            var shift = anim.OffsetOf(frame);
            feet += new Vector2(flip ? -shift.X : shift.X, shift.Y) * s;
            var dest = new RectangleF(Place(feet.X - (flip ? src.Width - anim.Pivot.X : anim.Pivot.X) * s) + Off.X, Place(feet.Y - anim.PivotYOf(frame) * s) + Off.Y,
                MathF.Round(src.Width * s), MathF.Round(src.Height * s));
            batch.Draw(w, dest, src, color, 0f, Vector2.Zero, flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None);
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
            var at = new Vector2(Place(center.X), Place(center.Y)) + Off;
            var fx = flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            batch.Draw(tex, at, src, Multiply(tint, anim.Tint), angle, pivot, new Vector2(anim.Scale), fx, ImageOrientation.AsIs, 0f);
            if (white > 0f && anim.Whites?[frame] is { } w)
                batch.Draw(w, at, src, WhiteTint(white, tint.A), angle, pivot, new Vector2(anim.Scale), fx, ImageOrientation.AsIs, 0f);
        }

        private static Color Multiply(Color a, Color b) =>
            new Color((byte)(a.R * b.R / 255), (byte)(a.G * b.G / 255), (byte)(a.B * b.B / 255), a.A);

        /// <summary>Draws part of a texture 1:1 in the world (big painted terrain: only the part on screen).</summary>
        public void DrawPiece(Texture tex, in RectangleF part, float x, float y, Color color, bool flip = false)
        {
            batch.Draw(tex, new RectangleF(Place(x) + Off.X, Place(y) + Off.Y, part.Width, part.Height), part, color, 0f, Vector2.Zero,
                flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None);
        }

        /// <summary>Draws part of a texture turned around its middle (a tumbling piece of rubble).</summary>
        public void DrawChunk(Texture tex, in RectangleF part, Vector2 center, float angle, Color color, bool flip = false)
        {
            batch.Draw(tex, center + Off, part, color, angle, new Vector2(part.Width * 0.5f, part.Height * 0.5f), Vector2.One,
                flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, ImageOrientation.AsIs, 0f);
        }

        /// <summary>Is any of this world rectangle on screen?</summary>
        public bool Sees(float x, float y, float w, float h) => x < view.X + Width && x + w > view.X && y < view.Y + Height && y + h > view.Y;

        public void DrawStretched(Texture tex, float x, float y, float w, float h, Color color)
        {
            batch.Draw(tex, new RectangleF(Place(x) + Off.X, Place(y) + Off.Y, MathF.Round(w), MathF.Round(h)), color);
        }

        public void FillRect(float x, float y, float w, float h, Color color)
        {
            batch.Draw(white, new RectangleF(Place(x) + Off.X, Place(y) + Off.Y, MathF.Round(w), MathF.Round(h)), color);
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

        /// <summary>Saves the finished picture, light and HUD included (without window borders or shake) as a PNG (call after EndCanvas).</summary>
        public void SaveCanvas(string path)
        {
            using var picture = Texture.New2D(device, backdrop.Width, backdrop.Height, PixelFormat.R8G8B8A8_UNorm,
                TextureFlags.ShaderResource | TextureFlags.RenderTarget);
            PostProcess();
            context.CommandList.SetRenderTargetAndViewport(null, picture);
            batch.VirtualResolution = new Vector3(Width, Height, 1f);
            Compose(new RectangleF(0, 0, Width, Height));
            using var stream = System.IO.File.Create(path);
            picture.Save(context.CommandList, stream, ImageFileType.Png);
        }

        public void Dispose()
        {
            batch.Dispose();
            backBatch.Dispose();
            light?.Dispose();
            bright?.Dispose();
            blur?.Dispose();
            backdrop?.Dispose();
            lit?.Dispose();
            canvas?.Dispose();
            glow?.Dispose();
            hud?.Dispose();
            shapes.Dispose();
            bloomA.Dispose();
            bloomB.Dispose();
            white.Dispose();
        }
    }
}
