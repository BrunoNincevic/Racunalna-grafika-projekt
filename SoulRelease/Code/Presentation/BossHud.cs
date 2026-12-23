using System.Collections.Generic;
using System.Linq;
using SoulRelease.Enemies;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// What a boss gets on the screen: a wide health bar along the bottom, and his name in big letters when he comes.
    /// The Hollow Seraph's fight times her own (SeraphFight); the other bosses are followed here.
    /// </summary>
    public sealed class BossHud
    {
        private sealed class Bar { public EnemyActor Boss; public float Fill, Lag = 1f, Gone; }
        private readonly List<Bar> bars = new();
        private float titleTime = 99f;
        private EnemyActor titled;

        public bool Any => bars.Count > 0;

        public void Update(List<EnemyActor> enemies, float dt)
        {
            titleTime += dt;
            foreach (var e in enemies)
                if (e.Data.Boss && e.Data.Seraph == null && e.Alive && (!e.Staged || e.Announced) && bars.All(b => b.Boss != e))
                {
                    if (bars.Count == 0) { titled = e; titleTime = 0f; } // a second one of his kind needs no introduction
                    bars.Add(new Bar { Boss = e });
                }
            foreach (var b in bars)
            {
                b.Fill = MathUtil.Clamp(b.Fill + dt / 1.1f, 0f, 1f);
                float health = Health(b.Boss);
                b.Lag = System.MathF.Max(health, b.Lag - dt * 0.22f);
                if (!b.Boss.Alive) b.Gone += dt;
            }
            bars.RemoveAll(b => b.Gone > 2.2f);
        }

        public void Draw(PixelRenderer r)
        {
            for (int i = 0; i < bars.Count; i++)
            {
                var b = bars[i];
                DrawBar(r, b.Boss.Data.Name, Health(b.Boss), b.Lag, b.Fill, System.MathF.Min(b.Fill * 3f, MathUtil.Clamp(2.2f - b.Gone, 0f, 1f)), i);
            }
            if (titled != null) DrawTitle(r, titled.Data.Name, titled.Data.BossLine, titleTime);
        }

        private static float Health(EnemyActor e) => System.MathF.Max(0f, e.Health) / e.MaxHealth;

        private static Color Fade(Color c, float a) => new((byte)(c.R * a), (byte)(c.G * a), (byte)(c.B * a), (byte)(255 * a));

        /// <summary>His name, once, across the middle of the screen. time = seconds since he came.</summary>
        public static void DrawTitle(PixelRenderer r, string name, string line, float time)
        {
            const float show = 2.4f;
            if (time >= show) return;
            float a = MathUtil.Clamp(time / 0.25f, 0f, 1f) * MathUtil.Clamp((show - time) / 0.5f, 0f, 1f);
            r.FillRect(0, 96, PixelRenderer.Width, 62, new Color((byte)0, (byte)0, (byte)0, (byte)(150 * a)));
            r.Text(name, (PixelRenderer.Width - PixelRenderer.TextWidth(name, 5)) / 2f, 106, Fade(new Color(206, 226, 224), a), 5);
            if (line != null) r.Text(line, (PixelRenderer.Width - PixelRenderer.TextWidth(line, 2)) / 2f, 140, Fade(new Color(120, 160, 160), a), 2);
        }

        /// <summary>The wide bar along the bottom of the screen, with the name over it. row 1, 2...: higher up, for more bosses at once.</summary>
        public static void DrawBar(PixelRenderer r, string name, float health, float lag, float fill, float a, int row = 0)
        {
            const float w = 540f, x = (PixelRenderer.Width - w) / 2f, h = 8f;
            float y = 331f - row * 28f;
            r.Text(name, x, y - 14f, Fade(new Color(214, 206, 196), a), 2);
            r.FillRect(x - 3, y - 3, w + 6, h + 6, Fade(new Color(8, 7, 11), a));
            r.OutlineRect(new Aabb(x - 2, y - 2, w + 4, h + 4), Fade(new Color(120, 104, 76), a));
            r.FillRect(x, y, w, h, Fade(new Color(34, 18, 24), a));
            r.FillRect(x, y, w * System.MathF.Min(lag, fill), h, Fade(new Color(206, 168, 84), a)); // what the last blows took
            float red = w * System.MathF.Min(health, fill);
            r.FillRect(x, y, red, h, Fade(new Color(142, 26, 34), a));
            r.FillRect(x, y, red, 2, Fade(new Color(196, 58, 56), a));
            // little points at both ends
            foreach (float e in new[] { x - 7f, x + w + 4f }) { r.FillRect(e, y + 2, 3, 4, Fade(new Color(160, 138, 96), a)); r.FillRect(e + 1, y, 1, 8, Fade(new Color(160, 138, 96), a)); }
        }
    }
}
