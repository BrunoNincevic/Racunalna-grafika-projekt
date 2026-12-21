using System.Collections.Generic;

namespace SoulRelease.Audio
{
    /// <summary>Content/data/sounds.json: which file plays for what, and how loud.</summary>
    public sealed class SoundFileData
    {
        public VolumeData Volume { get; set; } = new();
        /// <summary>Sound effects by name (slash, jump, enemy_death ...).</summary>
        public Dictionary<string, SoundData> Sounds { get; set; } = new();
        /// <summary>Per enemy id: which sound it makes when it attacks, is hurt, dies, turns to dust or notices you.</summary>
        public Dictionary<string, EnemySoundData> Enemies { get; set; } = new();
        /// <summary>Looping tracks by name: menu, boss, and one per map id.</summary>
        public Dictionary<string, LoopData> Music { get; set; } = new();
        /// <summary>Looping background noise by map id (wind, crypt air), under the music.</summary>
        public Dictionary<string, LoopData> Ambience { get; set; } = new();
    }

    public sealed class VolumeData
    {
        public float Master { get; set; } = 1f;
        public float Effects { get; set; } = 0.8f;
        public float Music { get; set; } = 0.5f;
        public float Ambience { get; set; } = 0.5f;
    }

    public sealed class SoundData
    {
        /// <summary>One is picked at random each time (never the same twice in a row).</summary>
        public string[] Files { get; set; } = System.Array.Empty<string>();
        public float Volume { get; set; } = 1f;
        /// <summary>Random speed range: 1 = as recorded, 0.5 = an octave lower and twice as long.</summary>
        public float[] Pitch { get; set; } = { 1f, 1f };
        /// <summary>Shortest time between two of these, so crowds don't turn into noise.</summary>
        public float Gap { get; set; } = 0.04f;
        /// <summary>Another sound played together with this one (a layer).</summary>
        public string With { get; set; }
    }

    public sealed class EnemySoundData
    {
        public string Attack { get; set; }
        public string Hurt { get; set; }
        public string Death { get; set; }
        public string Spot { get; set; }
        /// <summary>When the corpse falls to dust or dissolves.</summary>
        public string Vanish { get; set; }
        /// <summary>Multiplies the sounds' own pitch: big enemies use the same growl, lower.</summary>
        public float Pitch { get; set; } = 1f;
    }

    public sealed class LoopData
    {
        public string File { get; set; }
        public float Volume { get; set; } = 1f;
    }
}
