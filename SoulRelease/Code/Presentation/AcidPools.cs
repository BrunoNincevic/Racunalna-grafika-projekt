using System;
using System.Collections.Generic;
using SoulRelease.Game;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Presentation
{
    /// <summary>How the acid of a map looks ("acid" in its *_art.json; colours 0-255, light 0-1).</summary>
    public sealed class AcidLookData
    {
        /// <summary>The bright line on top, the liquid right under it, and at the bottom.</summary>
        public int[] Surface { get; set; } = { 196, 232, 96 };
        public int[] Shallow { get; set; } = { 92, 140, 44 };
        public int[] Deep { get; set; } = { 20, 44, 26 };
        /// <summary>What it throws on the stone around it: colour times strength, how far, and pixels between two lights.</summary>
        public float[] Light { get; set; } = { 0.34f, 0.62f, 0.16f };
        public float LightRadius { get; set; } = 105f;
        public float LightEvery { get; set; } = 90f;
        /// <summary>Bubbles per 100 pixels, and seconds one takes to swell and burst.</summary>
        public float Bubbles { get; set; } = 5f;
        public float BubbleTime { get; set; } = 2.6f;
        /// <summary>Thin fumes rising off it, puffs per second and 100 pixels.</summary>
        public float Fumes { get; set; } = 1.6f;
    }

    /// <summary>
    /// The pools of acid on a map ("~" in its level): sick green liquid with a bright, slowly heaving surface, bubbles
    /// that swell and burst, thin fumes and a weak green light. The liquid is drawn over the fighters, so whoever falls
    /// in sinks into it. It also makes the splash when somebody does.
    /// </summary>
    public sealed class AcidPools
    {
        private readonly struct Pool { public readonly float X, Y, W, H; public Pool(float x, float y, float w, float h) { X = x; Y = y; W = w; H = h; } }

        private const int Column = 2; // the surface moves in steps this wide: pixel art, not a sine curve
        private readonly List<Pool> pools = new();
        private readonly AcidLookData look;
        private readonly Color surface, shallow, deep;
        private readonly Particles drops = new() { Max = 300, Drag = 0.6f }, fumes = new() { Max = 160, Drag = 0.8f };
        private float time;

        public AcidPools(TileMap map, AcidLookData look)
        {
            this.look = look ?? new AcidLookData();
            surface = Rgb(this.look.Surface); shallow = Rgb(this.look.Shallow); deep = Rgb(this.look.Deep);
            const int T = TileMap.TileSize;
            for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
            {
                if (map.Get(x, y) != TileKind.Acid || map.Get(x, y - 1) == TileKind.Acid) continue;
                int from = x, rows = 1;
                while (map.Get(x + 1, y) == TileKind.Acid) x++;
                while (map.Get(from, y + rows) == TileKind.Acid) rows++;
                pools.Add(new Pool(from * T, y * T, (x - from + 1) * T, rows * T));
            }
            GameEvents.AcidTouched += (_, at) => Splash(at);
        }

        private static Color Rgb(int[] c) => new((byte)c[0], (byte)c[1], (byte)c[2]);
        private static Color Fade(Color c, float alpha) => new((byte)(c.R * alpha), (byte)(c.G * alpha), (byte)(c.B * alpha), (byte)(255 * alpha)); // premultiplied

        private void Splash(Vector2 at)
        {
            foreach (var p in pools)
            {
                if (at.X < p.X - 20f || at.X > p.X + p.W + 20f || MathF.Abs(at.Y - p.Y) > 40f) continue;
                at.Y = p.Y + 2f;
                for (int i = 0; i < 26; i++)
                    drops.Emit(at + new Vector2(drops.Range(-9f, 9f), 0f), new Vector2(drops.Range(-70f, 70f), drops.Range(-190f, -50f)), drops.Range(0.4f, 0.8f), surface, shallow, 520f, drops.Range(1.4f, 2.8f));
                for (int i = 0; i < 12; i++)
                    fumes.Emit(at + new Vector2(fumes.Range(-10f, 10f), -4f), new Vector2(fumes.Range(-14f, 14f), fumes.Range(-52f, -16f)), fumes.Range(0.7f, 1.5f), shallow, deep, -6f, fumes.Range(7f, 13f), Look.Puff);
                return;
            }
        }

        public void Update(float dt)
        {
            if (dt <= 0f) return;
            time += dt;
            foreach (var p in pools)
                if (fumes.Range(0f, 1f) < look.Fumes * p.W / 100f * dt)
                    fumes.Emit(new Vector2(p.X + fumes.Range(6f, p.W - 6f), p.Y), new Vector2(fumes.Range(-4f, 4f), fumes.Range(-16f, -8f)), fumes.Range(1.6f, 2.8f), Fade(shallow, 0.55f), Fade(deep, 0.6f), 0f, fumes.Range(8f, 15f), Look.Puff);
            drops.Update(dt);
            fumes.Update(dt);
        }

        /// <summary>How far the surface stands above or below its middle here, in whole pixels.</summary>
        private float Heave(float x) => MathF.Round(1.1f * MathF.Sin(x * 0.055f + time * 0.9f) + 0.7f * MathF.Sin(x * 0.13f - time * 0.6f));

        private const float Level = 2f; // the surface lies this far under the top of its tile

        /// <summary>The liquid: in the world, over the fighters.</summary>
        public void Draw(PixelRenderer r)
        {
            foreach (var p in pools)
            {
                if (!r.Sees(p.X, p.Y - 60f, p.W, p.H + 60f)) continue;
                for (float x = p.X; x < p.X + p.W; x += Column)
                {
                    if (x + Column < r.View.X || x > r.View.X + PixelRenderer.Width) continue;
                    float y = p.Y + Level + Heave(x), under = p.Y + p.H - y;
                    r.FillRect(x, y, Column, 1f, surface);
                    r.FillRect(x, y + 1f, Column, 1f, Color.Lerp(surface, shallow, 0.6f));
                    // darker in steps towards the bottom, and less and less see-through
                    const int steps = 4;
                    float from = y + 2f, high = (under - 2f) / steps;
                    for (int i = 0; i < steps; i++)
                    {
                        float a = from + MathF.Round(i * high), b = from + MathF.Round((i + 1) * high);
                        r.FillRect(x, a, Column, b - a, Fade(Color.Lerp(shallow, deep, i / (float)(steps - 1)), 0.78f + 0.06f * i));
                    }
                }
                Bubbles(r, p, glow: false);
            }
            fumes.Draw(r, shines: false);
            drops.Draw(r, shines: false);
        }

        /// <summary>The surface and the bubbles shine a little by themselves: in the glow layer.</summary>
        public void DrawGlow(PixelRenderer r)
        {
            foreach (var p in pools)
            {
                if (!r.Sees(p.X, p.Y - 20f, p.W, p.H + 20f)) continue;
                float beat = 0.8f + 0.2f * MathF.Sin(time * 1.3f);
                var line = new Color((byte)(surface.R * 0.36f * beat), (byte)(surface.G * 0.36f * beat), (byte)(surface.B * 0.3f * beat), (byte)0);
                var soft = new Color((byte)(shallow.R * 0.22f * beat), (byte)(shallow.G * 0.26f * beat), (byte)(shallow.B * 0.2f * beat), (byte)0);
                for (float x = p.X; x < p.X + p.W; x += Column)
                {
                    float y = p.Y + Level + Heave(x);
                    r.FillRect(x, y, Column, 1f, line);
                    r.FillRect(x, y + 1f, Column, 5f, soft);
                }
                Bubbles(r, p, glow: true);
            }
        }

        /// <summary>Each place on the surface where bubbles come up has its own rhythm; every new bubble rises a little beside the last.</summary>
        private void Bubbles(PixelRenderer r, in Pool p, bool glow)
        {
            int count = Math.Max(1, (int)(p.W / 100f * look.Bubbles));
            for (int i = 0; i < count; i++)
            {
                float t = time / (look.BubbleTime * (0.7f + 0.6f * Hash(i, 1))) + Hash(i, 2) * 9f;
                int n = (int)t; float age = t - n;
                float x = MathF.Round(p.X + 6f + (p.W - 12f) * ((i + Hash(i, n + 3)) / count)), y = p.Y + Level + Heave(x);
                float size = 1f + MathF.Floor(age * (2.2f + 2.4f * Hash(i, n + 5)));
                if (age > 0.94f)
                {
                    // burst: a few specks, gone at once
                    if (!glow) { r.FillRect(x - 3f, y - 3f, 1f, 1f, surface); r.FillRect(x + 3f, y - 4f, 1f, 1f, surface); r.FillRect(x, y - 5f, 1f, 1f, surface); }
                    continue;
                }
                if (size < 2f) continue;
                if (glow) { r.FillRect(x - size * 0.5f, y - size, 1f, 1f, new Color(90, 110, 50, 0)); continue; }
                r.FillRect(x - size + 1f, y - size + 1f, size * 2f - 2f, size, shallow);
                r.FillRect(x - size + 2f, y - size, MathF.Max(1f, size * 2f - 4f), 1f, surface);
                r.FillRect(x - size, y - size + 2f, 1f, MathF.Max(1f, size - 2f), surface);
                r.FillRect(x + size - 1f, y - size + 2f, 1f, MathF.Max(1f, size - 2f), surface);
            }
        }

        private static float Hash(int x, int y)
        {
            uint n = (uint)(x * 374761393 + y * 668265263);
            n = (n ^ (n >> 13)) * 1274126177;
            return (n ^ (n >> 16)) / (float)uint.MaxValue;
        }

        public void CollectLights(PixelRenderer r)
        {
            foreach (var p in pools)
            {
                int n = Math.Max(1, (int)MathF.Round(p.W / look.LightEvery));
                for (int i = 0; i < n; i++)
                {
                    var at = new Vector2(p.X + p.W * (i + 0.5f) / n, p.Y - 4f);
                    if (!r.Sees(at.X - look.LightRadius, at.Y - look.LightRadius, look.LightRadius * 2f, look.LightRadius * 2f)) continue;
                    float k = 0.86f + 0.14f * MathF.Sin(time * 0.9f + i * 1.7f);
                    r.SceneLights.Add(new SceneLight(at - r.View, look.LightRadius, new Vector3(look.Light[0], look.Light[1], look.Light[2]) * k, always: true));
                }
            }
        }
    }
}
