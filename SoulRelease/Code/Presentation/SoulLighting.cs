using System;
using SoulRelease.Player;
using Stride.Core.Mathematics;

namespace SoulRelease.Presentation
{
    /// <summary>A light of the scene (moon, window, candle): seen only in the dark, much weaker than the soul.</summary>
    public struct SceneLight
    {
        public Vector2 Pos;    // canvas pixels
        public float Radius;   // canvas pixels
        public Vector3 Color;  // colour times strength (1 = as bright as painted at the centre)
        public bool Always;    // also glows (weaker) with the soul held: windows, candles; not the moon (its halo is painted)

        public SceneLight(Vector2 pos, float radius, Vector3 color, bool always) { Pos = pos; Radius = radius; Color = color; Always = always; }
    }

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
        public float BaseRadius = 84f;
        public float Pulse = 5f;
        /// <summary>Edge darkening during a normal fight, and with the soul out.</summary>
        public float Vignette = 0.3f;
        public float SoulVignette = 0.6f;

        /// <summary>How thick the fog over the floor is (0..1).</summary>
        public float Fog = 0.65f;
        /// <summary>The shockwave of the soul leaving: how long it runs, how far, and how strongly it bends the picture (canvas pixels).</summary>
        public float WaveTime = 0.6f;
        public float WaveReach = 230f;
        public float WaveBend = 11f;

        /// <summary>0..1: something else puts the lights out (the Seraph). Only the hero's own small light is left.</summary>
        public float Blackout { get; set; }
        public float BlackoutRadius = 66f;

        private float waveAge = 99f;
        private bool wasOut;
        private float darkness;
        private Vector2 lightPos;
        private float time;

        /// <summary>This frame's values, as sent to the shader (Darkness eased, 0..1; light in canvas pixels).</summary>
        public float Darkness { get; private set; }
        public Vector2 LightPos => lightPos;
        public float Radius { get; private set; } = 84f;

        /// <param name="player">null in menus: no darkness, no vignette.</param>
        /// <param name="art">the map, for its own lights (moon, windows, candles).</param>
        public void Update(PixelRenderer r, PlayerController player, float rawDt, ArenaArt art = null)
        {
            time += rawDt;
            r.SceneLights.Clear();
            art?.CollectLights(r);
            if (player == null)
            {
                darkness = 0f;
                Darkness = 0f;
                r.Darkness = 0f;
                r.Vignette = 0f;
                r.FogAmount = 0f; // would lie over the menu
                r.WaveStrength = 0f;
                waveAge = 99f;
                wasOut = false;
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
            lightPos = darkness <= 0f && Blackout <= 0f ? target : Vector2.Lerp(lightPos, target, 1f - MathF.Exp(-25f * rawDt));

            float radius = BaseRadius;
            if (soul != null && soul.IsLuring) radius += Pulse * MathF.Sin(time * 8f); // same beat as the orb's glow

            // Ease in/out so the fade starts and ends softly
            float d = darkness * darkness * (3f - 2f * darkness);
            Darkness = d;
            if (Blackout > d) { d = Blackout; Darkness = d; if (!away) radius = BlackoutRadius + 2f * MathF.Sin(time * 5f); }
            Radius = radius;
            r.SceneLightAmount = 1f - Blackout;
            r.Darkness = d;
            r.LightPos = lightPos;
            r.LightRadius = radius;

            r.FogAmount = Fog;
            r.FogColor = art?.FogColor ?? Vector3.Zero;
            r.FogTime = time;

            // The shockwave starts where the soul leaves the body: fast at first, then it slows down and dies out
            bool isOut = soul != null && soul.Current == SoulOrb.State.Out;
            if (isOut && !wasOut) { waveAge = 0f; r.WaveCenter = soul.Position; }
            else waveAge += rawDt;
            wasOut = isOut;
            float k = MathUtil.Clamp(waveAge / WaveTime, 0f, 1f);
            r.WaveRadius = 8f + WaveReach * (1f - (1f - k) * (1f - k));
            r.WaveStrength = WaveBend * (1f - k) * (1f - k);

            r.Vignette = MathUtil.Lerp(Vignette, SoulVignette, d);
        }
    }
}
