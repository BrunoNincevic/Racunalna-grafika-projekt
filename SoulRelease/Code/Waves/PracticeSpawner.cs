using System;
using System.Collections.Generic;
using System.Linq;
using SoulRelease.Data;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Waves
{
    public sealed class PracticeSpawnerData
    {
        public string Enemy { get; set; } = "ghoul";
        public int MaxAlive { get; set; } = 3;
        public float FirstDelay { get; set; } = 1.0f;
        public float Interval { get; set; } = 2.5f;
        /// <summary>Every this many kills, one more enemy may be alive at once.</summary>
        public int KillsPerExtra { get; set; } = 8;
        public int MaxAliveCap { get; set; } = 6;
        /// <summary>Level marker letter for spawn points.</summary>
        public string SpawnMarker { get; set; } = "S";
    }

    /// <summary>
    /// MILESTONE 2 stand-in for the wave system: keeps a few enemies of one type coming forever,
    /// a little more each few kills. Milestone 3 replaces it with real waves from waves.json.
    /// </summary>
    public sealed class PracticeSpawner
    {
        private readonly PracticeSpawnerData data;
        private readonly List<Vector2> points;
        private readonly Random rng = new();
        private float timer;

        public PracticeSpawner(PracticeSpawnerData data, TileMap map)
        {
            this.data = data;
            char marker = string.IsNullOrEmpty(data.SpawnMarker) ? 'S' : data.SpawnMarker[0];
            points = map.Markers.Where(m => m.Id == marker).Select(m => m.Feet).ToList();
            if (points.Count == 0) points.Add(new Vector2(map.PixelWidth / 2, TileMap.TileSize * 2));
            timer = data.FirstDelay;
        }

        public string EnemyId => data.Enemy;

        /// <summary>Returns a spawn point when it is time for a new enemy, else null.</summary>
        public Vector2? Update(float dt, int alive, int kills, Vector2 playerFeet)
        {
            if (dt <= 0f) return null;
            int maxAlive = Math.Min(data.MaxAliveCap, data.MaxAlive + kills / Math.Max(1, data.KillsPerExtra));
            if (alive >= maxAlive) { timer = MathF.Max(timer, data.Interval * 0.4f); return null; }

            timer -= dt;
            if (timer > 0f) return null;
            timer = data.Interval;

            // Never spawn right on top of the player
            var options = points.Where(p => Vector2.Distance(p, playerFeet) > 120f).ToList();
            if (options.Count == 0) options = points;
            return options[rng.Next(options.Count)];
        }
    }
}
