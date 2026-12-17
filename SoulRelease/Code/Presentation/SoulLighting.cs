using System;
using SoulRelease.Player;
using Stride.Core.Mathematics;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// Decides each frame how the SoulLight shader lights the world: when the soul leaves, the world fades
    /// to dark and the light follows the soul; when it is back, the world fades back to its painted colours.
    /// Purely visual, so it runs on real time (GameClock.RawDelta) and keeps fading during hitstop.
    /// </summary>
    public sealed class SoulLighting
    {
        /// <summary>Seconds for the world to go dark after the release, and to come back after the return.</summary>
        public float FadeOut = 0.45f;
        public float FadeIn = 0.8f;
        /// <summary>Light radius in canvas pixels, and how much it breathes while the soul still lures.</summary>
        public float Radius = 84f;
        public float Pulse = 5f;
        /// <summary>Edge darkening during a normal fight, and with the soul out.</summary>
        public float Vignette = 0.3f;
        public float SoulVignette = 0.6f;

        private float darkness;
        private Vector2 lightPos;
        private float time;

        /// <param name="player">null in menus: no darkness, no vignette.</param>
        public void Update(PixelRenderer r, PlayerController player, float rawDt)
        {
            time += rawDt;
            if (player == null)
            {
                darkness = 0f;
                r.Darkness = 0f;
                r.Vignette = 0f;
                return;
            }

            var soul = player.Soul;
            bool away = player.SoulAway;
            darkness = away
                ? MathF.Min(1f, darkness + rawDt / FadeOut)
                : MathF.Max(0f, darkness - rawDt / FadeIn);

            // The light sits on the orb while it is out, otherwise on the hero's chest (where the soul lives)
            var chest = player.Body.Feet + new Vector2(0, -32);
            var target = soul != null && soul.Current != SoulOrb.State.Held ? soul.Position : chest;
            lightPos = darkness <= 0f ? target : Vector2.Lerp(lightPos, target, 1f - MathF.Exp(-25f * rawDt));

            float radius = Radius;
            if (soul != null && soul.IsLuring) radius += Pulse * MathF.Sin(time * 8f); // same beat as the orb's glow

            // Ease in/out so the fade starts and ends softly
            float d = darkness * darkness * (3f - 2f * darkness);
            r.Darkness = d;
            r.LightPos = lightPos;
            r.LightRadius = radius;
            r.Vignette = MathUtil.Lerp(Vignette, SoulVignette, d);
        }
    }
}
