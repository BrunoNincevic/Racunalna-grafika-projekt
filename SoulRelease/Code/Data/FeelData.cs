using System.Collections.Generic;

namespace SoulRelease.Data
{
    /// <summary>Content/data/feel.json: hit-stop, flash, knockback, particles and screen shake numbers.</summary>
    public sealed class FeelData
    {
        /// <summary>The numbers in use (loaded at the start of every run, so a restart picks up edits).</summary>
        public static FeelData Current { get; private set; } = new();

        public static void Reload() => Current = GameData.Load<FeelData>("data/feel.json") ?? new FeelData();

        public HitstopFeel Hitstop { get; set; } = new();
        public FlashFeel EnemyFlash { get; set; } = new();
        public KnockbackFeel EnemyKnockback { get; set; } = new();
        public ParticleFeel Particles { get; set; } = new();
        public ShakeFeel ScreenShake { get; set; } = new();
    }

    public sealed class HitstopFeel
    {
        public float Scale { get; set; } = 1f;
        public float KillBonus { get; set; } = 0.05f;
        public float Max { get; set; } = 0.14f;
    }

    public sealed class FlashFeel
    {
        public float Time { get; set; } = 0.1f;
        public float Strength { get; set; } = 1f;
        public float Hold { get; set; } = 0.4f;
    }

    public sealed class KnockbackFeel
    {
        public float Scale { get; set; } = 1f;
        public float Lift { get; set; } = 0.35f;
        public float KillScale { get; set; } = 1.5f;
    }

    public sealed class ParticleFeel
    {
        public int Max { get; set; } = 500;
        public ParticleKind Slash { get; set; }
        public ParticleKind SlashStreak { get; set; }
        public ParticleKind Kill { get; set; }
        public ParticleKind Hurt { get; set; }
        public ParticleKind Block { get; set; }
        public ParticleKind JumpDust { get; set; }
        public ParticleKind LandDust { get; set; }
        public ParticleKind HardLandDust { get; set; }
        public ParticleKind DashDust { get; set; }
        public ParticleKind RunDust { get; set; }
    }

    /// <summary>One kind of particle burst (missing = that effect is off).</summary>
    public sealed class ParticleKind
    {
        public int Count { get; set; } = 6;
        public float[] Speed { get; set; } = { 30f, 80f };
        public float[] Life { get; set; } = { 0.2f, 0.4f };
        public float[] Size { get; set; } = { 1f, 2f };
        public float Spread { get; set; } = 60f;
        public float Gravity { get; set; }
        public float Drag { get; set; } = 0.95f;
        public int[][] Colors { get; set; } = { new[] { 255, 255, 255 } };
        /// <summary>Streaks: a line this long instead of a dot.</summary>
        public float Length { get; set; }
        public float Thickness { get; set; } = 1f;
        /// <summary>Run dust: seconds between puffs, and the run speed needed.</summary>
        public float Every { get; set; } = 0.14f;
        public float MinSpeed { get; set; } = 100f;
    }

    public sealed class ShakeFeel
    {
        public bool Enabled { get; set; } = true;
        public float Strength { get; set; } = 0.5f;
        public float Max { get; set; } = 3f;
        public float Fade { get; set; } = 16f;
        public Dictionary<string, float> Events { get; set; } = new();
        public int HeavyDamage { get; set; } = 2;

        public float Of(string name) => Events != null && Events.TryGetValue(name, out var v) ? v : 0f;
    }
}
