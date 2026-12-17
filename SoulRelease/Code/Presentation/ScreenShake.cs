using System;
using SoulRelease.Data;
using Stride.Core.Mathematics;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// Small camera shake, in canvas pixels. Sizes, strength and the on/off switch come from feel.json
    /// ("screenShake") and the pause screen. The offset is not rounded to canvas pixels, so a gentle shake
    /// can move the picture by a single window pixel.
    /// </summary>
    public static class ScreenShake
    {
        private static float amount, time;
        private static float seedX, seedY;
        private static readonly Random Rng = new();

        /// <summary>False when the player switched shake off (pause screen or feel.json).</summary>
        public static bool Enabled { get; set; } = true;

        public static Vector2 Offset { get; private set; }

        /// <summary>Shakes by the size feel.json gives this event (hit, kill, playerHurt ...).</summary>
        public static void Event(string name) => Add(FeelData.Current.ScreenShake.Of(name));

        /// <summary>size in canvas pixels before feel.json's strength (1 = light tap, 4 = big hit).</summary>
        public static void Add(float size)
        {
            var f = FeelData.Current.ScreenShake;
            if (!Enabled || size <= 0f) return;
            float a = MathF.Min(size * f.Strength, f.Max);
            if (a > amount) { amount = a; seedX = (float)Rng.NextDouble() * 100f; seedY = (float)Rng.NextDouble() * 100f; }
        }

        public static void Update(float rawDt)
        {
            if (!Enabled) { Reset(); return; }
            amount = MathF.Max(0f, amount - rawDt * FeelData.Current.ScreenShake.Fade);
            time += rawDt;
            if (amount <= 0f) { Offset = Vector2.Zero; return; }
            // two out-of-step waves instead of pure noise: a quick rattle that never jumps around wildly
            float x = MathF.Sin(time * 61f + seedX) * 0.7f + MathF.Sin(time * 97f + seedX * 2f) * 0.3f;
            float y = MathF.Sin(time * 53f + seedY) * 0.7f + MathF.Sin(time * 89f + seedY * 2f) * 0.3f;
            Offset = new Vector2(x, y) * amount;
        }

        public static void Reset() { amount = 0f; Offset = Vector2.Zero; }
    }
}
