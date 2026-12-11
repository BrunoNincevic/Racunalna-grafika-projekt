using System;

namespace SoulRelease.Game
{
    /// <summary>
    /// The one clock all gameplay reads. Use GameClock.Delta, never the engine's frame time,
    /// so hitstop, slow motion and pause work everywhere at once.
    /// </summary>
    public static class GameClock
    {
        /// <summary>Longest step we simulate in one frame, so a hiccup never tunnels bodies through walls.</summary>
        public const float MaxStep = 1f / 20f;

        /// <summary>Gameplay seconds this frame (0 during hitstop and pause).</summary>
        public static float Delta { get; private set; }

        /// <summary>Real seconds this frame, for UI and effects that ignore hitstop.</summary>
        public static float RawDelta { get; private set; }

        /// <summary>Gameplay seconds since start.</summary>
        public static float Time { get; private set; }

        public static float TimeScale { get; set; } = 1f;
        public static bool Paused { get; set; }
        public static bool InHitstop => hitstop > 0f;

        private static float hitstop;

        /// <summary>Freezes gameplay for a short moment to make a hit feel heavy.</summary>
        public static void Hitstop(float seconds) => hitstop = MathF.Max(hitstop, seconds);

        public static void Tick(float rawSeconds)
        {
            RawDelta = MathF.Min(rawSeconds, MaxStep);

            if (Paused) { Delta = 0f; return; }
            if (hitstop > 0f)
            {
                hitstop -= RawDelta;
                Delta = 0f;
                return;
            }

            Delta = RawDelta * TimeScale;
            Time += Delta;
        }
    }
}
