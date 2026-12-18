using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace SoulRelease.Game
{
    /// <summary>How far a run got.</summary>
    public sealed class RunResult
    {
        public int Wave { get; set; }
        public int Slain { get; set; }
        public float Seconds { get; set; }

        /// <summary>A further wave wins; on the same wave, more kills.</summary>
        public bool Beats(RunResult other) => Slain > 0 && (other == null || Wave > other.Wave || Wave == other.Wave && Slain > other.Slain);

        public override string ToString() => $"WAVE {Wave}   -   SLAIN {Slain}   -   TIME {(int)Seconds / 60}:{(int)Seconds % 60:00}";
    }

    /// <summary>The best run on each map, kept in a small JSON file in the user's AppData (not in the repo).</summary>
    public sealed class BestRuns
    {
        private readonly string path;
        /// <summary>False in runs helped by test flags: the records can be seen, but never change.</summary>
        public bool Saves { get; }
        private readonly Dictionary<string, RunResult> best = new();

        public BestRuns(string path, bool saves = true)
        {
            this.path = path;
            Saves = saves;
            try { if (File.Exists(path)) best = JsonSerializer.Deserialize<Dictionary<string, RunResult>>(File.ReadAllText(path)) ?? best; }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { } // a broken file just means no records yet
        }

        public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SoulRelease", "best.json");

        public RunResult For(string map) => best.TryGetValue(map, out var r) ? r : null;

        /// <summary>Keeps the run if it is the best one on this map.</summary>
        public void Submit(string map, RunResult run)
        {
            if (!Saves || !run.Beats(For(map))) return;
            best[map] = run;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                File.WriteAllText(path, JsonSerializer.Serialize(best, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // never lose a run over a file
        }
    }
}
