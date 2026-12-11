using System;
using Stride.Core.Mathematics;

namespace SoulRelease.Presentation
{
    /// <summary>Small camera shake, in canvas pixels. Add trauma on hits; it fades out on its own.</summary>
    public static class ScreenShake
    {
        private static float trauma;
        private static readonly Random Rng = new();

        public static Vector2 Offset { get; private set; }

        /// <summary>amount in pixels (1 = light tap, 4 = big hit).</summary>
        public static void Add(float amount) => trauma = MathF.Min(MathF.Max(trauma, amount), 6f);

        public static void Update(float rawDt)
        {
            trauma = MathF.Max(0f, trauma - rawDt * 18f);
            Offset = trauma <= 0f ? Vector2.Zero
                : new Vector2(MathF.Round((float)(Rng.NextDouble() * 2 - 1) * trauma), MathF.Round((float)(Rng.NextDouble() * 2 - 1) * trauma));
        }

        public static void Reset() { trauma = 0f; Offset = Vector2.Zero; }
    }
}
